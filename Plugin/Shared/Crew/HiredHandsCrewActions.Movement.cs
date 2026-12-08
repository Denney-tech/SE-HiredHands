using HiredHands.Core;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.World;
using Shared.Plugin;
using VRage.Utils;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// The movement rule: crew walk, and the plugin teleports one only when <see cref="MoveWatch"/> says it is stuck on
/// the way to its own work (its post, its bed, the block it is repairing, a field job's place on the ground), or left
/// behind by its grid.
/// <see cref="CrewWatch"/> calls <see cref="WatchMovement"/> about twice a second.
/// </summary>
/// <remarks>
/// The goal is what the HH_Target actions last aimed at, not the vanilla AI target: vanilla clears that target as
/// soon as a walk fails (MyAiTargetBase.GotoFailed), so a bot that cannot reach its goal would never show one.
/// </remarks>
public partial class HiredHandsCrewActions
{
    /// <summary>A goal aimed at within this many seconds is still being pursued (trees re-aim every tick).</summary>
    private const double GoalActiveSeconds = 5;

    private readonly MoveWatch m_moveWatch = new MoveWatch();

    private MyCubeGrid m_goalGrid;

    private Vector3I m_goalMin;

    private Vector3I m_goalMax;

    private Base6Directions.Direction m_goalUp;

    /// <summary>The goal point in the grid's space, so it follows a moving grid.</summary>
    private Vector3D m_goalLocal;

    private double m_goalSetAt = double.NegativeInfinity;

    /// <summary>The goal is a place on a planet's ground (a field job's walk), not a block: <see cref="m_goalWorld"/>.</summary>
    private bool m_groundGoal;

    private Vector3D m_goalWorld;

    private static double Now => MySession.Static?.ElapsedPlayTime.TotalSeconds ?? 0;

    /// <summary>Records the block the tree is walking to: its cells, its up, and the world point of the walk.</summary>
    private void RememberGoal(MyCubeGrid grid, Vector3I min, Vector3I max, Base6Directions.Direction up, Vector3D worldGoal)
    {
        m_groundGoal = false;
        m_goalGrid = grid;
        m_goalMin = min;
        m_goalMax = max;
        m_goalUp = up;
        m_goalLocal = Vector3D.Transform(worldGoal, grid.PositionComp.WorldMatrixNormalizedInv);
        m_goalSetAt = Now;
    }

    /// <summary>Records a walk to a place on a planet's ground (field jobs, Phase 10): stuck on the way (down from a
    /// vehicle's deck, say), the bot is moved to the ground there.</summary>
    private void RememberGroundGoal(Vector3D worldGoal)
    {
        m_goalGrid = null;
        m_groundGoal = true;
        m_goalWorld = worldGoal;
        m_goalSetAt = Now;
    }

    /// <summary>The bot is at its work (in welder reach, say): it has no walking goal until the tree aims again.</summary>
    private void ArrivedAtGoal()
    {
        m_goalSetAt = double.NegativeInfinity;
    }

    internal void WatchMovement(double now)
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || character.IsDead || character.MarkedForClose)
            return;

        if (DoorControls.Holding(a.IdentityId))
        {
            m_moveWatch.Paused(now); // waiting at a door for its button's cycle (Phase 16) isn't being stuck
            return;
        }

        var position = character.PositionComp.GetPosition();
        var sample = new MoveSample { Seated = character.Parent != null };
        var goalGrid = m_goalGrid;
        bool hasGoal = goalGrid != null && !goalGrid.MarkedForClose && now - m_goalSetAt <= GoalActiveSeconds;
        bool groundGoal = !hasGoal && m_groundGoal && now - m_goalSetAt <= GoalActiveSeconds && FieldVoxels.PlanetAt(m_goalWorld) != null;
        if (hasGoal)
        {
            sample.HasGoal = true;
            sample.GoalKey = goalGrid.EntityId ^ ((long)m_goalMin.GetHashCode() << 20);
            sample.GoalDistance = Vector3D.Distance(position, Vector3D.Transform(m_goalLocal, goalGrid.WorldMatrix));
        }
        else if (groundGoal)
        {
            sample.HasGoal = true;
            sample.GoalKey = Vector3I.Round(m_goalWorld).GetHashCode();
            sample.GoalDistance = Vector3D.Distance(position, m_goalWorld);
        }

        // A squad member's home is the ship its leader sits in; on foot, the leader has none. Only a member moving with
        // its leader (Follow, Regroup) is left behind; one holding or attacking stays put.
        var leaderSeat = a.InGroup && MovesWithLeader(a) ? LeaderSeat(a) : null;
        var homeGrid = a.InGroup ? leaderSeat?.CubeGrid : MyEntities.GetEntityById(a.GridId) as MyCubeGrid;
        if (homeGrid != null && !homeGrid.MarkedForClose)
        {
            sample.HasHome = true;
            sample.HomeDistance = GroupBox(homeGrid).Distance(position);
        }

        var decision = m_moveWatch.Update(now, sample);
        if (decision == MoveDecision.None)
            return;

        m_moveWatch.Teleported(now); // also when no spot is found, so a failed search isn't retried every sample
        if (decision == MoveDecision.LeftBehind && leaderSeat != null && BoardLeftBehind(a, character, leaderSeat))
            return;
        if (decision == MoveDecision.Stuck && hasGoal && SeatStuckPilot(a, character, goalGrid))
            return;

        MatrixD spot;
        string near;
        bool found;
        if (decision == MoveDecision.Stuck && groundGoal)
        {
            near = "its goal on the ground";
            var planet = FieldVoxels.PlanetAt(m_goalWorld);
            var up = FieldVoxels.Up(m_goalWorld);
            var feet = planet.GetClosestSurfacePointGlobal(m_goalWorld) + (up * 0.3);
            var forward = Vector3D.Reject(m_goalWorld - position, up);
            spot = MatrixD.CreateWorld(feet, forward.LengthSquared() > 0.01 ? Vector3D.Normalize(forward) : Vector3D.CalculatePerpendicularVector(up), up);
            found = true;
        }
        else if (decision == MoveDecision.Stuck)
        {
            near = "its goal";
            found = StandSpot.TryFind(goalGrid, m_goalMin, m_goalMax, m_goalUp, out spot);
        }
        else
        {
            var anchor = CrewBlocks.Find(a, CrewBlockKind.Post) ?? CrewBlocks.Find(a, CrewBlockKind.Bed);
            near = anchor?.DisplayNameText ?? "its post";
            found = StandSpot.TryFind(anchor, out spot);
        }

        if (!found)
        {
            Common.Logger.Warning($"Crew {a.CrewId} is {decision} but no floor next to {near} was found");
            return;
        }

        if (SpotWithoutAir(a, character, spot))
        {
            Common.Logger.Info($"Crew {a.CrewId} is {decision}, but it has no helmet and there is no air next to {near}; it stays");
            return;
        }

        character.Teleport(spot);
        var grid = decision == MoveDecision.Stuck ? goalGrid : MyEntities.GetEntityById(a.GridId) as MyCubeGrid;
        if (character.Physics != null)
            character.Physics.LinearVelocity = grid?.Physics?.LinearVelocity ?? Vector3.Zero;
        Bot.Navigation.StopImmediate(true);
        AiTargetBase.UnsetTarget();
        CrewRegistry.ClearReports(a.IdentityId);
        Common.Logger.Info($"Crew {a.CrewId} was {decision}; moved next to {near}");
        ModLink.SendEvent(a.IdentityId, "teleported", decision.ToString());
    }

    /// <summary>Puts a squad member its leader's ship left behind into a free seat aboard (not a control seat), as a
    /// player's seat change would; false when none is free, and it lands next to the leader's seat instead.</summary>
    private bool BoardLeftBehind(Assignment a, MyCharacter character, MyCockpit leaderSeat)
    {
        var seat = FreeSeat(leaderSeat.CubeGrid, a.IdentityId, leaderSeat.PositionComp.GetPosition(), false);
        MatrixD spot;
        if (seat != null && SeatWithoutAir(a, character, seat))
        {
            Common.Logger.Info($"Crew {a.CrewId} is LeftBehind, but it has no helmet and {seat.DisplayNameText} has no air; it stays");
            return true;
        }

        if (seat == null)
        {
            if (!StandSpot.TryFind(leaderSeat, out spot))
            {
                Common.Logger.Warning($"Crew {a.CrewId} is LeftBehind but its leader's ship has no free seat or floor");
                return true;
            }

            if (SpotWithoutAir(a, character, spot))
            {
                Common.Logger.Info($"Crew {a.CrewId} is LeftBehind, but it has no helmet and there is no air next to {leaderSeat.DisplayNameText}; it stays");
                return true;
            }

            character.Teleport(spot);
            if (character.Physics != null)
                character.Physics.LinearVelocity = leaderSeat.CubeGrid.Physics?.LinearVelocity ?? Vector3.Zero;
        }
        else
        {
            SeatTeleported(seat, character);
        }

        Bot.Navigation.StopImmediate(true);
        AiTargetBase.UnsetTarget();
        CrewRegistry.ClearReports(a.IdentityId);
        var where = seat?.DisplayNameText ?? "next to " + leaderSeat.DisplayNameText;
        Common.Logger.Info($"Crew {a.CrewId} was left behind by its leader's ship; moved to {where}");
        ModLink.SendEvent(a.IdentityId, "teleported", MoveDecision.LeftBehind + " " + where);
        return true;
    }

    /// <summary>
    /// A pilot stuck on its way to a free helm seat goes into the seat, not beside it (user, 2026-11-27): crew can't
    /// climb, and a small vehicle's cockpit may be reached only from outside it, up its side. Its own post, or any helm
    /// in a squad. False when the goal isn't such a seat.
    /// </summary>
    private bool SeatStuckPilot(Assignment a, MyCharacter character, MyCubeGrid goalGrid)
    {
        if (a.Role != CrewRole.Pilot || !(goalGrid.GetCubeBlock(m_goalMin)?.FatBlock is MyCockpit seat) || !seat.EnableShipControl || seat.Pilot != null
            || (!a.InSquad && seat.EntityId != a.PostId))
            return false;
        if (SeatWithoutAir(a, character, seat))
        {
            Common.Logger.Info($"Crew {a.CrewId} is Stuck on the way to its helm, but it has no helmet and {seat.DisplayNameText} has no air; it stays");
            return true;
        }

        SeatTeleported(seat, character);
        Bot.Navigation.StopImmediate(true);
        AiTargetBase.UnsetTarget();
        CrewRegistry.ClearReports(a.IdentityId);
        Common.Logger.Info($"Crew {a.CrewId} was Stuck on the way to its helm; moved into {seat.DisplayNameText}");
        ModLink.SendEvent(a.IdentityId, "teleported", MoveDecision.Stuck + " " + seat.DisplayNameText);
        return true;
    }

    /// <summary>
    /// Into a seat by teleport. The seat records where its pilot sat down from and puts a bot back there unchecked when
    /// it gets up (MyCockpit.RemovePilot); here that is inside the seat block, which a moving hull's collision kills
    /// it for. Not recorded, the game finds the bot a way out when it gets up (FindBotExitPosition).
    /// </summary>
    private static void SeatTeleported(MyCockpit seat, MyCharacter character)
    {
        character.Teleport(seat.WorldMatrix);
        seat.AttachPilot(character, MyUtils.GetRandomInt(1000000), storeOriginalPilotWorld: false);
    }

    private static BoundingBoxD GroupBox(MyCubeGrid grid)
    {
        var box = BoundingBoxD.CreateInvalid();
        foreach (var node in MyCubeGridGroups.Static.Mechanical.GetGroupNodes(grid))
            box.Include(node.PositionComp.WorldAABB);
        return box;
    }
}
