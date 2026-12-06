using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Engine.Physics;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.EntityComponents;
using Sandbox.Game.World;
using Shared.Plugin;
using SpaceEngineers.Game.EntityComponents.GameLogic;
using VRage;
using VRage.Game;
using VRage.Game.AI;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// Crew field jobs (Phase 10; user decisions 2026-11-28; <see cref="FieldRules"/>), done as a player does them:
/// <list type="bullet">
/// <item><b>Mining</b> (a squad's miners on Mine, a posted miner on Duty within its area): the ore is found by reading
/// the voxels within the ore detector's 20 m (<see cref="FieldVoxels"/>), prospecting a ring of the area when none is
/// near. The miner digs a ramp of at most 35° down to it with its own hand drill, ore with the primary action (it falls
/// as floating pieces) and rock with the secondary (no yield), and picks the pieces up within a player's 3 m. On a
/// dedicated server the drill model is pointed where the bot aims (<see cref="PointDrill"/>).</item>
/// <item><b>Salvage</b> (a squad's engineers): its own grinder, one block at a time, within the grinder's reach; the
/// parts go into its inventory, as a player's. Only unowned grids and grids of factions at war with the leader's;
/// the reputation the game takes is the leader's (<see cref="Patches.ReputationPatches"/>).</item>
/// <item><b>Collecting</b> (quartermasters, and every worker for its own drops): loose items in the area.</item>
/// <item><b>Hauling:</b> a pack 90% full goes to the leader's vehicle's cargo (a posted miner's: its own grid), else
/// the nearest faction cargo in the area; with none, "no-cargo" and the work stops. On a planet the worker uses a store
/// it can reach from the ground beside the vehicle, as a player does, before one it must reach over the deck.</item>
/// <item><b>Scouting</b> (Explore): a ring around the order's point, as wide as the role's (<see cref="FieldRules.ScoutMeters"/>),
/// reporting ore, unowned or hostile grids and threats (<see cref="WatchField"/>).</item>
/// <item><b>Power:</b> below 20% suit energy, the worker recharges at a medical room or survival kit, as a player does.</item>
/// </list>
/// </summary>
public partial class HiredHandsCrewActions
{
    /// <summary>A hand drill cuts a sphere this far along its aim from the weapon's origin (MyHandDrill's
    /// MyDrillCutOut(1, 0.35 × DistanceMultiplier)); its sensor ray (-0.5 to 2.7 m) only finds what to cut. Each cut clears
    /// the voxels whose sample points lie inside the sphere, so a digger aims at a voxel this far away.</summary>
    private const double DrillCutOffset = 1.0;

    /// <summary>How far from the cut's centre a voxel still loses content: a cut takes 255 × (0.5 + 0.5 × (radius −
    /// distance)) from each voxel in the unit box round the sphere (MyVoxelGenerator.CutOutShapeWithProperties,
    /// MyShape.SignedDistanceToDensity), so one 0.9 m off clears in four or five shots and one 1.1 m off in about ten.</summary>
    private const double DrillCutSlack = 1.1;

    /// <summary>A loose item within this of the head is picked up, as a player's use key reaches (MyConstants).</summary>
    private static readonly float PickupReach = MyConstants.FLOATING_OBJ_INTERACTIVE_DISTANCE;

    /// <summary>A digger that gets no nearer its ore by this much in <see cref="DigStuckSeconds"/> gives up on it.</summary>
    private const double DigProgressMeters = 0.3;

    /// <summary>Long enough to sink through a layer of voxels with the basic drill.</summary>
    private const double DigStuckSeconds = 45;

    /// <summary>A prospect without ore in a whole ring waits this long before looking again.</summary>
    private const double NoOreRetrySeconds = 120;

    private const double ScoutArriveMeters = 4;

    /// <summary>A miner this near the next voxel of its ore digs on from where it stands.</summary>
    private const double NextDigMeters = 4;

    /// <summary>A ramp mouth not reached in this long (the walk can't get there) is given up.</summary>
    private const double DigReachSeconds = 90;

    private static readonly PropertyInfo WantsCrouchProperty = typeof(MyCharacter).GetProperty("WantsCrouch", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly MethodInfo PickupItemImplementation = typeof(MyInventory).GetMethod("PickupItem_Implementation", BindingFlags.Instance | BindingFlags.NonPublic);

    private Vector3D m_dig;
    private bool m_hasDig;
    private Vector3D m_rampStart;
    private bool m_onRamp;
    private double m_digBest;
    private double m_digBestAt;
    private double m_digSetAt;
    private readonly HashSet<Vector3I> m_badDigs = new();
    private bool m_prospecting;
    private Vector3D m_prospectPoint;
    private int m_prospectStep;
    private double m_noOreUntil;
    private MyShootActionEnum? m_drilling;

    /// <summary>The voxel being cut, kept until it is clear or out of the cut's reach.</summary>
    private Vector3D m_face;

    private bool m_hasFace;
    private double m_stepUntil;
    private bool m_walking;

    private MyFloatingObject m_loose;

    private MySlimBlock m_grind;
    private float m_grindIntegrity;
    private double m_grindProgressAt;
    private bool m_grinding;
    private readonly HashSet<MySlimBlock> m_badGrinds = new();
    private long m_salvagedReported;

    private int m_scoutStep;
    private Vector3D m_scoutPoint;
    private double m_nextOreScan;
    private double m_nextGridScan;
    private double m_nextThreatScan;

    private bool m_noCargo;

    /// <summary>The store the haul goes to, kept while it has room, and the ground spot to use it from (when it has one).</summary>
    private MyTerminalBlock m_haulStore;

    private Vector3D m_haulSpot;
    private bool m_hasHaulSpot;

    /// <summary>When each field-job trace was last logged (<see cref="Trace"/>).</summary>
    private readonly Dictionary<string, double> m_traced = new();

    /// <summary>The work near is done (the ore within reach dug out, the wreck gone) and it carries what it gathered:
    /// haul it now rather than at a full pack.</summary>
    private bool m_haulNow;

    private double m_nextDigScan;

    /// <summary>The ground goal <see cref="AwaitWalk"/> waits on, and since when.</summary>
    private Vector3I m_awaitedGoal;

    private double m_awaitSince;

    /// <summary>Logs why a field job is held up, at most every 15 s for each reason, for the server log.</summary>
    private void Trace(Assignment a, string key, string what)
    {
        if (m_traced.TryGetValue(key, out var at) && Now - at < 15)
            return;
        m_traced[key] = Now;
        Common.Logger.Info($"Crew {a.CrewId}: {what}");
    }

    /// <summary>What this bot does on its field order now, or None. A posted miner mines near its post on Duty.</summary>
    private static FieldJob FieldJobOf(Assignment a)
    {
        if (a == null)
            return FieldJob.None;
        if (a.InSquad)
            return FieldRules.Job(a.Role, a.Order);
        bool duty = string.IsNullOrEmpty(a.Activity) || a.Activity == Routine.Duty;
        return a.Role == CrewRole.Miner && !a.InGroup && duty ? FieldJob.PostedMine : FieldJob.None;
    }

    /// <summary>The middle of the work: the order's point (a squad), or the post (a posted miner).</summary>
    private static bool TryFieldCentre(Assignment a, out Vector3D centre)
    {
        centre = Vector3D.Zero;
        if (a.InSquad)
        {
            centre = HoldPoint(a);
            return true;
        }

        var post = CrewBlocks.Find(a, CrewBlockKind.Post);
        if (post == null)
            return false;
        centre = post.PositionComp.GetPosition();
        return true;
    }

    private static bool IsMining(FieldJob job) => job == FieldJob.Mine || job == FieldJob.PostedMine;

    private static bool Works(FieldJob job) => IsMining(job) || job == FieldJob.Salvage || job == FieldJob.Collect || job == FieldJob.Forage;

    /// <summary>Whether the bot's field job now is the named one ("Mine" also for a posted miner; "Any" for any), on a
    /// planet or moon.</summary>
    [MyBehaviorTreeAction("HH_IsFieldJob", ReturnsRunning = false)]
    protected MyBehaviorTreeState IsFieldJob([BTParam] string job)
    {
        var a = Assignment;
        var current = FieldJobOf(a);
        if (current == FieldJob.None || !TryFieldCentre(a, out var centre) || FieldVoxels.PlanetAt(centre) == null)
            return MyBehaviorTreeState.FAILURE;
        if (string.Equals(job, "Any", StringComparison.OrdinalIgnoreCase))
            return MyBehaviorTreeState.SUCCESS;
        if (!Enum.TryParse(job, true, out FieldJob wanted))
            return MyBehaviorTreeState.FAILURE;
        bool match = current == wanted || (wanted == FieldJob.Mine && current == FieldJob.PostedMine);
        return match ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>A squad member on a field order (Mine, Salvage, Explore) whatever its job: with nothing to do, it
    /// stays by the work.</summary>
    [MyBehaviorTreeAction("HH_OnFieldOrder", ReturnsRunning = false)]
    protected MyBehaviorTreeState OnFieldOrder()
    {
        var a = Assignment;
        return a != null && a.InSquad && FieldRules.IsField(a.Order) ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    // ---- Hauling ----

    /// <summary>A worker (or a farmer scouting) whose pack is 90% full, or who has nothing left to do and carries what it
    /// gathered.</summary>
    [MyBehaviorTreeAction("HH_HaulDue", ReturnsRunning = false)]
    protected MyBehaviorTreeState HaulDue()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var job = FieldJobOf(a);
        bool gathers = Works(job) || Forages(a, job, false); // a farmer scouting picks bushes on the way
        if (a == null || character == null || !gathers || m_noCargo)
            return MyBehaviorTreeState.FAILURE;
        return (PackFull(character) || m_haulNow) && Surplus().Count > 0 ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Aims the walk at the cargo that takes the haul (<see cref="HaulStore"/>); "no-cargo" once and the
    /// work stops when there is none.</summary>
    [MyBehaviorTreeAction("HH_TargetHaul", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetHaul()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null)
            return MyBehaviorTreeState.FAILURE;
        // The store picked last time while it still has room, so the walk doesn't switch between two as it goes.
        var store = m_haulStore != null && !m_haulStore.MarkedForClose && Takes(m_haulStore) ? m_haulStore : HaulStore(a, character);
        if (store != m_haulStore)
            m_hasHaulSpot = store != null && TryGroundSpot(store, character.PositionComp.GetPosition(), out m_haulSpot);
        m_haulStore = store;
        if (store == null)
        {
            m_noCargo = true;
            ReportOnce(a, FieldRules.NoCargoEvent, string.Empty);
            return MyBehaviorTreeState.FAILURE;
        }

        // On a planet it walks up to the vehicle from the ground, as a player does, rather than over its deck.
        if (m_hasHaulSpot)
        {
            var spot = m_haulSpot;
            Trace(a, "haul-ground", $"hauls to {store.DisplayNameText} from the ground, {Vector3D.Distance(character.PositionComp.GetPosition(), spot):0.0} m off");
            m_store = store;
            AstronautTargets.ClearBlockTargets(this);
            SetGridRelativeNavTarget(spot, null);
            RememberGroundGoal(spot);
            return MyBehaviorTreeState.SUCCESS;
        }

        Trace(a, "haul-deck", $"hauls to {store.DisplayNameText} over its grid's deck (out of reach from the ground: {StoreHeights(store.CubeGrid, a.IdentityId)})");
        return AimAtStore(store);
    }

    /// <summary>The nearest useful store a player could use from the ground (<see cref="TryGroundSpot"/>), else the
    /// nearest useful one (reached over the grid's deck), or null.</summary>
    private static MyTerminalBlock NearestReachable(IEnumerable<MyTerminalBlock> stores, Vector3D from, Func<MyTerminalBlock, bool> useful)
    {
        var useable = stores.Where(useful).OrderBy(b => Vector3D.DistanceSquared(b.PositionComp.GetPosition(), from)).ToList();
        return useable.FirstOrDefault(b => TryGroundSpot(b, from, out _)) ?? useable.FirstOrDefault();
    }

    /// <summary>For traces: each store's name and the height of its middle above the ground.</summary>
    private static string StoreHeights(MyCubeGrid grid, long identityId)
    {
        var planet = FieldVoxels.PlanetAt(grid.PositionComp.GetPosition());
        if (planet == null)
            return "not on a planet";
        return string.Join("; ", CrewInventory.Stores(grid, identityId).Select(b =>
        {
            var c = b.PositionComp.WorldAABB.Center;
            return $"{b.DisplayNameText} {Vector3D.Dot(c - planet.GetClosestSurfacePointGlobal(c), FieldVoxels.Up(c)):0.0} m up, {GroundReach(b)}";
        }));
    }

    /// <summary>For traces: how near a head on the ground beside the block gets to it, outside the grid's bounds.</summary>
    private static string GroundReach(MyTerminalBlock block)
    {
        var centre = block.PositionComp.WorldAABB.Center;
        var planet = FieldVoxels.PlanetAt(centre);
        var up = FieldVoxels.Up(centre);
        var east = Vector3D.CalculatePerpendicularVector(up);
        var north = Vector3D.Cross(up, east);
        var grids = MyCubeGridGroups.Static.Mechanical.GetGroupNodes(block.CubeGrid);
        double free = double.MaxValue, any = double.MaxValue;
        for (double r = 0.5; r <= 8; r += 0.5)
        {
            for (int i = 0; i < 24; i++)
            {
                double angle = i * Math.PI / 12;
                var feet = planet.GetClosestSurfacePointGlobal(centre + (((east * Math.Cos(angle)) + (north * Math.Sin(angle))) * r)) + (up * 0.3);
                double d = block.PositionComp.WorldAABB.Distance(feet + (up * 1.6));
                any = Math.Min(any, d);
                if (!grids.Any(g => Occupied(g, feet + (up * 0.3)) || Occupied(g, feet + (up * 0.9)) || Occupied(g, feet + (up * 1.7))))
                    free = Math.Min(free, d);
            }
        }

        return $"a head on the ground gets {free:0.0} m from it outside the vehicle, {any:0.0} m anywhere";
    }

    /// <summary>Whether the store has room for any of what the worker gathered.</summary>
    private bool Takes(MyTerminalBlock store)
    {
        var to = CrewInventory.InventoryOf(store);
        return Surplus().Any(kv => CrewInventory.Fits(to, kv.Key) > 0);
    }

    /// <summary>
    /// A place on a planet's ground beside <paramref name="block"/> to use it from: well within a player's reach of it from the head,
    /// clear of the blocks of its grid and subgrids (a rover's wheels) round the body, the nearest to
    /// <paramref name="from"/>. False off a planet or with none.
    /// </summary>
    private static bool TryGroundSpot(MyTerminalBlock block, Vector3D from, out Vector3D spot)
    {
        spot = Vector3D.Zero;
        var centre = block.PositionComp.WorldAABB.Center;
        var planet = FieldVoxels.PlanetAt(centre);
        if (planet == null)
            return false;
        var up = FieldVoxels.Up(centre);
        var east = Vector3D.CalculatePerpendicularVector(up);
        var north = Vector3D.Cross(up, east);
        var grids = MyCubeGridGroups.Static.Mechanical.GetGroupNodes(block.CubeGrid);
        double best = double.MaxValue;
        for (double r = 1.5; r <= CrewInventory.UseReach; r += 1)
        {
            for (int i = 0; i < 12; i++)
            {
                double angle = i * Math.PI / 6;
                var feet = planet.GetClosestSurfacePointGlobal(centre + (((east * Math.Cos(angle)) + (north * Math.Sin(angle))) * r)) + (up * 0.3);
                if (block.PositionComp.WorldAABB.Distance(feet + (up * 1.6)) > CrewInventory.UseReach - GroundSpotSlack || grids.Any(g => Occupied(g, feet + (up * 0.3)) || Occupied(g, feet + (up * 0.9)) || Occupied(g, feet + (up * 1.7))))
                    continue;
                double d = Vector3D.DistanceSquared(feet, from);
                if (d < best)
                {
                    best = d;
                    spot = feet;
                }
            }
        }

        return best < double.MaxValue;
    }

    /// <summary>A ground spot is within a player's reach of its block by this much to spare: the walk there arrives
    /// within 0.6 m (the haul's HH_GotoUntilArrival in CrewBranches.xml).</summary>
    private const double GroundSpotSlack = 0.7;

    /// <summary>Whether a block of the grid fills <paramref name="at"/> or lies within half a metre of it across (a
    /// body there would be in the block); the room under a rover's chassis is free.</summary>
    private static bool Occupied(MyCubeGrid grid, Vector3D at)
    {
        var up = FieldVoxels.Up(at);
        var east = Vector3D.CalculatePerpendicularVector(up);
        var north = Vector3D.Cross(up, east);
        foreach (var p in new[] { at, at + (east * 0.5), at - (east * 0.5), at + (north * 0.5), at - (north * 0.5) })
        {
            if (grid.GetCubeBlock(grid.WorldToGridInteger(p)) != null)
                return true;
        }

        return false;
    }

    /// <summary>Puts what it gathered (all but its kit) into the store in reach ("hauled").</summary>
    [MyBehaviorTreeAction("HH_Haul", ReturnsRunning = false)]
    protected MyBehaviorTreeState Haul()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || AtStore() != MyBehaviorTreeState.SUCCESS)
            return MyBehaviorTreeState.FAILURE;
        var to = CrewInventory.InventoryOf(m_store);
        var moved = new Dictionary<MyDefinitionId, int>();
        foreach (var kv in Surplus())
            moved[kv.Key] = CrewInventory.Move(character.GetInventory(), to, kv.Key, kv.Value);
        m_store = null;
        m_haulStore = null;
        if (moved.Values.Sum() == 0)
            return MyBehaviorTreeState.FAILURE;
        m_haulNow = false;
        ModLink.SendEvent(a.IdentityId, FieldRules.HauledEvent, CrewInventory.Describe(moved));
        return MyBehaviorTreeState.SUCCESS;
    }

    private static bool PackFull(MyCharacter character)
    {
        var inventory = character.GetInventory();
        if (inventory == null)
            return false;
        double volume = (double)inventory.CurrentVolume / Math.Max(1e-6, (double)inventory.MaxVolume);
        double mass = (double)inventory.CurrentMass / Math.Max(1e-6, (double)inventory.MaxMass);
        return FieldRules.HaulDue(volume, mass);
    }

    /// <summary>The leader's vehicle's (or a posted miner's grid's) nearest cargo with room, else the nearest faction
    /// cargo of any grid in the area; null with none.</summary>
    private MyTerminalBlock HaulStore(Assignment a, MyCharacter character)
    {
        var from = character.PositionComp.GetPosition();
        var surplus = Surplus();
        bool Useful(MyTerminalBlock b) => surplus.Any(kv => CrewInventory.Fits(CrewInventory.InventoryOf(b), kv.Key) > 0);
        if (MyEntities.GetEntityById(a.HaulGridId) is MyCubeGrid haul && !haul.MarkedForClose)
        {
            var store = NearestReachable(CrewInventory.Stores(haul, a.IdentityId), from, Useful);
            if (store != null)
                return store;
        }

        if (!TryFieldCentre(a, out var centre))
            return null;
        var sphere = new BoundingSphereD(centre, Math.Max(FieldRules.WorkMeters, a.WorkRadius) + 50);
        var seen = new HashSet<long>();
        MyTerminalBlock best = null;
        double bestDistance = double.MaxValue;
        foreach (var grid in MyEntities.GetTopMostEntitiesInSphere(ref sphere).OfType<MyCubeGrid>())
        {
            if (grid.MarkedForClose || grid.Physics == null || seen.Contains(grid.EntityId))
                continue;
            foreach (var node in MyCubeGridGroups.Static.Mechanical.GetGroupNodes(grid))
                seen.Add(node.EntityId); // Stores covers the whole group
            var store = NearestReachable(CrewInventory.Stores(grid, a.IdentityId), from, Useful);
            if (store == null)
                continue;
            double d = Vector3D.DistanceSquared(store.PositionComp.GetPosition(), from);
            if (d < bestDistance)
            {
                best = store;
                bestDistance = d;
            }
        }

        return best;
    }

    // ---- Loose items ----

    /// <summary>The nearest loose item a worker gathers (in the area; a miner or engineer only near itself, its own
    /// drops), unless its pack is full.</summary>
    [MyBehaviorTreeAction("HH_PickLoose", ReturnsRunning = false)]
    protected MyBehaviorTreeState PickLoose()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var job = FieldJobOf(a);
        if (a == null || character == null || !Works(job) || PackFull(character) || !TryFieldCentre(a, out var centre))
            return MyBehaviorTreeState.FAILURE;
        var at = character.PositionComp.GetPosition();
        double reach = job == FieldJob.Collect ? Math.Max(FieldRules.WorkMeters, a.WorkRadius) : 8;
        var sphere = new BoundingSphereD(job == FieldJob.Collect ? centre : at, reach);
        var inventory = character.GetInventory();
        m_loose = MyEntities.GetTopMostEntitiesInSphere(ref sphere).OfType<MyFloatingObject>()
            .Where(o => !o.MarkedForClose && o.Item.Content != null && inventory.ComputeAmountThatFits(o.Item.Content.GetObjectId()) > 0)
            .OrderBy(o => Vector3D.DistanceSquared(o.PositionComp.GetPosition(), at)).FirstOrDefault();
        return m_loose != null ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    [MyBehaviorTreeAction("HH_TargetLoose", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetLoose()
    {
        if (m_loose == null || m_loose.MarkedForClose)
            return MyBehaviorTreeState.FAILURE;
        AstronautTargets.ClearBlockTargets(this);
        SetGridRelativeNavTarget(m_loose.PositionComp.GetPosition(), null);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Picks up every loose item within a player's reach of the head; fails when there was none.</summary>
    [MyBehaviorTreeAction("HH_PickUp", ReturnsRunning = false)]
    protected MyBehaviorTreeState PickUp()
    {
        var character = Bot?.HumanoidEntity;
        return character != null && PickUpInReach(character) > 0 ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>What a player's use key does on each loose item in reach (MyFloatingObject → MyInventory.PickupItem);
    /// the server's half is called directly, as the bot is on the server.</summary>
    private static int PickUpInReach(MyCharacter character)
    {
        if (PickupItemImplementation == null)
            return 0;
        var head = character.GetHeadMatrix(true).Translation;
        var sphere = new BoundingSphereD(head, PickupReach + 1);
        var inventory = character.GetInventory();
        int picked = 0;
        foreach (var o in MyEntities.GetTopMostEntitiesInSphere(ref sphere).OfType<MyFloatingObject>().ToList())
        {
            if (o.MarkedForClose || o.PositionComp.WorldAABB.Distance(head) > PickupReach || o.Item.Content == null
                || inventory.ComputeAmountThatFits(o.Item.Content.GetObjectId()) <= 0)
                continue;
            PickupItemImplementation.Invoke(inventory, new object[] { o.EntityId, o.Item.Amount });
            picked++;
        }

        return picked;
    }

    // ---- Mining ----

    /// <summary>
    /// Keeps the miner's ore target: the nearest cell of its ore within 20 m and its area (for a squad's Mine without an
    /// ore, the rock at the aimed spot). With none near, it prospects the next point of a ring round the area, and after
    /// a whole ring without ore says "no-ore" and rests two minutes. Fails with a full pack and no cargo.
    /// </summary>
    [MyBehaviorTreeAction("HH_PickDig", ReturnsRunning = false)]
    protected MyBehaviorTreeState PickDig()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var job = FieldJobOf(a);
        if (a == null || character == null || !IsMining(job) || !TryFieldCentre(a, out var centre) || (PackFull(character) && m_noCargo) || Now < m_noOreUntil)
            return MyBehaviorTreeState.FAILURE;
        var planet = FieldVoxels.PlanetAt(centre);
        if (planet == null)
            return MyBehaviorTreeState.FAILURE;
        double area = Math.Max(FieldRules.WorkMeters, a.WorkRadius);
        bool aimed = job == FieldJob.Mine && string.IsNullOrEmpty(a.Ore);
        if (m_hasDig && FieldVoxels.RockAt(planet, m_dig) is string left && (aimed || FieldVoxels.Wanted(left, a.Ore)))
            return MyBehaviorTreeState.SUCCESS;

        m_hasDig = false;
        if (Now < m_nextDigScan)
            return m_prospecting ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE; // looks again every 2 s
        m_nextDigScan = Now + 2;
        var from = character.PositionComp.GetPosition();
        bool InArea(Vector3D p) => Vector3D.Distance(p, centre) <= area && !m_badDigs.Contains(Vector3I.Round(p));
        if (aimed)
        {
            // Mine where the leader aimed: the rock nearest the point, whatever it is, within a few metres.
            Vector3D best = Vector3D.Zero;
            double bestDistance = double.MaxValue;
            FieldVoxels.Scan(planet, centre, 4, 0, (p, ore) =>
            {
                double d = Vector3D.DistanceSquared(p, centre);
                if (d < bestDistance && InArea(p))
                {
                    bestDistance = d;
                    best = p;
                }

                return true;
            });
            if (bestDistance < double.MaxValue)
                SetDig(planet, best, from);
            else if (Surplus().Count > 0)
                m_haulNow = true; // the spot is dug out
            return m_hasDig ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
        }

        if (FieldVoxels.TryFindOre(planet, from, FieldRules.DetectMeters, a.Ore, InArea, out var found, out _))
        {
            m_prospecting = false;
            SetDig(planet, found, from);
            return MyBehaviorTreeState.SUCCESS;
        }

        // Nothing more within reach: take what it dug to the cargo before looking further.
        if (!m_prospecting && Surplus().Count > 0)
        {
            m_haulNow = true;
            return MyBehaviorTreeState.FAILURE;
        }

        // Prospect from the middle outward: rings 15 m out and every 30 m after, to the edge of the area, scanning as it goes.
        if (!ProspectPoint(planet, centre, area, m_prospectStep, out var point))
        {
            m_prospecting = false;
            m_prospectStep = 0;
            m_noOreUntil = Now + NoOreRetrySeconds;
            ReportOnce(a, FieldRules.NoOreEvent, string.IsNullOrEmpty(a.Ore) ? "ore" : a.Ore.ToLowerInvariant());
            return MyBehaviorTreeState.FAILURE;
        }

        m_prospecting = true;
        m_prospectPoint = point;
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Prospect point <paramref name="step"/>: the points of rings 15 m out and every
    /// <see cref="FieldRules.ScoutStepMeters"/> after, to the edge of the area (with the ore detector's 20 m the first
    /// ring covers the middle, which on a vehicle base lies under the vehicle); false past the last.</summary>
    private static bool ProspectPoint(MyPlanet planet, Vector3D centre, double area, int step, out Vector3D point)
    {
        point = Vector3D.Zero;
        int left = step;
        for (double r = FieldRules.ScoutStepMeters / 2; r <= area + 0.1; r += FieldRules.ScoutStepMeters)
        {
            int points = FieldRules.RingPoints(r);
            if (left < points)
            {
                point = OnSurface(planet, centre, FieldRules.RingAngle(0, 1, left, points), r);
                return true;
            }

            left -= points;
        }

        return false;
    }

    /// <summary>Aims the walk at the ramp's mouth (or the prospect point); none while the miner is on its ramp.</summary>
    [MyBehaviorTreeAction("HH_TargetDig", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetDig()
    {
        var character = Bot?.HumanoidEntity;
        if (character == null || (!m_hasDig && !m_prospecting))
            return MyBehaviorTreeState.FAILURE;
        var goal = m_prospecting ? m_prospectPoint : m_rampStart;
        AstronautTargets.ClearBlockTargets(this);
        SetGridRelativeNavTarget(goal, null);
        RememberGroundGoal(goal);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>On its ramp (within 1.5 m of the line from its mouth to the ore, and after that anywhere no further from
    /// the ore than the mouth is), or at the prospect point (which counts it walked).</summary>
    [MyBehaviorTreeAction("HH_AtDig", ReturnsRunning = false)]
    protected MyBehaviorTreeState AtDig()
    {
        var character = Bot?.HumanoidEntity;
        if (character == null)
            return MyBehaviorTreeState.FAILURE;
        var feet = character.PositionComp.GetPosition();
        if (m_prospecting)
        {
            if (Vector3D.Distance(feet, m_prospectPoint) > ScoutArriveMeters)
                return MyBehaviorTreeState.FAILURE;
            m_prospectStep++;
            ArrivedAtGoal();
            return MyBehaviorTreeState.SUCCESS;
        }

        if (m_hasDig && (DistanceToSegment(feet, m_rampStart, m_dig) <= 1.5 || (m_onRamp && Vector3D.Distance(feet, m_dig) <= Vector3D.Distance(m_rampStart, m_dig) + 2)))
        {
            m_onRamp = true; // digging steers straight at the ore, so once on the ramp it stays at its dig near the ore
            m_digSetAt = Now;
            ArrivedAtGoal(); // on its ramp: digging away from the mouth isn't being stuck on the walk
            return MyBehaviorTreeState.SUCCESS;
        }

        if (m_hasDig)
            Trace(Assignment ?? new Assignment(), "dig-walk", $"walks to its ramp: {DistanceToSegment(feet, m_rampStart, m_dig):0.0} m off it, its mouth {Vector3D.Distance(feet, m_rampStart):0.0} m away and {Vector3D.Dot(m_rampStart - feet, FieldVoxels.Up(feet)):0.0} m up, the ore {Vector3D.Distance(feet, m_dig):0.0} m away{(m_onRamp ? " (was on it)" : string.Empty)}");
        if (m_hasDig && Now - m_digSetAt > DigReachSeconds)
        {
            m_badDigs.Add(Vector3I.Round(m_dig));
            m_hasDig = false;
        }

        return MyBehaviorTreeState.FAILURE;
    }

    /// <summary>
    /// The walk to a field job's place on the ground failed (no path down from a vehicle's deck, say): wait for the
    /// stuck rule to move the bot there (<see cref="WatchMovement"/>), rather than let the tree fall through to the post.
    /// Gives up after a minute on the same goal.
    /// </summary>
    [MyBehaviorTreeAction("HH_AwaitWalk", ReturnsRunning = false)]
    protected MyBehaviorTreeState AwaitWalk()
    {
        if (!m_groundGoal || Now - m_goalSetAt > 1)
            return MyBehaviorTreeState.FAILURE;
        var key = Vector3I.Round(m_goalWorld);
        if (key != m_awaitedGoal)
        {
            m_awaitedGoal = key;
            m_awaitSince = Now;
        }

        return Now - m_awaitSince < 60 ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>A walk to a prospect point that fails counts it walked, so an unreachable point doesn't hold the ring up.</summary>
    [MyBehaviorTreeAction("HH_SkipProspect", ReturnsRunning = false)]
    protected MyBehaviorTreeState SkipProspect()
    {
        if (!m_prospecting)
            return MyBehaviorTreeState.FAILURE;
        m_prospectStep++;
        return MyBehaviorTreeState.SUCCESS;
    }

    [MyBehaviorTreeAction("HH_Dig", MyBehaviorTreeActionType.INIT)]
    protected void Init_Dig()
    {
        m_digBest = double.MaxValue;
        m_digBestAt = Now;
        m_hasFace = false;
        m_walking = true; // the walk to the ramp may still be under way
    }

    /// <summary>
    /// Digs down a ramp to the ore with the hand drill, crouched as a player digging down: each shot clears the voxels
    /// round a point 1 m along the aim (<see cref="DrillCutOffset"/>), so it aims at one voxel at a time. The ore once
    /// that reaches it (primary action: it falls as pieces), else the rock in the way (secondary: no yield; the layer
    /// under its feet too while above a 35° line to the ore), stepping on as the way clears and never walking while it
    /// drills. SUCCESS when the ore voxel is dug out; FAILURE without a drill ("no-drill") or with no progress for 45 s
    /// (the voxel is skipped).
    /// </summary>
    [MyBehaviorTreeAction("HH_Dig")]
    protected MyBehaviorTreeState Dig()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_prospecting)
            return EndDig(m_prospecting ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE);
        var planet = FieldVoxels.PlanetAt(m_dig);
        if (!m_hasDig || planet == null || FieldVoxels.RockAt(planet, m_dig) == null)
        {
            m_hasDig = false;
            return EndDig(MyBehaviorTreeState.SUCCESS);
        }

        if (!HoldTool(a, character, DrillId(a), "no-drill"))
        {
            // The switch takes a moment; without a drill at all the dig fails.
            return character.GetInventory().ContainItems(1, DrillId(a)) ? MyBehaviorTreeState.RUNNING : EndDig(MyBehaviorTreeState.FAILURE);
        }

        var feet = character.PositionComp.GetPosition();
        double distance = Vector3D.Distance(feet, m_dig);
        if (distance < m_digBest - DigProgressMeters)
        {
            m_digBest = distance;
            m_digBestAt = Now;
        }
        else if (Now - m_digBestAt > DigStuckSeconds)
        {
            m_badDigs.Add(Vector3I.Round(m_dig));
            m_hasDig = false;
            return EndDig(MyBehaviorTreeState.FAILURE);
        }

        // Crouched, as a player digs down: the drill's origin drops to 1.1 m, so its cut reaches the ground at its feet.
        Crouch(character, true);
        var origin = character.WeaponPosition.LogicalPositionWorld;
        const double cut = DrillCutSlack;
        IgnoreHolder(character);
        // A step under way finishes before it looks again; drilling and walking at once would restart the drill's heat-up
        // every time the target changed, and it would never cut.
        if (Now < m_stepUntil)
            return MyBehaviorTreeState.RUNNING;
        if (Math.Abs(Vector3D.Distance(origin, m_dig) - DrillCutOffset) <= cut)
        {
            StandStill();
            Trace(a, "dig-ore", $"drills the {FieldVoxels.RockAt(planet, m_dig)} {Vector3D.Distance(origin, m_dig):0.0} m from the drill; drill {DrillStatus(character, MyShootActionEnum.PrimaryAction, m_dig)}");
            Drill(character, m_dig, MyShootActionEnum.PrimaryAction);
            return MyBehaviorTreeState.RUNNING;
        }

        // The rock in the way toward the ore, to above its head. Higher above the ore than a 35° ramp is at this distance,
        // that is the layer under its feet as well as ahead, so it sinks a voxel at a time as a player digging down does;
        // otherwise a tunnel ahead from knee height. So it digs a ramp it can walk back up with its haul. Only voxels the
        // cut can reach from here count; the one nearest the cut's own distance goes first.
        if (m_hasFace && FieldVoxels.RockAt(planet, m_face) is string still && Math.Abs(Vector3D.Distance(origin, m_face) - DrillCutOffset) <= cut)
        {
            Drill(character, m_face, FieldVoxels.Wanted(still, a.Ore) || (string.IsNullOrEmpty(a.Ore) && FieldJobOf(a) == FieldJob.Mine) ? MyShootActionEnum.PrimaryAction : MyShootActionEnum.SecondaryAction);
            return MyBehaviorTreeState.RUNNING;
        }

        m_hasFace = false;
        var up = FieldVoxels.Up(feet);
        var flat = Vector3D.Reject(m_dig - feet, up);
        flat = flat.LengthSquared() > 0.09 ? Vector3D.Normalize(flat) : RampDirection(up);
        double above = Vector3D.Dot(feet - m_dig, up);
        double run = Vector3D.Reject(m_dig - feet, up).Length();
        bool sink = above > 0.4 && above > run * Math.Tan(MathHelper.ToRadians(FieldRules.RampDegrees));
        double floor = sink ? -0.9 : 0.4;
        double behind = sink ? -0.3 : 0.1;
        double wide = sink ? 0.8 : 0.6;
        bool wantAny = string.IsNullOrEmpty(a.Ore) && FieldJobOf(a) == FieldJob.Mine;
        var face = Vector3D.Zero;
        string faceRock = null;
        double bestFit = double.MaxValue;
        bool blocked = false;
        FieldVoxels.Scan(planet, origin, DrillCutOffset + cut + 0.1, 0, (p, ore) =>
        {
            var rel = p - feet;
            double ahead = Vector3D.Dot(rel, flat);
            double h = Vector3D.Dot(rel, up);
            double side = Vector3D.Reject(Vector3D.Reject(rel, up), flat).Length();
            if (ahead < behind || ahead > 1.5 || side > wide || h < floor || h > 1.6)
                return true;
            blocked = true;
            double fit = Math.Abs(Vector3D.Distance(origin, p) - DrillCutOffset);
            if (fit <= cut && fit < bestFit)
            {
                bestFit = fit;
                face = p;
                faceRock = ore ?? "Stone";
            }

            return true;
        });
        if (faceRock != null)
        {
            bool ore = FieldVoxels.Wanted(faceRock, a.Ore) || wantAny;
            StandStill();
            m_face = face;
            m_hasFace = true;
            Trace(a, "dig-ramp", $"digs its way: {faceRock} at {Vector3D.Dot(face - feet, up):0.0} m up, {distance:0.0} m from the ore ({above:0.0} m above it); drill {DrillStatus(character, MyShootActionEnum.SecondaryAction)}");
            Drill(character, face, ore ? MyShootActionEnum.PrimaryAction : MyShootActionEnum.SecondaryAction);
            return MyBehaviorTreeState.RUNNING;
        }

        // Nothing it can cut from here: step on toward the ore (into the hole it dug, or up to rock beyond its reach).
        Trace(a, "dig-step", $"steps on toward the ore, {distance:0.0} m off, {above:0.0} m above it{(blocked ? "; rock ahead out of reach" : string.Empty)}; {(character.IsCrouching ? "crouching" : WantsCrouch(character) ? "about to crouch" : "standing")}, drill at {Vector3D.Dot(origin - feet, up):0.0} m");
        StopDrilling(MyBehaviorTreeState.RUNNING);
        m_walking = true;
        m_stepUntil = Now + 1;
        Bot.Navigation.GotoNoPath(feet + (flat * 0.6), 0.2f, null);
        return MyBehaviorTreeState.RUNNING;
    }

    /// <summary>Ends the last step's walk, once, so the digger stands while it drills.</summary>
    private void StandStill()
    {
        if (!m_walking)
            return;
        m_walking = false;
        Bot.Navigation.StopImmediate(true);
    }

    [MyBehaviorTreeAction("HH_Dig", MyBehaviorTreeActionType.POST)]
    protected void Post_Dig()
    {
        EndDig(MyBehaviorTreeState.SUCCESS);
    }

    /// <summary>The ore to dig and its ramp: from the ground above the ore, back toward the miner as far as a 35°
    /// slope needs.</summary>
    private void SetDig(MyPlanet planet, Vector3D target, Vector3D from)
    {
        m_dig = target;
        m_hasDig = true;
        m_onRamp = false;
        m_digBest = double.MaxValue;
        m_digBestAt = Now;
        m_digSetAt = Now;
        var up = FieldVoxels.Up(target);
        var surface = planet.GetClosestSurfacePointGlobal(target);
        double depth = Math.Max(0, Vector3D.Dot(surface - target, up));
        var back = Vector3D.Reject(from - target, up);
        back = back.LengthSquared() > 0.01 ? Vector3D.Normalize(back) : Vector3D.CalculatePerpendicularVector(up);
        double run = depth / Math.Tan(MathHelper.ToRadians(FieldRules.RampDegrees));
        m_rampStart = planet.GetClosestSurfacePointGlobal(target + (back * Math.Max(1.5, run))) + (up * 0.2);
        if (Vector3D.Distance(from, target) <= NextDigMeters)
        {
            // The next voxel of the vein it stands at: dig on from here (the planet's surface point would be the
            // ground it has dug away).
            m_rampStart = from;
            m_onRamp = true;
        }
    }

    /// <summary>Down the ramp toward the ore: its line from the mouth, no steeper than 35°.</summary>
    private Vector3D RampDirection(Vector3D up)
    {
        var line = m_dig - m_rampStart;
        var flat = Vector3D.Reject(line, up);
        if (flat.LengthSquared() < 0.01)
            flat = Vector3D.CalculatePerpendicularVector(up);
        flat = Vector3D.Normalize(flat);
        double drop = Math.Max(0, -Vector3D.Dot(line, up));
        double slope = Math.Min(Math.Tan(MathHelper.ToRadians(FieldRules.RampDegrees)), drop / Math.Max(0.1, Vector3D.Reject(line, up).Length()));
        return Vector3D.Normalize(flat - (up * slope));
    }

    /// <summary>Why the drill in hand won't drill now (the game's own CanShoot: cooldown, power, a safe zone), or "OK".</summary>
    private static string DrillStatus(MyCharacter character, MyShootActionEnum action, Vector3D? target = null)
    {
        if (character.CurrentWeapon is not Sandbox.Game.Weapons.MyHandDrill drill)
            return "no drill in hand";
        string cut = string.Empty;
        if (target.HasValue)
        {
            var centre = character.WeaponPosition.LogicalPositionWorld + ((Vector3D)character.ShootDirection * DrillCutOffset);
            cut = $", content {FieldVoxels.ContentAt(FieldVoxels.PlanetAt(target.Value), target.Value)}, cut centre {Vector3D.Distance(centre, target.Value):0.00} m off it, shooting {character.IsShooting(action)}";
        }

        drill.CanShoot(action, character.EntityId, out var status);
        var up = FieldVoxels.Up(character.PositionComp.GetPosition());
        var forward = (Vector3D)character.WeaponPosition.LogicalOrientationWorld;
        double pitch = MathHelper.ToDegrees(Math.Asin(MathHelper.Clamp(Vector3D.Dot(forward, up), -1, 1)));
        return status + ", suit energy " + (character.SuitEnergyLevel * 100).ToString("0") + "%, pointing " + pitch.ToString("0") + " deg up from "
            + Vector3D.Dot(character.WeaponPosition.LogicalPositionWorld - character.PositionComp.GetPosition(), up).ToString("0.0") + " m" + cut;
    }

    private void Drill(MyCharacter character, Vector3D at, MyShootActionEnum action)
    {
        Bot.Navigation.AimAt(null, at);
        PointDrill(character, at);
        if (m_drilling != action || !character.IsShooting(action))
        {
            if (m_drilling.HasValue && m_drilling != action)
                character.EndShootSync(m_drilling.Value);
            character.BeginShoot(action);
            m_drilling = action;
        }
    }

    /// <summary>
    /// A drill cuts along its model's forward (MyHandDrill.DirectionToTarget feeds the character's ShootDirection, and
    /// that places the drill's sensor). Only the graphical weapon pass moves the model, after the head's pitch, and a
    /// dedicated server skips it (MyCharacterWeaponPositionComponent.Update), so there the drill keeps the matrix it was
    /// equipped with. On a dedicated server the model is put where the bot aims, from the weapon's logical position, as a
    /// client's pass would put it.
    /// </summary>
    private static void PointDrill(MyCharacter character, Vector3D at)
    {
        if (!Sandbox.Engine.Platform.Game.IsDedicated || character.CurrentWeapon is not Sandbox.Game.Weapons.MyHandDrill drill || character.WeaponPosition == null)
            return;
        var from = character.WeaponPosition.LogicalPositionWorld;
        var forward = at - from;
        if (forward.LengthSquared() < 0.01)
            return;
        forward.Normalize();
        var up = Vector3D.Reject(character.WorldMatrix.Up, forward);
        if (up.LengthSquared() < 0.0001)
            up = Vector3D.CalculatePerpendicularVector(forward);
        drill.WorldMatrix = MatrixD.CreateWorld(from, forward, Vector3D.Normalize(up));
    }

    /// <summary>Stops drilling and stands up from the dig.</summary>
    private MyBehaviorTreeState EndDig(MyBehaviorTreeState result)
    {
        var character = Bot?.HumanoidEntity;
        if (character != null)
            Crouch(character, false);
        return StopDrilling(result);
    }

    /// <summary>Crouches or stands as a player's crouch key does. MyCharacter.Crouch toggles the wish, and the movement
    /// state follows it a frame or more later, so the wish is read (and the toggle sent) rather than the state. A fall
    /// clears the wish and restores it on landing.</summary>
    private static void Crouch(MyCharacter character, bool crouched)
    {
        if (WantsCrouch(character) != crouched)
            character.Crouch();
    }

    private static bool WantsCrouch(MyCharacter character)
    {
        return WantsCrouchProperty?.GetValue(character) is bool wants ? wants : character.IsCrouching;
    }

    private MyBehaviorTreeState StopDrilling(MyBehaviorTreeState result)
    {
        var character = Bot?.HumanoidEntity;
        if (m_drilling.HasValue && character != null)
        {
            character.EndShootSync(m_drilling.Value);
            Bot.Navigation.StopAiming();
        }

        m_drilling = null;
        return result;
    }

    private static double DistanceToSegment(Vector3D p, Vector3D a, Vector3D b)
    {
        var ab = b - a;
        double t = ab.LengthSquared() < 1e-6 ? 0 : MathHelper.Clamp(Vector3D.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
        return Vector3D.Distance(p, a + (ab * t));
    }

    /// <summary>A point of a ring round <paramref name="centre"/>, on the ground.</summary>
    private static Vector3D OnSurface(MyPlanet planet, Vector3D centre, double angle, double radius)
    {
        var up = FieldVoxels.Up(centre);
        var east = Vector3D.CalculatePerpendicularVector(up);
        var north = Vector3D.Cross(up, east);
        var flat = centre + (((east * Math.Cos(angle)) + (north * Math.Sin(angle))) * radius);
        return planet.GetClosestSurfacePointGlobal(flat) + (up * 0.3);
    }

    /// <summary>The tier's hand drill: the assignment's Tool (Settings.xml).</summary>
    private static MyDefinitionId DrillId(Assignment a)
    {
        return new MyDefinitionId(typeof(MyObjectBuilder_PhysicalGunObject), string.IsNullOrEmpty(a.Tool) ? "HandDrillItem" : a.Tool);
    }

    /// <summary>Holds <paramref name="tool"/> from its own inventory: true once in hand; reports <paramref name="missing"/>
    /// once when it has none.</summary>
    private bool HoldTool(Assignment a, MyCharacter character, MyDefinitionId tool, string missing)
    {
        var hand = MyDefinitionManager.Static.TryGetHandItemForPhysicalItem(tool)?.Id;
        if (character.CurrentWeapon != null && character.CurrentWeapon.DefinitionId == hand)
            return true;
        if (!character.GetInventory().ContainItems(1, tool))
        {
            ReportOnce(a, missing, tool.SubtypeName);
            return false;
        }

        Trace(a, "tool", $"takes out its {tool.SubtypeName} (hand item {hand?.SubtypeName ?? "none"}), holding {character.CurrentWeapon?.DefinitionId.SubtypeName ?? "nothing"}");
        character.SwitchToWeapon(tool);
        return false;
    }

    // ---- Salvage ----

    /// <summary>
    /// The next block of the ordered wreck: the nearest to the bot no other engineer holds. Only an unowned grid or one
    /// of a faction at war with the leader's (checked again here: relations change). "salvaged" once it is gone.
    /// </summary>
    [MyBehaviorTreeAction("HH_PickGrind", ReturnsRunning = false)]
    protected MyBehaviorTreeState PickGrind()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || FieldJobOf(a) != FieldJob.Salvage || (PackFull(character) && m_noCargo))
            return MyBehaviorTreeState.FAILURE;
        var grid = MyEntities.GetEntityById(a.TargetEntityId) as MyCubeGrid;
        if (grid == null || grid.MarkedForClose || grid.BlocksCount == 0)
        {
            if (m_salvagedReported != a.TargetEntityId && a.TargetEntityId != 0)
            {
                m_salvagedReported = a.TargetEntityId;
                ModLink.SendEvent(a.IdentityId, FieldRules.SalvagedEvent, grid?.DisplayName ?? "the wreck");
            }

            DropGrind(a.IdentityId);
            return MyBehaviorTreeState.FAILURE;
        }

        if (!MaySalvage(a, grid))
        {
            DropGrind(a.IdentityId);
            return MyBehaviorTreeState.FAILURE;
        }

        double now = Now;
        if (m_grind != null && !m_grind.IsDestroyed && m_grind.CubeGrid == grid && Reservations.TryReserve(a.IdentityId, KeyOf(m_grind), now))
            return MyBehaviorTreeState.SUCCESS;
        DropGrind(a.IdentityId);
        var from = character.PositionComp.GetPosition();
        foreach (var block in grid.GetBlocks().OrderBy(b => Vector3D.DistanceSquared(b.WorldAABB.Center, from)))
        {
            if (m_badGrinds.Contains(block) || Reservations.IsHeldByOther(a.IdentityId, KeyOf(block), now) || !Reservations.TryReserve(a.IdentityId, KeyOf(block), now))
                continue;
            m_grind = block;
            m_grindIntegrity = block.Integrity;
            m_grindProgressAt = now;
            return MyBehaviorTreeState.SUCCESS;
        }

        return MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Aims the walk at a floor spot within the grinder's reach of the picked block.</summary>
    [MyBehaviorTreeAction("HH_TargetGrindSpot", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetGrindSpot()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var block = m_grind;
        if (a == null || character == null || block == null || AstronautTargets.Problem != null)
            return MyBehaviorTreeState.FAILURE;
        var grid = block.CubeGrid;
        var goal = StandSpot.TryFindWorkSpot(grid, block.Min, block.Max, block.Orientation.Up, character.PositionComp.GetPosition(), GrindReach(a) - ReachMargin, out var spot, OthersNear(block, character))
            ? AstronautTargets.Reachable(this, grid, spot, 0.5f)
            : AstronautTargets.Reachable(this, grid, block.WorldAABB.Center, GrindReach(a));
        AstronautTargets.ClearBlockTargets(this);
        SetGridRelativeNavTarget(goal, grid);
        RememberGoal(grid, block.Min, block.Max, block.Orientation.Up, goal);
        return MyBehaviorTreeState.SUCCESS;
    }

    [MyBehaviorTreeAction("HH_InGrindReach", ReturnsRunning = false)]
    protected MyBehaviorTreeState InGrindReach()
    {
        var a = Assignment;
        if (a == null || m_grind == null)
            return MyBehaviorTreeState.FAILURE;
        if (!InReach(m_grind, GrindReach(a)))
        {
            var head = Bot.HumanoidEntity.GetHeadMatrix(true).Translation;
            Trace(a, "grind-reach", $"not in grinder reach of {m_grind.BlockDefinition.Id.SubtypeName}: {m_grind.WorldAABB.Distance(head):0.0} m from the head, reach {GrindReach(a):0.0} m");
            return MyBehaviorTreeState.FAILURE;
        }

        ArrivedAtGoal();
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>
    /// Grinds the block with the tier's grinder until it is gone (SUCCESS); its parts go into the bot's inventory, as
    /// a player's. FAILURE without a grinder ("no-grinder"), out of reach, or when the block hasn't lost integrity in
    /// 5 s (a safe zone, an immune grid: the block is skipped).
    /// </summary>
    [MyBehaviorTreeAction("HH_Grind")]
    protected MyBehaviorTreeState Grind()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var block = m_grind;
        if (a == null || character == null || block == null)
            return StopGrinding(MyBehaviorTreeState.FAILURE);
        if (block.IsDestroyed || block.CubeGrid.MarkedForClose || block.CubeGrid.GetCubeBlock(block.Position) != block)
        {
            DropGrind(a.IdentityId);
            return StopGrinding(MyBehaviorTreeState.SUCCESS);
        }

        // Unlike a welder's, a grinder's ray doesn't burn its holder: it may cut the block it stands on, as a player does.
        if (!InReach(block, GrindReach(a)))
            return StopGrinding(MyBehaviorTreeState.FAILURE);
        ArrivedAtGoal();
        if (!HoldTool(a, character, GrinderId(a), "no-grinder"))
            return character.GetInventory().ContainItems(1, GrinderId(a)) ? MyBehaviorTreeState.RUNNING : StopGrinding(MyBehaviorTreeState.FAILURE);

        Bot.Navigation.AimAt(null, AimPoint(block, character.GetHeadMatrix(true).Translation));
        character.AimedGrid = block.CubeGrid.EntityId;
        character.AimedBlock = block.Position;
        IgnoreHolder(character);
        if (!m_grinding || !character.IsShooting(MyShootActionEnum.PrimaryAction))
        {
            character.BeginShoot(MyShootActionEnum.PrimaryAction);
            m_grinding = true;
        }

        if (block.Integrity < m_grindIntegrity - 0.01f)
        {
            m_grindIntegrity = block.Integrity;
            m_grindProgressAt = Now;
        }
        else if (Now - m_grindProgressAt > NoProgressSeconds + 2)
        {
            m_badGrinds.Add(block);
            DropGrind(a.IdentityId);
            return StopGrinding(MyBehaviorTreeState.FAILURE);
        }

        return MyBehaviorTreeState.RUNNING;
    }

    [MyBehaviorTreeAction("HH_Grind", MyBehaviorTreeActionType.POST)]
    protected void Post_Grind()
    {
        StopGrinding(MyBehaviorTreeState.SUCCESS);
    }

    private MyBehaviorTreeState StopGrinding(MyBehaviorTreeState result)
    {
        var character = Bot?.HumanoidEntity;
        if (m_grinding && character != null)
        {
            character.EndShootSync();
            Bot.Navigation.StopAiming();
        }

        m_grinding = false;
        return result;
    }

    private void DropGrind(long owner)
    {
        if (m_grind != null)
            Reservations.Release(owner, KeyOf(m_grind));
        m_grind = null;
    }

    /// <summary>Unowned, or owned by a faction (or a player without one) the leader's faction is at war with.</summary>
    private static bool MaySalvage(Assignment a, MyCubeGrid grid)
    {
        long owner = grid.BigOwners.Count > 0 ? grid.BigOwners[0] : 0;
        if (owner == 0)
            return true;
        var factions = MySession.Static.Factions;
        var mine = factions.GetPlayerFaction(a.LeaderIdentityId);
        var theirs = factions.GetPlayerFaction(owner);
        if (mine == null || theirs == mine)
            return false;
        return theirs == null || factions.GetRelationBetweenFactions(mine.FactionId, theirs.FactionId).Item1 == MyRelationsBetweenFactions.Enemies;
    }

    /// <summary>The tier's grinder: the assignment's FieldTool (Settings.xml).</summary>
    private static MyDefinitionId GrinderId(Assignment a)
    {
        return new MyDefinitionId(typeof(MyObjectBuilder_PhysicalGunObject), string.IsNullOrEmpty(a.FieldTool) ? "AngleGrinderItem" : a.FieldTool);
    }

    private static float GrindReach(Assignment a)
    {
        var hand = MyDefinitionManager.Static.TryGetHandItemForPhysicalItem(GrinderId(a)) as MyEngineerToolBaseDefinition;
        return BaseWeldReach * (hand?.DistanceMultiplier ?? 1f);
    }

    // ---- Scouting ----

    /// <summary>Aims the walk at this scout's next point on its ring round the order's point (scouts start spread
    /// round it and walk it the same way).</summary>
    [MyBehaviorTreeAction("HH_TargetScout", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetScout()
    {
        var a = Assignment;
        if (a == null || FieldJobOf(a) != FieldJob.Scout || !TryFieldCentre(a, out var centre) || FieldVoxels.PlanetAt(centre) is not MyPlanet planet)
            return MyBehaviorTreeState.FAILURE;
        var scouts = CrewRegistry.All.Where(m => m.LeaderIdentityId == a.LeaderIdentityId && FieldJobOf(m) == FieldJob.Scout).Select(m => m.IdentityId).OrderBy(id => id).ToList();
        int place = Math.Max(0, scouts.IndexOf(a.IdentityId));
        double radius = Math.Max(10, a.WorkRadius);
        int points = FieldRules.RingPoints(radius);
        m_scoutPoint = OnSurface(planet, centre, FieldRules.RingAngle(place, Math.Max(1, scouts.Count), m_scoutStep % points, points), radius);
        AstronautTargets.ClearBlockTargets(this);
        SetGridRelativeNavTarget(m_scoutPoint, null);
        RememberGroundGoal(m_scoutPoint);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>At the scout point: on to the next one.</summary>
    [MyBehaviorTreeAction("HH_AtScoutPoint", ReturnsRunning = false)]
    protected MyBehaviorTreeState AtScoutPoint()
    {
        var character = Bot?.HumanoidEntity;
        if (character == null || Vector3D.Distance(character.PositionComp.GetPosition(), m_scoutPoint) > ScoutArriveMeters)
            return MyBehaviorTreeState.FAILURE;
        m_scoutStep++;
        ArrivedAtGoal();
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>A point the walk can't reach is skipped.</summary>
    [MyBehaviorTreeAction("HH_NextScoutPoint", ReturnsRunning = false)]
    protected MyBehaviorTreeState NextScoutPoint()
    {
        m_scoutStep++;
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>
    /// Called by <see cref="CrewWatch"/>: a worker picks up loose items within reach; a scout (or a pilot driving the
    /// scouting ring) looks round, as its role leans (<see cref="FieldRules.Focus"/>): ore within 20 m, unowned or
    /// hostile grids in sight, enemies in sight. Each find is reported once ("scout-ore", "scout-wreck", "scout-threat").
    /// </summary>
    internal void WatchField(double now)
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || character.IsDead || character.MarkedForClose)
            return;
        var job = FieldJobOf(a);
        if (job == FieldJob.None)
        {
            m_noCargo = false;
            m_noOreUntil = 0;
            m_badDigs.Clear();
            m_badGrinds.Clear();
            return;
        }

        if (Works(job) && character.Parent == null)
            PickUpInReach(character);
        if (job != FieldJob.Scout)
            return;

        var at = character.PositionComp.GetPosition();
        var planet = FieldVoxels.PlanetAt(at);
        if (planet == null)
            return;
        var focus = FieldRules.Focus(a.Role);
        if (now >= m_nextOreScan)
        {
            m_nextOreScan = now + (focus == ScoutFocus.Ore ? 2 : 6);
            foreach (var kv in FieldVoxels.OresNear(planet, at, FieldRules.DetectMeters, 0))
            {
                if (CrewRegistry.MarkReported(a.IdentityId, "ore:" + FieldRules.MarkerKey(0, kv.Key, kv.Value.X, kv.Value.Y, kv.Value.Z)))
                    ModLink.SendEvent(a.IdentityId, FieldRules.ScoutOreEvent, FieldRules.Report(kv.Key, kv.Value.X, kv.Value.Y, kv.Value.Z));
            }
        }

        var eyes = character.GetHeadMatrix(true).Translation;
        if (now >= m_nextGridScan)
        {
            m_nextGridScan = now + 5;
            double sight = focus == ScoutFocus.Wrecks ? FieldRules.SightMeters : FieldRules.SightMeters / 2;
            var sphere = new BoundingSphereD(at, sight);
            foreach (var grid in MyEntities.GetTopMostEntitiesInSphere(ref sphere).OfType<MyCubeGrid>())
            {
                if (grid.MarkedForClose || grid.Physics == null || grid.Projector != null || !MaySalvage(a, grid) || !InSight(eyes, grid.PositionComp.WorldAABB.Center, grid))
                    continue;
                var c = grid.PositionComp.WorldAABB.Center;
                if (CrewRegistry.MarkReported(a.IdentityId, "grid:" + grid.EntityId))
                    ModLink.SendEvent(a.IdentityId, FieldRules.ScoutWreckEvent, FieldRules.Report(grid.DisplayName, c.X, c.Y, c.Z));
            }
        }

        if (now >= m_nextThreatScan)
        {
            m_nextThreatScan = now + 3;
            double sight = a.Role == CrewRole.Medic ? 60 : focus == ScoutFocus.Threats ? FieldRules.SightMeters * 2 / 3 : FieldRules.SightMeters / 3;
            var sphere = new BoundingSphereD(at, sight);
            foreach (var other in MyEntities.GetTopMostEntitiesInSphere(ref sphere).OfType<MyCharacter>())
            {
                if (other == character || other.IsDead || other.MarkedForClose)
                    continue;
                long id = other.GetPlayerIdentityId();
                if (MyIDModule.GetRelationPlayerPlayer(a.IdentityId, id) != MyRelationsBetweenPlayers.Enemies || !InSight(eyes, other.PositionComp.WorldAABB.Center, other))
                    continue;
                if (CrewRegistry.MarkReported(a.IdentityId, "threat:" + other.EntityId))
                    ModLink.SendEvent(a.IdentityId, FieldRules.ScoutThreatEvent, other.DisplayName ?? "someone");
            }
        }
    }

    /// <summary>Nothing but <paramref name="target"/> (or other characters and loose items) between the eyes and the
    /// point: no ground, no other grid.</summary>
    private static bool InSight(Vector3D eyes, Vector3D point, MyEntity target)
    {
        RayHits.Clear();
        MyPhysics.CastRay(eyes, point, RayHits, MyPhysics.CollisionLayers.CollisionLayerWithoutCharacter);
        foreach (var hit in RayHits)
        {
            var e = hit.HkHitInfo.GetHitEntity()?.GetTopMostParent();
            if (e == null || e == target)
                return true;
            if (e is MyVoxelBase || e is MyCubeGrid)
                return false;
        }

        return true;
    }
}
