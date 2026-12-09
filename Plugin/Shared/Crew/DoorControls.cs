using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.Screens.Helpers;
using Sandbox.Game.World;
using Sandbox.ModAPI.Ingame;
using Shared.Plugin;
using SpaceEngineers.Game.Entities.Blocks;
using SpaceEngineers.Game.ModAPI.Ingame;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// Doors that buttons drive (Phase 16, user decisions 2026-12-07). Hangar door groups are usually worked from button
/// panels, often several inside and outside, and airlocks from buttons that start timers. A button drives a door when
/// one of its actions names the door or a group holding it, or starts a timer whose own actions do (followed three
/// timers deep). Every crew member whose walk crosses such a door presses the button on its side once, instead of
/// the game's direct opening, and waits: no button of that door is pressed again while one of its timers counts down,
/// a vent it drives is pressurizing or depressurizing, or a door it drives is moving (user: let the timers finish
/// their cycle). A crew member without a helmet short of air closes the open doors of its room the same way, with a
/// button whose own action closes the door, else the door itself. A button or door is used from within
/// <see cref="ReachMeters"/>; a programmable block's script can't be read, so a button that only runs one doesn't count.
/// </summary>
internal static class DoorControls
{
    /// <summary>How far a crew member reaches a button or a door from where it stands.</summary>
    internal const double ReachMeters = 6;

    /// <summary>How long the map of a grid group's buttons is kept.</summary>
    private const double CacheSeconds = 10;

    /// <summary>How many timers deep a button's actions are followed.</summary>
    private const int TimerDepth = 3;

    /// <summary>After a press, none of that door's buttons is pressed again for this long (a timer starts on a later
    /// frame), and while its cycle looks busy at most this long.</summary>
    private const double QuietSeconds = 3;

    private const double CycleSeconds = 60;

    /// <summary>A crew member holds at a door whose button it pressed for this long after its last open request.</summary>
    private const double HoldSeconds = 0.5;

    /// <summary>A group item's blocks (MyToolbarItemTerminalGroup.GetBlocks, private).</summary>
    private static readonly MethodInfo GroupBlocks = AccessTools.Method(typeof(MyToolbarItemTerminalGroup), "GetBlocks");

    /// <summary>The block-local axis a character walks along through a door (MyDoorBase.PassageAxis, internal).</summary>
    private static readonly MethodInfo DoorPassageAxis = AccessTools.PropertyGetter(typeof(MyDoorBase), "PassageAxis");

    /// <summary>A room's cells, collected on demand (MyGridGasSystem.CollectRoomCells, private).</summary>
    private static readonly MethodInfo RoomCells = AccessTools.Method(typeof(Sandbox.Game.GameSystems.MyGridGasSystem), "CollectRoomCells");

    private static readonly Dictionary<long, (double At, Dictionary<long, List<Button>> Doors)> s_cache = new();

    /// <summary>Doors without buttons a crew member was logged at, so it is logged once.</summary>
    private static readonly HashSet<(long, long)> s_said = new();

    /// <summary>When each button was last pressed by crew, by panel and index.</summary>
    private static readonly Dictionary<(long, int), double> s_pressed = new();

    /// <summary>Crew holding at a door while its cycle runs: the door and when the hold began and was last renewed.</summary>
    private static readonly Dictionary<long, (long Door, double Since, double Last)> s_holding = new();

    private static double Now => MySession.Static?.ElapsedPlayTime.TotalSeconds ?? 0;

    /// <summary>What one button does to one door directly.</summary>
    internal enum DoorAction
    {
        /// <summary>Only through a timer (an airlock's cycle).</summary>
        Cycle,
        Toggle,
        Open,
        Close,

        /// <summary>Something else done to the door itself (OnOff_On, say), which doesn't open it.</summary>
        Other,
    }

    internal static void Clear()
    {
        s_cache.Clear();
        s_pressed.Clear();
        s_holding.Clear();
        s_said.Clear();
    }

    /// <summary>
    /// A crew member's walk reached a closed door: when a button in reach drives it, the press replaces the game's
    /// direct opening (once; then it waits for the cycle). True when the door is left to its button; false lets the
    /// game open it as usual (no button drives it, or none is in reach).
    /// </summary>
    internal static bool CycleThrough(MyDoorBase door, long identity, Vector3D at)
    {
        var driving = ButtonsFor(door);
        var buttons = driving.Where(b => (b.On(door) is DoorAction.Open or DoorAction.Cycle) && Usable(b, identity) && b.Distance(at) <= ReachMeters).ToList();
        double now = Now;

        // A new crossing: another door, or the same door again after the walk had left it.
        bool first = !s_holding.TryGetValue(identity, out var hold) || hold.Door != door.EntityId || now - hold.Last > QuietSeconds;
        if (first && (driving.Count > 0 || s_said.Add((identity, door.EntityId))))
            Common.Logger.Info($"Crew {identity} at {door.DisplayNameText}: {driving.Count} buttons drive it, {buttons.Count} in reach to open it");
        if (buttons.Count == 0)
            return false;
        if (first)
            hold = (door.EntityId, now, now);
        s_holding[identity] = (door.EntityId, hold.Since, now);
        if (now - hold.Since > CycleSeconds)
        {
            s_holding.Remove(identity);
            return false; // the cycle never opened it: the game's own opening
        }

        if (ButtonsFor(door).Any(b => Waiting(b, now)))
            return true;
        var centre = door.PositionComp.WorldAABB.Center;
        var axis = Vector3D.TransformNormal(DoorPassageAxis?.Invoke(door, null) is Vector3D local ? local : Vector3D.Forward, door.WorldMatrix);
        var side = Math.Sign(Vector3D.Dot(at - centre, axis));
        // The nearest on its own side first; a button that refuses the press gives way to the next.
        foreach (var pick in buttons.OrderBy(b => Math.Sign(Vector3D.Dot(b.Panel.PositionComp.WorldAABB.Center - centre, axis)) == side ? 0 : 1)
            .ThenBy(b => b.Distance(at)))
        {
            if (Press(pick, identity))
            {
                Common.Logger.Info($"Crew {identity} pressed {pick.Panel.DisplayNameText} button {pick.Index + 1} for {door.DisplayNameText}");
                return true;
            }
        }

        s_holding.Remove(identity);
        return false; // no button would take the press: the game's own opening
    }

    /// <summary>Whether a crew member holds at a door it is cycling (renewed by the game's open requests).</summary>
    internal static bool Holding(long identity)
    {
        return s_holding.TryGetValue(identity, out var hold) && Now - hold.Last <= HoldSeconds;
    }

    /// <summary>
    /// Closes a door that leaks a room, for a crew member short of air: a button in reach whose own action closes it
    /// (Open_Off, or the toggle while it is open), else the door itself when in reach (the game's bots close the doors
    /// they open the same way). True when it did.
    /// </summary>
    internal static bool Close(MyDoorBase door, long identity, Vector3D at)
    {
        double now = Now;
        var buttons = ButtonsFor(door).Where(b => b.On(door) == DoorAction.Close && Usable(b, identity) && b.Distance(at) <= ReachMeters).ToList();
        if (buttons.Count > 0)
        {
            if (ButtonsFor(door).Any(b => Waiting(b, now)))
                return false;
            return buttons.OrderBy(b => b.Distance(at)).Any(b => Press(b, identity));
        }

        if (!door.Enabled || !door.IsWorking || !(door.AnyoneCanUse || door.HasPlayerAccess(identity)) || Vector3D.Distance(door.PositionComp.WorldAABB.Center, at) > ReachMeters)
            return false;
        door.SetOpenRequest(false, identity);
        return true;
    }

    /// <summary>The open doors of the room a body stands in that let its air out, nearest first, within reach.</summary>
    internal static List<MyDoorBase> LeakyDoors(MyCubeGrid grid, Vector3D at)
    {
        var list = new List<MyDoorBase>();
        var gas = grid?.GridSystems?.GasSystem;
        var room = gas?.GetSafeOxygenBlock(at)?.Room;
        if (room == null || room.IsAirtight)
            return list;
        var cells = RoomCells?.Invoke(gas, new object[] { room }) as HashSet<Vector3I>;
        if (cells == null)
            return list;
        foreach (var node in MyCubeGridGroups.Static.Mechanical.GetGroupNodes(grid))
        {
            foreach (var door in node.GetFatBlocks().OfType<MyDoorBase>())
            {
                if (!door.Open || door.CubeGrid != grid || Vector3D.Distance(door.PositionComp.WorldAABB.Center, at) > ReachMeters * 2)
                    continue;
                if (Touches(cells, door))
                    list.Add(door);
            }
        }

        return list.OrderBy(d => Vector3D.DistanceSquared(d.PositionComp.WorldAABB.Center, at)).ToList();
    }

    private static bool Touches(HashSet<Vector3I> cells, MyDoorBase door)
    {
        var min = door.Min;
        var max = door.Max;
        for (var it = new Vector3I_RangeIterator(ref min, ref max); it.IsValid(); it.MoveNext())
        {
            var c = it.Current;
            if (cells.Contains(c))
                return true;
            foreach (var dir in Base6Directions.IntDirections)
            {
                if (cells.Contains(c + dir))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Whether a press of this button, or another driving the same blocks, still works: within
    /// <see cref="QuietSeconds"/> of a crew press, or while a timer counts down, a vent cycles or a door moves, whoever
    /// started it (a cycle that never ends is cut by the hold's own <see cref="CycleSeconds"/>).</summary>
    private static bool Waiting(Button b, double now)
    {
        return (s_pressed.TryGetValue(b.Key, out var at) && now - at < QuietSeconds) || Busy(b);
    }

    private static bool Busy(Button b)
    {
        foreach (var block in b.Drives)
        {
            if (block.MarkedForClose)
                continue;
            if (block is IMyTimerBlock timer && timer.IsCountingDown)
                return true;
            if (block is IMyAirVent vent && (vent.Status == VentStatus.Pressurizing || vent.Status == VentStatus.Depressurizing) && vent.CanPressurize)
                return true;
            if (block is IMyDoor door && (door.Status == DoorStatus.Opening || door.Status == DoorStatus.Closing))
                return true;
        }

        return false;
    }

    /// <summary>Whether crew may press the button, and it still holds the item it was mapped from (a builder may
    /// change the slot within <see cref="CacheSeconds"/>).</summary>
    private static bool Usable(Button b, long identity)
    {
        var panel = b.Panel;
        return !panel.MarkedForClose && panel.IsWorking && (panel.AnyoneCanUse || panel.HasPlayerAccess(identity))
            && panel.Toolbar.GetItemAtIndex(b.Index) is MyToolbarItem item && ReferenceEquals(item, b.Item);
    }

    /// <summary>Presses a button as a player at the panel does (MyButtonPanel.ActivateButton, the server's half).</summary>
    private static bool Press(Button b, long identity)
    {
        var panel = b.Panel;
        var toolbar = panel.Toolbar;
        var item = toolbar.GetItemAtIndex(b.Index);
        if (item == null || !ReferenceEquals(item, b.Item))
            return false;
        toolbar.UpdateItemForIdentity(b.Index, identity, panel.AnyoneCanUse);
        if (!toolbar.IsEnabled(b.Index) || (!panel.AnyoneCanUse && item is MyToolbarItemTerminalGroup g && !g.PlayerHasAccessToAllBlocks(identity)))
            return false;
        s_pressed[b.Key] = Now;
        toolbar.ActivateItemAtIndex(b.Index);
        panel.PressButton(b.Index);
        return true;
    }

    /// <summary>The buttons that drive a door, from the map of its grid group (kept <see cref="CacheSeconds"/>).</summary>
    private static List<Button> ButtonsFor(MyDoorBase door)
    {
        var grid = door.CubeGrid;
        if (!s_cache.TryGetValue(grid.EntityId, out var cached) || Now - cached.At > CacheSeconds)
        {
            cached = (Now, Map(grid));
            foreach (var node in MyCubeGridGroups.Static.Logical.GetGroupNodes(grid))
                s_cache[node.EntityId] = cached;
            s_cache[grid.EntityId] = cached;
        }

        return cached.Doors.TryGetValue(door.EntityId, out var list) ? list : new List<Button>();
    }

    /// <summary>Every door a button panel of the group drives, with the buttons.</summary>
    private static Dictionary<long, List<Button>> Map(MyCubeGrid grid)
    {
        var map = new Dictionary<long, List<Button>>();
        foreach (var node in MyCubeGridGroups.Static.Logical.GetGroupNodes(grid))
        {
            foreach (var panel in node.GetFatBlocks().OfType<MyButtonPanel>())
            {
                int count = Math.Min(panel.BlockDefinition.ButtonCount, panel.Toolbar.ItemCount);
                for (int i = 0; i < count; i++)
                {
                    var item = panel.Toolbar.GetItemAtIndex(i);
                    if (item == null)
                        continue;
                    var b = new Button(panel, i, item);
                    Follow(item, b, null, 0);
                    foreach (var door in b.Drives.OfType<MyDoorBase>())
                    {
                        if (!map.TryGetValue(door.EntityId, out var list))
                            map[door.EntityId] = list = new List<Button>();
                        list.Add(b);
                    }
                }
            }
        }

        return map;
    }

    /// <summary>Collects what a toolbar item acts on into the button; a door named by the button itself keeps the
    /// action, a timer's actions are followed (<paramref name="timer"/>: the timer being followed, or null).</summary>
    private static void Follow(MyToolbarItem item, Button b, MyTimerBlock timer, int depth)
    {
        string action;
        IEnumerable<MyTerminalBlock> targets;
        switch (item)
        {
            case MyToolbarItemTerminalBlock block:
                action = block.ActionId;
                targets = MyEntities.GetEntityById(block.BlockEntityId) is MyTerminalBlock t ? new[] { t } : Array.Empty<MyTerminalBlock>();
                break;
            case MyToolbarItemTerminalGroup group:
                action = group.ActionId;
                targets = GroupBlocks?.Invoke(group, null) is IEnumerable<MyTerminalBlock> blocks ? blocks.ToArray() : Array.Empty<MyTerminalBlock>();
                break;
            default:
                return;
        }

        foreach (var target in targets)
        {
            if (target == null)
                continue;
            if (b.Drives.Add(target) && target is MyDoorBase door && timer == null)
                b.Direct[door.EntityId] = action == "Open_On" ? DoorAction.Open : action == "Open_Off" ? DoorAction.Close : action == "Open" ? DoorAction.Toggle : DoorAction.Other;

            // A timer is followed again when reached by a shorter path, so the depth limit cuts the longest paths only.
            if (target is MyTimerBlock next && depth < TimerDepth && action != "Stop" && action != "OnOff_Off"
                && (!b.Expanded.TryGetValue(next.EntityId, out int expandedAt) || depth < expandedAt))
            {
                b.Expanded[next.EntityId] = depth;
                for (int i = 0; i < next.Toolbar.ItemCount; i++)
                {
                    var inner = next.Toolbar.GetItemAtIndex(i);
                    if (inner != null)
                        Follow(inner, b, next, depth + 1);
                }
            }
        }
    }

    /// <summary>One button of a panel and every block it drives.</summary>
    internal sealed class Button
    {
        public Button(MyButtonPanel panel, int index, MyToolbarItem item)
        {
            Panel = panel;
            Index = index;
            Item = item;
        }

        public MyButtonPanel Panel { get; }

        public int Index { get; }

        /// <summary>The toolbar item the map was built from; a press checks the slot still holds it.</summary>
        public MyToolbarItem Item { get; }

        public (long, int) Key => (Panel.EntityId, Index);

        /// <summary>The doors, vents, timers and other blocks it acts on, through timers too.</summary>
        public HashSet<MyTerminalBlock> Drives { get; } = new();

        /// <summary>What it does to the doors it names itself.</summary>
        public Dictionary<long, DoorAction> Direct { get; } = new();

        /// <summary>The timers followed, with the shallowest depth each was followed from.</summary>
        public Dictionary<long, int> Expanded { get; } = new();

        /// <summary>What a press does to a door; a toggle opens a closed door and closes an open one.</summary>
        public DoorAction On(MyDoorBase door)
        {
            if (!Direct.TryGetValue(door.EntityId, out var action))
                return DoorAction.Cycle;
            if (action == DoorAction.Toggle)
                return door.Open ? DoorAction.Close : DoorAction.Open;
            return action;
        }

        public double Distance(Vector3D at) => Vector3D.Distance(Panel.PositionComp.WorldAABB.Center, at);
    }
}
