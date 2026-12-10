using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.GameSystems;
using VRage.Game;
using VRage.Game.AI;
using Shared.Plugin;
using VRage.Game.Entity;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// Walking across a vehicle's deck near a planet (Phase 8). There the game's pathfinder maps only voxels and static grids
/// (MyRDPathfinding.GetNavigationArea picks the planet's area within 500 m of its surface; MyNavigationInputMesh adds
/// static entities only), so a bot can't plan a path on a rover or a landed ship. Every walk in the crew tree goes
/// through <c>HH_GotoUntilArrival</c>: standing on such a deck with its goal aboard, the bot finds its way over the
/// floor cells (<see cref="DeckPath"/>) and walks it step by step; anywhere else it is the game's own GotoUntilArrival.
/// </summary>
public partial class HiredHandsCrewActions
{
    /// <summary>The planet's navigation area reaches this far from its surface (MyRDPathfinding.GetNavigationArea).</summary>
    private const double PlanetNavigationMeters = 500;

    /// <summary>The walk is planned again this often, from where the bot is (the deck may have changed).</summary>
    private const double DeckReplanSeconds = 2;

    /// <summary>No 0.3 m closer in this long: blocked, the walk fails as the game's does.</summary>
    private const double DeckStallSeconds = 5;

    /// <summary>A seat is sat in from this close (MyAstronautActions.IsWithinCockpitAttachDistance).</summary>
    private const double SeatReachMeters = 2.5;

    private readonly List<DeckCell> m_deckPath = new List<DeckCell>();

    private readonly List<MyEntity> m_deckNear = new List<MyEntity>();

    private int m_deckStep;

    private double m_deckPlannedAt = -1;

    private double m_deckBest;

    private double m_deckBestAt;

    /// <summary>The goal cell last reported as out of reach over the deck, so it is reported once.</summary>
    private Vector3I? m_deckToldNoWay;

    /// <summary>When the walk began while the game's navigation still placed the bot where it was (see
    /// <see cref="NavigationLags"/>); -1 once the walk is planned.</summary>
    private double m_deckHeldSince = -1;

    /// <summary>The longest a walk waits for the navigation to catch up with the body.</summary>
    private const double NavigationLagSeconds = 1;

    [MyBehaviorTreeAction("HH_GotoUntilArrival", MyBehaviorTreeActionType.INIT)]
    protected void Init_DeckGoto()
    {
        m_deckPath.Clear();
        m_deckPlannedAt = -1;
        m_deckBest = double.MaxValue;
        m_deckBestAt = Now;
        m_deckHeldSince = -1;
        if (NavigationLags())
            m_deckHeldSince = Now;
        else
            Init_GotoUntilArrival();
    }

    /// <summary>
    /// Whether the game's navigation still has the bot more than 1 m from its body. It copies the body's place only in
    /// its own update, so in the tick a crew member gets out of a seat it still stands in the seat. A walk planned then
    /// starts from inside the block, which the route planner can't walk from, so it flies the whole way on the jetpack
    /// (MyBotRoutePlanner.PlanGoto), slowly and bumping along the floor.
    /// </summary>
    private bool NavigationLags()
    {
        var character = Bot?.HumanoidEntity;
        return character != null
            && Vector3D.DistanceSquared(Bot.Navigation.PositionAndOrientation.Translation, character.PositionComp.GetPosition()) > 1;
    }

    /// <summary>The game's GotoUntilArrival, or on a vehicle's deck near a planet a walk over its floor cells.</summary>
    [MyBehaviorTreeAction("HH_GotoUntilArrival")]
    protected MyBehaviorTreeState DeckGoto([BTParam] float arrivalRadius)
    {
        if (m_deckHeldSince >= 0)
        {
            if (NavigationLags() && Now - m_deckHeldSince < NavigationLagSeconds)
                return MyBehaviorTreeState.RUNNING;
            m_deckHeldSince = -1;
            Init_GotoUntilArrival();
        }

        var character = Bot?.HumanoidEntity;
        if (character == null || !AiTargetBase.HasTarget())
            return GotoUntilArrival(arrivalRadius);
        UpdateGridRelativeNavTarget();
        var feet = character.PositionComp.GetPosition();
        var target = AiTargetBase.GetTargetPosition(feet);
        if (GoalWithoutAir(target) || GoalTooDeep(target))
        {
            // No helmet, and no air there (Phase 16), or deeper under water than its pressure allows: the walk fails
            // before it starts, so the tree tries something else.
            Bot.Navigation.StopImmediate(true);
            return MyBehaviorTreeState.FAILURE;
        }

        Vector3D down;
        var deck = DeckUnder(feet, target, out down);
        if (deck == null)
            return GotoUntilArrival(arrivalRadius);

        var centre = character.PositionComp.WorldAABB.Center;
        double left = Vector3D.Distance(centre, target);
        if (left <= arrivalRadius)
            return DeckArrived();
        if (left < m_deckBest - 0.3)
        {
            m_deckBest = left;
            m_deckBestAt = Now;
        }
        else if (Now - m_deckBestAt > DeckStallSeconds)
        {
            // Pressed against the goal (a seat's own collision): near enough is there; otherwise blocked.
            if (left <= Math.Max(arrivalRadius, SeatReachMeters))
                return DeckArrived();
            var at = deck.WorldToGridInteger(feet - (down * (deck.GridSize * 0.3)));
            string next = m_deckStep < m_deckPath.Count ? Grid(m_deckPath[m_deckStep]).ToString() : "the goal";
            Common.Logger.Info($"Crew {Assignment?.CrewId}: deck walk on {deck.DisplayName} blocked at cell {at}, stepping to {next}, {left:0.0} m from the goal");
            Bot.Navigation.StopImmediate(true);
            AiTargetBase.GotoFailed();
            return MyBehaviorTreeState.FAILURE;
        }

        if (m_deckPlannedAt < 0 || Now - m_deckPlannedAt > DeckReplanSeconds)
        {
            if (!PlanDeckWalk(deck, feet, target, down, arrivalRadius, true))
            {
                // A way over the deck that only airless cells block (Phase 16): no walk, not the game's unchecked one.
                if (RouteNeedsAir() && PlanDeckWalk(deck, feet, target, down, arrivalRadius, false))
                {
                    m_deckPath.Clear();
                    Common.Logger.Info($"Crew {Assignment?.CrewId} has no helmet, and the only way over {deck.DisplayName}'s deck has no air");
                    Bot.Navigation.StopImmediate(true);
                    return MyBehaviorTreeState.FAILURE;
                }

                // No way over the cells, but within reach of a seat (as after a stuck teleport): sitting decides.
                if (left <= SeatReachMeters && deck.GetCubeBlock(deck.WorldToGridInteger(target))?.FatBlock is MyCockpit)
                    return DeckArrived();
                return GotoUntilArrival(arrivalRadius);
            }
        }

        Bot.Navigation.GotoNoPath(DeckWaypoint(deck, feet, target, down), 0.1f, deck);
        return MyBehaviorTreeState.RUNNING;
    }

    [MyBehaviorTreeAction("HH_GotoUntilArrival", MyBehaviorTreeActionType.POST)]
    protected void Post_DeckGoto()
    {
        m_deckPath.Clear();
        Post_GotoUntilArrival();
    }

    private static Vector3D Level(Vector3D v, Vector3D down)
    {
        return v - (down * Vector3D.Dot(v, down));
    }

    private static Vector3I Grid(DeckCell c)
    {
        return new Vector3I(c.X, c.Y, c.Z);
    }

    private static DeckCell Cell(Vector3I v)
    {
        return new DeckCell(v.X, v.Y, v.Z);
    }

    private MyBehaviorTreeState DeckArrived()
    {
        Bot.Navigation.StopImmediate(true);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>The moving grid the bot stands on near a planet, with its goal aboard; null where the game's own paths
    /// work (space, a static grid, the ground, or a goal off the deck).</summary>
    private MyCubeGrid DeckUnder(Vector3D feet, Vector3D target, out Vector3D down)
    {
        down = Vector3D.Zero;
        var gravity = (Vector3D)MyGravityProviderSystem.CalculateNaturalGravityInPoint(feet);
        if (gravity.LengthSquared() < 0.01)
            return null;
        var planet = MyGamePruningStructure.GetClosestPlanet(feet);
        if (planet == null || Vector3D.Distance(planet.GetClosestSurfacePointGlobal(feet), feet) >= PlanetNavigationMeters)
            return null;
        down = Vector3D.Normalize(gravity);
        var box = new BoundingBoxD(feet - 3, feet + 3);
        m_deckNear.Clear();
        MyGamePruningStructure.GetTopMostEntitiesInBox(ref box, m_deckNear);
        MyCubeGrid deck = null;
        foreach (var e in m_deckNear)
        {
            var g = e as MyCubeGrid;
            if (g != null && !g.IsStatic && !g.MarkedForClose && g.GetCubeBlock(g.WorldToGridInteger(feet + (down * (g.GridSize * 0.3)))) != null)
            {
                deck = g;
                break;
            }
        }

        m_deckNear.Clear();
        if (deck == null)
            return null;
        var t = deck.WorldToGridInteger(target);
        bool aboard = t.X >= deck.Min.X - 1 && t.X <= deck.Max.X + 1 && t.Y >= deck.Min.Y - 1 && t.Y <= deck.Max.Y + 1
            && t.Z >= deck.Min.Z - 1 && t.Z <= deck.Max.Z + 1;
        return aboard ? deck : null;
    }

    /// <summary>Finds the cells to walk from where the bot stands to beside its goal; false when there is no way.</summary>
    private bool PlanDeckWalk(MyCubeGrid deck, Vector3D feet, Vector3D target, Vector3D down, float arrivalRadius, bool checkAir)
    {
        m_deckPlannedAt = Now;
        m_deckStep = 0;
        var downStep = Base6Directions.GetIntVector(deck.WorldMatrix.GetClosestDirection(down));
        int height = deck.GridSizeEnum == MyCubeSize.Large ? 1 : 4;
        var start = Cell(deck.WorldToGridInteger(feet - (down * (deck.GridSize * 0.3))));
        double near = Math.Max(arrivalRadius, deck.GridSize * 1.05);
        var goal = Level(target, down);
        Func<DeckCell, bool> isGoal = c => Vector3D.Distance(Level(deck.GridIntegerToWorld(Grid(c)), down), goal) <= near;
        Func<DeckCell, bool> standable = c => StandSpot.IsStandable(deck, Grid(c), downStep, height);

        // Without a helmet, only over cells with air. Where it stands now is let through, and the goal's cells when
        // the goal is a pressurized seat, which gives its own air to whoever sits in it.
        double wanted = checkAir && RouteNeedsAir() ? AirWanted(Assignment, Bot.HumanoidEntity) : 0;
        bool seatGoal = deck.GetCubeBlock(deck.WorldToGridInteger(target))?.FatBlock is MyCockpit seat && seat.BlockDefinition.IsPressurized;
        Func<DeckCell, bool> walkable = wanted <= 0
            ? standable
            : c => standable(c) && (c.Equals(start) || (seatGoal && isGoal(c)) || CellAir(deck, Grid(c)) >= wanted);
        if (DeckPath.Find(start, Cell(downStep), walkable, isGoal, m_deckPath))
            return true;
        var t = deck.WorldToGridInteger(target);
        if (m_deckToldNoWay != t && !(checkAir && RouteNeedsAir()))
        {
            m_deckToldNoWay = t;
            Common.Logger.Info($"Crew {Assignment?.CrewId}: no way over {deck.DisplayName}'s deck from cell {Grid(start)} (standable {walkable(start)}, down {downStep}) to within {near:0.0} m of cell {t}");
        }

        return false;
    }

    /// <summary>Whether this walk keeps to air: a crew member without a helmet, except on its walk to air.</summary>
    private bool RouteNeedsAir()
    {
        return Assignment != null && Breathing(Bot?.HumanoidEntity) && !(m_careBlock != null && m_careNeed == Need.Air);
    }

    /// <summary>The air in a deck cell: its room's, else the planet's.</summary>
    private static double CellAir(MyCubeGrid deck, Vector3I cell)
    {
        var at = deck.GridIntegerToWorld(cell);
        var room = deck.GridSystems?.GasSystem?.GetSafeOxygenBlock(at)?.Room;
        if (room == null)
            return MyOxygenProviderSystem.GetOxygenInPoint(at);
        return room.IsAirtight ? room.OxygenLevel(deck.GridSize) : room.EnvironmentOxygen;
    }

    /// <summary>Where to step now: the next cell of the walk (on its floor), then the goal itself.</summary>
    private Vector3D DeckWaypoint(MyCubeGrid deck, Vector3D feet, Vector3D target, Vector3D down)
    {
        while (m_deckStep < m_deckPath.Count)
        {
            var point = deck.GridIntegerToWorld(Grid(m_deckPath[m_deckStep])) + (down * (deck.GridSize * 0.5));
            if (Level(point - feet, down).Length() > deck.GridSize * 0.25)
                return point;
            m_deckStep++;
        }

        return target;
    }
}
