using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Blocks;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.Weapons;
using Sandbox.ModAPI;
using Shared.Patches;
using VRage.Game;
using VRage.Game.AI;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// Building projections (user, 2026-11-26), only those a player ordered (the projector's "Crew: weld projection",
/// <see cref="CrewRegistry.WeldOrders"/>), after all repairs. A projected block joins a batch like a damaged one,
/// needing its whole component list. The bot walks within the welder's reach, aims its hand welder at the block and
/// fires: the welder, handed that block as a real weld is handed its AimedBlock, places it with its own projection
/// code and checks (<see cref="WelderPatches"/>), and the bot then welds that new
/// block to completion before it places another. No engineer places a block while one crew placed is unfinished and
/// nobody is working on it, so no half-built block gets walled in. An idle engineer mentions an unordered projection
/// once ("projection-available"), never one that ship welders build (printers, shipyards).
/// </summary>
public partial class HiredHandsCrewActions
{
    /// <summary>Firing at a projected block this long without the welder placing it gives up on it for now.</summary>
    private const double PlaceTimeoutSeconds = 4;

    /// <summary>A printer verdict is judged again after this long (welders may be added or removed).</summary>
    private const double PrinterVerdictSeconds = 60;

    /// <summary>Whether a projector's current blueprint is built by ship welders, per projector: blueprint, verdict
    /// and when it was judged.</summary>
    private static readonly Dictionary<long, (string Blueprint, bool Printed, double At)> PrinterVerdicts = new();

    private static readonly List<VRage.Game.Entity.MyEntity> NearEntities = new();

    private double m_placeSince = -1;

    /// <summary>Where the block the welder just placed will be, while it isn't there yet.</summary>
    private MyCubeGrid m_pendingGrid;

    private Vector3I m_pendingCell;

    private double m_pendingSince;

    private static bool IsProjected(MySlimBlock block) => block?.CubeGrid?.Projector != null;

    /// <summary>The projectors of the grid group whose projections can be welded now.</summary>
    private static IEnumerable<MyProjectorBase> Projectors(MyCubeGrid home)
    {
        foreach (var grid in MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home))
        {
            if (grid.MarkedForClose || grid.Projector != null)
                continue;
            foreach (var fat in grid.GetFatBlocks())
            {
                if (fat is MyProjectorBase p && !p.MarkedForClose && p.IsWorking && p.AllowWelding && p.ProjectedGrid != null)
                    yield return p;
            }
        }
    }

    private static string BlueprintOf(MyProjectorBase p)
    {
        return WeldOrders.Blueprint(p.ProjectedGrid.DisplayName, ((Sandbox.ModAPI.Ingame.IMyProjector)p).TotalBlocks);
    }

    /// <summary>
    /// The blocks of ordered projections the welder could place now, no other engineer holds and this one may weld.
    /// Mentions each unordered projection of its faction once (the mod says it on the radio, once per blueprint).
    /// </summary>
    private List<MySlimBlock> ProjectedWork(MyCubeGrid home, Assignment a, double now)
    {
        var result = new List<MySlimBlock>();
        if (!WelderPatches.Patched)
            return result;
        long owner = a.IdentityId;
        foreach (var p in Projectors(home))
        {
            if (((Sandbox.ModAPI.Ingame.IMyProjector)p).BuildableBlocksCount <= 0)
                continue;
            if (!CrewRegistry.WeldOrders.Contains(p.EntityId))
            {
                if (SameSide(p, owner) && !PrintedByShipWelders(p))
                    ReportOnce(a, PluginProtocol.ProjectionAvailableEvent, WeldOrders.PromptDetail(p.EntityId, BlueprintOf(p), p.DisplayNameText));
                continue;
            }

            if (PlacementBlocked(owner, now, p.CubeGrid))
                continue;
            foreach (var block in p.ProjectedGrid.GetBlocks())
            {
                if (p.CanBuild(block, false) == BuildCheckResult.OK && !IsWaiting(block, now)
                    && !Reservations.IsHeldByOther(owner, KeyOf(block), now) && Researched(block, owner))
                    result.Add(block);
            }
        }

        return result;
    }

    /// <summary>Whether the projector belongs to the crew member or its faction.</summary>
    private static bool SameSide(MyProjectorBase p, long identityId)
    {
        var relation = p.GetUserRelationToOwner(identityId);
        return relation == MyRelationsBetweenPlayerAndBlock.Owner || relation == MyRelationsBetweenPlayerAndBlock.FactionShare;
    }

    /// <summary>
    /// Whether ship welders build this projection: a missile or drone printer, or a shipyard. True when the welding
    /// sphere of any functional ship welder, on any grid, reaches a block of it that isn't built yet. Judged at most
    /// once a minute per blueprint.
    /// </summary>
    private static bool PrintedByShipWelders(MyProjectorBase p)
    {
        string blueprint = BlueprintOf(p);
        double now = Sandbox.Game.World.MySession.Static.ElapsedPlayTime.TotalSeconds;
        if (PrinterVerdicts.TryGetValue(p.EntityId, out var verdict) && verdict.Blueprint == blueprint && now - verdict.At < PrinterVerdictSeconds)
            return verdict.Printed;

        bool printed = false;
        var projected = p.ProjectedGrid;
        var box = projected.PositionComp.WorldAABB.GetInflated(10);
        NearEntities.Clear();
        MyEntities.GetTopMostEntitiesInBox(ref box, NearEntities);
        foreach (var grid in NearEntities.OfType<MyCubeGrid>().ToList())
        {
            if (printed || grid.Projector != null || grid.MarkedForClose)
                continue;
            foreach (var tool in grid.GetFatBlocks().OfType<MyShipToolBase>())
            {
                if (tool is not Sandbox.ModAPI.Ingame.IMyShipWelder || !tool.IsFunctional)
                    continue;
                var local = tool.DetectorSphere;
                var sphere = new BoundingSphereD(Vector3D.Transform(local.Center, grid.WorldMatrix), local.Radius);
                if (projected.GetBlocks().Any(b => b.WorldAABB.Intersects(sphere) && p.CanBuild(b, false) != BuildCheckResult.AlreadyBuilt))
                {
                    printed = true;
                    break;
                }
            }
        }

        PrinterVerdicts[p.EntityId] = (blueprint, printed, now);
        return printed;
    }

    /// <summary>
    /// Whether a block crew placed on <paramref name="grid"/> is unfinished while no engineer works on it (it waits
    /// for parts, or its engineer left): then nobody places another there, so it can't be walled in.
    /// </summary>
    private bool PlacementBlocked(long owner, double now, MyCubeGrid grid)
    {
        foreach (var kv in CrewRegistry.Placed.ToList())
        {
            if (kv.Key.GridId != grid.EntityId)
                continue;
            var block = grid.GetCubeBlock(kv.Key.Cell);
            if (block == null || block.IsFullIntegrity)
            {
                if (block != null || now - kv.Value > 5)
                    CrewRegistry.Placed.Remove(kv.Key); // finished, or gone
                continue;
            }

            if (block != m_repair && !Reservations.IsActiveForOther(owner, KeyOf(block), now))
                return true;
        }

        return false;
    }

    /// <summary>Where a block is to be worked on: the real grid and cells (a projected block's are where the real
    /// one will be), and its up direction there.</summary>
    private static MyCubeGrid WorkArea(MySlimBlock block, out Vector3I min, out Vector3I max, out Base6Directions.Direction up)
    {
        var projector = block.CubeGrid.Projector;
        if (projector == null)
        {
            min = block.Min;
            max = block.Max;
            up = block.Orientation.Up;
            return block.CubeGrid;
        }

        var real = projector.CubeGrid;
        var a = RealCell(block, block.Min);
        var b = RealCell(block, block.Max);
        min = Vector3I.Min(a, b);
        max = Vector3I.Max(a, b);
        var upWorld = block.CubeGrid.WorldMatrix.GetDirectionVector(block.Orientation.Up);
        up = Base6Directions.GetClosestDirection((Vector3)Vector3D.TransformNormal(upWorld, real.PositionComp.WorldMatrixNormalizedInv));
        return real;
    }

    /// <summary>A projected cell's cell on the projector's grid (as MyProjectorBase.BuildInternal maps it).</summary>
    private static Vector3I RealCell(MySlimBlock projected, Vector3I cell)
    {
        var real = projected.CubeGrid.Projector.CubeGrid;
        return real.WorldToGridInteger(projected.CubeGrid.GridIntegerToWorld(cell));
    }

    /// <summary>
    /// Fires the hand welder at the projected block so the welder places it, then switches to welding the new block.
    /// The caller has equipped the welder, checked the first component is carried, and stands within reach.
    /// </summary>
    private MyBehaviorTreeState PlaceProjected(Assignment a, MyCharacter character, MySlimBlock block)
    {
        if (TakePlacement(a, character))
            return MyBehaviorTreeState.RUNNING; // welding the placed block from the next tick
        var p = block.CubeGrid.Projector;
        if (p == null || PlacementBlocked(a.IdentityId, Now, p.CubeGrid))
        {
            WelderPatches.Disarm(character.EntityId);
            return StopWelding(MyBehaviorTreeState.FAILURE);
        }

        // No aimed real block (MyEngineerToolBase.GetTargetBlock); the welder is handed the projected one instead.
        character.AimedGrid = 0;
        WelderPatches.Arm(character.EntityId, block);
        if (m_placeSince < 0)
            m_placeSince = Now;
        else if (Now - m_placeSince > PlaceTimeoutSeconds)
        {
            // The welder didn't place it: research, block limits, safe zone or something in the way.
            WelderPatches.Disarm(character.EntityId);
            m_placeSince = -1;
            ReportOnce(a, "cannot-place", block.BlockDefinition.DisplayNameText);
            WaitForParts(block);
            Reservations.Release(a.IdentityId, KeyOf(block));
            m_repair = null;
            return StopWelding(MyBehaviorTreeState.FAILURE);
        }

        return MyBehaviorTreeState.RUNNING;
    }

    /// <summary>
    /// Takes up what the welder placed (perhaps another block than aimed at, on its ray): the bot welds that block
    /// next. Called first by HH_PickRepair (which runs before HH_Weld and would otherwise drop the projected block as
    /// built) and by the placement. True while a placement is being taken up: <see cref="m_pendingGrid"/> stays set
    /// until the block is on the grid (the build is a server event), then <see cref="m_repair"/> is that block.
    /// </summary>
    private bool TakePlacement(Assignment a, MyCharacter character)
    {
        if (WelderPatches.TakePlaced(character.EntityId, out var projector, out var cell))
        {
            m_placeSince = -1;
            m_pendingGrid = projector.CubeGrid;
            m_pendingCell = cell;
            m_pendingSince = Now;
            CrewRegistry.Placed[(m_pendingGrid.EntityId, m_pendingCell)] = Now;
        }

        if (m_pendingGrid == null)
            return false;
        var built = m_pendingGrid.MarkedForClose ? null : m_pendingGrid.GetCubeBlock(m_pendingCell);
        if (built == null)
        {
            if (Now - m_pendingSince < 2)
                return true;
            Shared.Plugin.Common.Logger.Warning($"A block the welder placed at {m_pendingCell} never appeared");
            m_pendingGrid = null;
            return true;
        }

        m_pendingGrid = null;
        if (m_repair != null)
            Reservations.Release(a.IdentityId, KeyOf(m_repair));
        m_repair = built;
        m_helping = false;
        Reservations.TryReserve(a.IdentityId, KeyOf(built), Now);
        Reservations.SetActive(a.IdentityId, KeyOf(built));
        ModLink.SendEvent(a.IdentityId, "placed", built.BlockDefinition.DisplayNameText);
        return true;
    }
}
