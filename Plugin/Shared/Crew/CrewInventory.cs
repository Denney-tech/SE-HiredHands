using System.Collections.Generic;
using System.Linq;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using VRage;
using VRage.Game;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// The grid's stores as a crew member uses them: the cargo containers, connectors and assembler outputs of its grid
/// group that it may open (<c>HasPlayerAccess</c>, the terminal rule), each used only from within a player's reach
/// (<see cref="MyConstants.DEFAULT_INTERACTIVE_DISTANCE"/> from the head). Item counts are whole units.
/// </summary>
internal static class CrewInventory
{
    /// <summary>How far a player reaches to open a block: 5 m (MyConstants.DEFAULT_INTERACTIVE_DISTANCE).</summary>
    public static readonly float UseReach = MyConstants.DEFAULT_INTERACTIVE_DISTANCE;

    /// <summary>Where items can be taken from: cargo, connectors, and what assemblers have made.</summary>
    public static IEnumerable<MyTerminalBlock> Sources(MyCubeGrid home, long identityId)
    {
        return Blocks(home, identityId).Where(b => b is MyCargoContainer || b is MyShipConnector || b is MyAssembler);
    }

    /// <summary>Where items can be put: cargo and connectors.</summary>
    public static IEnumerable<MyTerminalBlock> Stores(MyCubeGrid home, long identityId)
    {
        return Blocks(home, identityId).Where(TakesDeposits);
    }

    /// <summary>Whether items can be put into the block (a cargo container or connector).</summary>
    public static bool TakesDeposits(MyTerminalBlock block)
    {
        return block is MyCargoContainer || block is MyShipConnector;
    }

    /// <summary>Assemblers that would build a queued item: working and assembling, not disassembling.</summary>
    public static IEnumerable<MyAssembler> Assemblers(MyCubeGrid home, long identityId)
    {
        return Blocks(home, identityId).OfType<MyAssembler>().Where(a => a.IsWorking && !a.DisassembleEnabled);
    }

    /// <summary>The inventory a crew member takes from or puts into: an assembler's output, otherwise the first.</summary>
    public static MyInventory InventoryOf(MyTerminalBlock block)
    {
        return block is MyAssembler assembler ? assembler.OutputInventory : block.GetInventory(0);
    }

    public static int Count(MyInventory inventory, MyDefinitionId item)
    {
        return inventory == null ? 0 : (int)inventory.GetItemAmount(item);
    }

    /// <summary>How many whole units of <paramref name="item"/> still fit.</summary>
    public static int Fits(MyInventory inventory, MyDefinitionId item)
    {
        return inventory == null ? 0 : (int)inventory.ComputeAmountThatFits(item);
    }

    /// <summary>Moves up to <paramref name="amount"/> whole units, as many as the source has and the target holds.</summary>
    public static int Move(MyInventory from, MyInventory to, MyDefinitionId item, int amount)
    {
        int n = System.Math.Min(amount, System.Math.Min(Count(from, item), Fits(to, item)));
        if (n <= 0)
            return 0;
        MyInventory.Transfer(from, to, item, MyItemFlags.None, (MyFixedPoint)n);
        return n;
    }

    /// <summary>Whether the eyes are within a player's reach of the block.</summary>
    public static bool InReach(Vector3D eyes, MyCubeBlock block)
    {
        return block.PositionComp.WorldAABB.Distance(eyes) <= UseReach;
    }

    /// <summary>The nearest of <paramref name="blocks"/> that passes <paramref name="useful"/>, or null.</summary>
    public static T Nearest<T>(IEnumerable<T> blocks, Vector3D from, System.Func<T, bool> useful)
        where T : MyCubeBlock
    {
        T best = null;
        double bestDistance = double.MaxValue;
        foreach (var block in blocks)
        {
            double d = Vector3D.DistanceSquared(from, block.PositionComp.WorldAABB.Center);
            if (d < bestDistance && useful(block))
            {
                best = block;
                bestDistance = d;
            }
        }

        return best;
    }

    /// <summary>"SteelPlate x3, Motor x1".</summary>
    public static string Describe(Dictionary<MyDefinitionId, int> items)
    {
        return string.Join(", ", items.Where(kv => kv.Value > 0).Select(kv => kv.Key.SubtypeName + " x" + kv.Value));
    }

    private static IEnumerable<MyTerminalBlock> Blocks(MyCubeGrid home, long identityId)
    {
        foreach (var grid in MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home))
        {
            if (grid.MarkedForClose || grid.Projector != null)
                continue;
            foreach (var fat in grid.GetFatBlocks())
            {
                if (fat is MyTerminalBlock block && block.IsFunctional && block.HasInventory && block.HasPlayerAccess(identityId))
                    yield return block;
            }
        }
    }
}
