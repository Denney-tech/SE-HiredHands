using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Engine.Physics;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.EntityComponents;
using VRage.Game;
using VRage.Game.AI;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// The engineer's repair work, done the way a player does it: walk up to a damaged block, hold the hand welder from
/// its own inventory on it, and let the welder take components from its own inventory, one block at a time and only
/// within the welder's real reach. Each engineer works through a batch of blocks it holds parts room for, and engineers
/// hold different blocks (<see cref="BlockReservations"/>).
/// </summary>
/// <remarks>
/// On the server the welder works on the block in the character's <c>AimedGrid</c>/<c>AimedBlock</c>
/// (<c>MyEngineerToolBase.GetTargetBlock</c>), which a player's client sets from its own raycast. These actions set
/// them only once the block is within the welder's reach from the bot's head, so a bot welds by the player's rule.
/// </remarks>
public partial class HiredHandsCrewActions
{
    /// <summary>A hand welder reaches 2 m times its DistanceMultiplier (MyEngineerToolBase.DEFAULT_REACH_DISTANCE).</summary>
    private const float BaseWeldReach = 2f;

    /// <summary>The welder per tier (plan: Apprentice, Technician, Chief). Settings.xml takes this over in Phase 4.</summary>
    private static readonly string[] WelderByTier = { "WelderItem", "Welder2Item", "Welder4Item" };

    /// <summary>A batch is at most this long, whatever it needs no parts for (straightening only).</summary>
    private const int MaxBatch = 64;

    /// <summary>The block the engineer works on now.</summary>
    private MySlimBlock m_repair;

    /// <summary>The rest of its batch, in walking order (<see cref="PlanBatch"/>), each reserved.</summary>
    private readonly List<MySlimBlock> m_batch = new List<MySlimBlock>();

    /// <summary><see cref="m_repair"/> is another engineer's block, worked on together: nothing else was left.</summary>
    private bool m_helping;

    /// <summary>Welding this long without any gain in integrity means the block needs parts.</summary>
    private const double NoProgressSeconds = 3;

    /// <summary>The block whose weld progress is being timed.</summary>
    private string m_weldProgressKey;

    private float m_weldProgress;

    private double m_weldLastAt = double.NegativeInfinity;

    private double m_weldProgressAt;

    /// <summary>When <see cref="StepIntoReach"/> started stepping (-1: not stepping).</summary>
    private double m_stepSince = -1;

    /// <summary>The block a weld made no progress on, and the bot's inventory volume then: it needs parts until the
    /// inventory changes.</summary>
    private string m_noProgressKey;

    private float m_noProgressVolume;

    private bool m_welding;

    /// <summary>When a character first stood in the welder's ray, or -1.</summary>
    private double m_blockedSince = -1;

    /// <summary>How long the bot waits for a character to leave its welder's ray before giving up on the block.</summary>
    private const double BlockedSeconds = 5;

    /// <summary>Work spots are chosen this much inside the welder's reach, so a small step doesn't lose it.</summary>
    private const float ReachMargin = 0.2f;

    /// <summary>How near its weld spot the bot steps the rest of the way itself (<see cref="StepIntoReach"/>).</summary>
    private const double StepRange = 1.5;

    /// <summary>How long it steps before it gives up on getting into reach from there.</summary>
    private const double StepSeconds = 3;

    private static readonly List<MyPhysics.HitInfo> RayHits = new List<MyPhysics.HitInfo>();

    internal static BlockReservations Reservations => CrewRegistry.Reservations;

    /// <summary>
    /// Keeps the engineer's batch: the block it works on now, then the rest in walking order. When the batch is done it
    /// plans the next (<see cref="PlanBatch"/>). Fails when there is nothing to repair or build.
    /// </summary>
    [MyBehaviorTreeAction("HH_PickRepair", ReturnsRunning = false)]
    protected MyBehaviorTreeState PickRepairAction()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || AstronautTargets.Problem != null || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;

        double now = Now;
        long owner = a.IdentityId;
        WatchResearch(); // before the first scan: the tree can tick before CrewWatch does
        if (TakePlacement(a, character) && m_pendingGrid != null)
            return m_repair != null ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE; // the placed block is on its way
        if (m_repair != null && !m_repair.IsDestroyed && !NeedsRepair(m_repair))
            Repaired(a);
        if (m_repair != null && (!StillNeedsMe(m_repair, home, owner, now) || !NearLeader(a, m_repair.WorldAABB.Center)))
            DropCurrent(owner); // includes a projected block while another crew placed waits unfinished, or one the leader left behind
        KeepBatch(home, owner, now);
        if (m_repair == null && m_batch.Count > 0)
        {
            m_repair = m_batch[0];
            m_batch.RemoveAt(0);
        }

        // With nothing in hand, or only helping, scan the grid group at most every IdleScanSeconds, not every tick.
        if ((m_repair == null || m_helping) && now >= m_nextIdleScan)
        {
            bool planned = PlanBatch(home, character, owner, now);
            if (!planned || m_helping)
                m_nextIdleScan = now + IdleScanSeconds;
        }

        if (m_repair == null)
        {
            Reservations.Release(owner);
            return MyBehaviorTreeState.FAILURE;
        }

        Reservations.SetActive(owner, m_helping ? null : KeyOf(m_repair));
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Aims the vanilla walk at a floor spot within welder reach of the picked block.</summary>
    [MyBehaviorTreeAction("HH_TargetWeldSpot", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetWeldSpot()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var block = m_repair;
        if (a == null || character == null || block == null || AstronautTargets.Problem != null)
            return MyBehaviorTreeState.FAILURE;

        // A projected block is worked on from the projector's grid, at the cells it will take there.
        var grid = WorkArea(block, out var min, out var max, out var up);
        Vector3D spot;
        var goal = StandSpot.TryFindWorkSpot(grid, min, max, up, character.PositionComp.GetPosition(), WeldReach(a) - ReachMargin, out spot, OthersNear(block, character))
            ? AstronautTargets.Reachable(this, grid, spot, 0.5f)
            : AstronautTargets.Reachable(this, grid, block.WorldAABB.Center, WeldReach(a));
        AstronautTargets.ClearBlockTargets(this);
        SetGridRelativeNavTarget(goal, grid);
        RememberGoal(grid, min, max, up, goal);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Whether the bot can weld the block from where it stands: within reach, and not standing on it.</summary>
    [MyBehaviorTreeAction("HH_InWeldReach", ReturnsRunning = false)]
    protected MyBehaviorTreeState InWeldReach()
    {
        var a = Assignment;
        if (a == null || m_repair == null || !AtWork(m_repair, WeldReach(a)))
            return MyBehaviorTreeState.FAILURE;
        ArrivedAtGoal();
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>
    /// Arrived at the weld spot (the walk stops within 1 m of it) but just out of the welder's reach, as beside a
    /// floor hole, where the drop from the eyes to the floor takes most of the reach: steps straight onto the spot. Fails
    /// at once when the bot isn't near its spot (the walk is for that), and after 3 s of stepping.
    /// </summary>
    [MyBehaviorTreeAction("HH_StepIntoReach")]
    protected MyBehaviorTreeState StepIntoReach()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_repair == null || m_goalGrid == null || m_goalGrid.MarkedForClose)
            return MyBehaviorTreeState.FAILURE;
        if (AtWork(m_repair, WeldReach(a)))
        {
            m_stepSince = -1;
            ArrivedAtGoal();
            return MyBehaviorTreeState.SUCCESS;
        }

        var goal = Vector3D.Transform(m_goalLocal, m_goalGrid.WorldMatrix);
        if (Vector3D.Distance(character.PositionComp.GetPosition(), goal) > StepRange)
        {
            m_stepSince = -1;
            return MyBehaviorTreeState.FAILURE;
        }

        if (m_stepSince < 0)
            m_stepSince = Now;
        else if (Now - m_stepSince > StepSeconds)
            return MyBehaviorTreeState.FAILURE;
        Bot.Navigation.GotoNoPath(goal, 0.1f, m_goalGrid);
        return MyBehaviorTreeState.RUNNING;
    }

    [MyBehaviorTreeAction("HH_Weld", MyBehaviorTreeActionType.INIT)]
    protected void Init_Weld()
    {
        m_welding = false;
        m_blockedSince = -1;
        m_placeSince = -1;
    }

    /// <summary>
    /// Welds the reserved block with the tier's hand welder until it is whole (SUCCESS, event "repaired"). Fails when
    /// the bot has no such welder ("no-welder"), runs out of the next component (the tree then fetches more,
    /// <see cref="HasParts"/>), loses reach, or another technician took the block.
    /// </summary>
    [MyBehaviorTreeAction("HH_Weld")]
    protected MyBehaviorTreeState Weld()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var block = m_repair;
        if (a == null || character == null || block == null || block.IsDestroyed || block.CubeGrid.MarkedForClose)
            return StopWelding(MyBehaviorTreeState.FAILURE);

        if (!NeedsRepair(block))
        {
            Repaired(a);
            return StopWelding(MyBehaviorTreeState.SUCCESS);
        }

        if (!HoldOrHelp(a.IdentityId, block, Now) || !AtWork(block, WeldReach(a)))
            return StopWelding(MyBehaviorTreeState.FAILURE);

        ArrivedAtGoal();
        var welder = WelderId(a);
        var welderHand = MyDefinitionManager.Static.TryGetHandItemForPhysicalItem(welder)?.Id;
        if (character.CurrentWeapon == null || character.CurrentWeapon.DefinitionId != welderHand)
        {
            if (!character.GetInventory().ContainItems(1, welder))
            {
                ReportOnce(a, "no-welder", welder.SubtypeName);
                return StopWelding(MyBehaviorTreeState.FAILURE);
            }

            character.SwitchToWeapon(welder);
            return MyBehaviorTreeState.RUNNING;
        }

        if (!CanWeldWithWhatIHave(block, character))
            return StopWelding(MyBehaviorTreeState.FAILURE);

        bool projected = IsProjected(block);
        Bot.Navigation.AimAt(null, AimPoint(block, character.GetHeadMatrix(true).Translation));
        if (!projected)
        {
            character.AimedGrid = block.CubeGrid.EntityId;
            character.AimedBlock = block.Position;
        }

        // The welder burns any character on its ray (MyWelder.Weld): hold fire while a crewmate stands in it.
        IgnoreHolder(character);
        var inRay = CharacterInWelderRay(character, WeldReach(a));
        if (inRay != null)
        {
            if (m_welding)
            {
                character.EndShootSync();
                m_welding = false;
            }

            if (m_blockedSince < 0)
                m_blockedSince = Now;
            else if (Now - m_blockedSince > BlockedSeconds)
            {
                ReportOnce(a, "weld-blocked", inRay.DisplayName);
                return StopWelding(MyBehaviorTreeState.FAILURE);
            }

            return MyBehaviorTreeState.RUNNING;
        }

        m_blockedSince = -1;
        if (!m_welding || !character.IsShooting(MyShootActionEnum.PrimaryAction))
        {
            // Movement (a step into reach) can end the shot without this action knowing: fire again. The no-progress
            // clock keeps running, so a welder that never fires still ends in "out of parts".
            character.BeginShoot(MyShootActionEnum.PrimaryAction);
            m_welding = true;
        }

        if (projected)
            return PlaceProjected(a, character, block);

        // A weld that raises integrity by nothing needs parts, whatever CanContinueBuild says: damage can leave the top
        // component short of full by a rounding error, so it reports welding left while only that error is welded.
        if (!block.IsFullIntegrity)
        {
            var key = KeyOf(block);
            bool resumed = Now - m_weldLastAt > 0.5; // the weld stopped in between (walked off, fetched parts)
            m_weldLastAt = Now;
            if (key != m_weldProgressKey || resumed)
            {
                m_weldProgressKey = key;
                m_weldProgress = block.Integrity;
                m_weldProgressAt = Now;
            }
            else if (block.Integrity > m_weldProgress + 0.01f)
            {
                m_weldProgress = block.Integrity;
                m_weldProgressAt = Now;
            }
            else if (Now - m_weldProgressAt > NoProgressSeconds)
            {
                m_weldProgressKey = null;
                m_noProgressKey = key;
                m_noProgressVolume = (float)character.GetInventory().CurrentVolume;
                return StopWelding(MyBehaviorTreeState.FAILURE);
            }
        }

        return MyBehaviorTreeState.RUNNING;
    }

    [MyBehaviorTreeAction("HH_Weld", MyBehaviorTreeActionType.POST)]
    protected void Post_Weld()
    {
        StopWelding(MyBehaviorTreeState.SUCCESS);
    }

    private static bool MySessionCreative => Sandbox.Game.World.MySession.Static?.CreativeMode ?? false;

    /// <summary>Whether the block needs welding: damaged or unfinished; a projected block while its projection is
    /// ordered and it isn't built.</summary>
    private static bool NeedsRepair(MySlimBlock block)
    {
        if (block.CubeGrid.Projector is Sandbox.Game.Entities.Blocks.MyProjectorBase p)
        {
            return !block.CubeGrid.MarkedForClose && p.ProjectedGrid == block.CubeGrid && CrewRegistry.WeldOrders.Contains(p.EntityId)
                && p.CanBuild(block, false) != Sandbox.ModAPI.BuildCheckResult.AlreadyBuilt;
        }

        return !block.IsDestroyed && (!block.IsFullIntegrity || block.HasDeformation);
    }

    /// <summary>The components the block still needs, added to <paramref name="into"/>: a projected block needs all.</summary>
    private static void MissingParts(MySlimBlock block, Dictionary<string, int> into)
    {
        if (!IsProjected(block))
        {
            block.GetMissingComponents(into);
            return;
        }

        foreach (var c in block.BlockDefinition.Components)
        {
            into.TryGetValue(c.Definition.Id.SubtypeName, out int n);
            into[c.Definition.Id.SubtypeName] = n + c.Count;
        }
    }

    /// <summary>A block's reservation key; a projected block's is keyed by its projector, negated.</summary>
    private static string KeyOf(MySlimBlock block)
    {
        var projector = block.CubeGrid.Projector;
        long id = projector != null ? -projector.EntityId : block.CubeGrid.EntityId;
        return BlockReservations.Key(id, block.Position.X, block.Position.Y, block.Position.Z);
    }

    /// <summary>The real grid a block is worked on from: a projected block's is its projector's.</summary>
    private static MyCubeGrid GridOf(MySlimBlock block)
    {
        return block.CubeGrid.Projector?.CubeGrid ?? block.CubeGrid;
    }

    /// <summary>What the blocks still need together, as "SteelPlate x3, Motor x1".</summary>
    private static string Missing(IEnumerable<MySlimBlock> blocks)
    {
        var total = new Dictionary<string, int>();
        var missing = new Dictionary<string, int>();
        foreach (var block in blocks)
        {
            missing.Clear();
            MissingParts(block, missing);
            foreach (var kv in missing)
            {
                total.TryGetValue(kv.Key, out var n);
                total[kv.Key] = n + kv.Value;
            }
        }

        return string.Join(", ", total.Select(kv => kv.Key + " x" + kv.Value));
    }

    private MyBehaviorTreeState StopWelding(MyBehaviorTreeState result)
    {
        var character = Bot?.HumanoidEntity;
        if (m_welding && character != null)
        {
            character.EndShootSync();
            Bot.Navigation.StopAiming();
        }

        if (character != null)
            Patches.WelderPatches.Disarm(character.EntityId);
        m_welding = false;
        m_placeSince = -1;
        return result;
    }

    /// <summary>The block being repaired is whole: free it and report it (the tree may notice first, or the weld).</summary>
    private void Repaired(Assignment a)
    {
        var block = m_repair;
        DropCurrent(a.IdentityId);
        m_waiting.Remove(KeyOf(block));
        if (!IsProjected(block)) // built by someone, or no longer ordered: nothing to report
            ModLink.SendEvent(a.IdentityId, "repaired", block.BlockDefinition.DisplayNameText);
    }

    /// <summary>Lets go of the block worked on now; the batch's next block follows.</summary>
    private void DropCurrent(long owner)
    {
        if (m_repair != null)
            Reservations.Release(owner, KeyOf(m_repair));
        m_repair = null;
        m_helping = false;
    }

    /// <summary>The engineer holds the block, or helps the engineer working on it.</summary>
    private bool HoldOrHelp(long owner, MySlimBlock block, double now)
    {
        var key = KeyOf(block);
        if (Reservations.TryReserve(owner, key, now))
        {
            m_helping = false; // the other engineer let it go: it is this one's now
            return true;
        }

        return m_helping && Reservations.IsActiveForOther(owner, key, now);
    }

    /// <summary>Drops batch blocks that no longer need this engineer (repaired, waiting, taken over, gone) and renews
    /// the reservations of the rest.</summary>
    private void KeepBatch(MyCubeGrid home, long owner, double now)
    {
        for (int i = m_batch.Count - 1; i >= 0; i--)
        {
            var block = m_batch[i];
            if (block.CubeGrid.MarkedForClose || !NeedsRepair(block) || IsWaiting(block, now)
                || !MyCubeGridGroups.Static.Mechanical.HasSameGroup(home, GridOf(block))
                || (IsProjected(block) && PlacementBlocked(owner, now, GridOf(block)))
                || !Reservations.TryReserve(owner, KeyOf(block), now))
            {
                if (Reservations.IsHeldBy(owner, KeyOf(block)))
                    Reservations.Release(owner, KeyOf(block));
                m_batch.RemoveAt(i);
            }
        }
    }

    private void ReportOnce(Assignment a, string name, string detail)
    {
        if (CrewRegistry.MarkReported(a.IdentityId, name + ":" + detail))
            ModLink.SendEvent(a.IdentityId, name, detail);
    }

    private bool StillNeedsMe(MySlimBlock block, MyCubeGrid home, long owner, double now)
    {
        return block != null && !block.CubeGrid.MarkedForClose && NeedsRepair(block)
            && MyCubeGridGroups.Static.Mechanical.HasSameGroup(home, GridOf(block))
            && (!IsProjected(block) || !PlacementBlocked(owner, now, GridOf(block)))
            && HoldOrHelp(owner, block, now);
    }

    /// <summary>
    /// Plans the next batch (user, 2026-11-26): from the blocks of the grid group that need welding (damaged, or
    /// placed and not yet built), those no other engineer holds; if there are none, those other engineers hold but
    /// aren't working on yet, taken over; in walking order from the bot, nearest next, as many as the bot's free
    /// inventory holds the parts for, whether or not the stores have them all. With nothing else left, it helps the
    /// nearest engineer at work (<see cref="m_helping"/>). False when there is nothing to do.
    /// </summary>
    private bool PlanBatch(MyCubeGrid home, MyCharacter character, long owner, double now)
    {
        var free = new List<MySlimBlock>();
        var idle = new List<MySlimBlock>();
        var from = character.PositionComp.GetPosition();
        var squad = Assignment is Assignment s && s.InSquad ? s : null; // an away team repairs near its leader only
        MySlimBlock help = null;
        double helpDistance = double.MaxValue;
        foreach (var grid in MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home))
        {
            if (grid.Projector != null || grid.MarkedForClose)
                continue;
            foreach (var block in grid.GetBlocks())
            {
                if (!NeedsRepair(block) || IsWaiting(block, now) || !Researched(block, owner) || (squad != null && !NearLeader(squad, block.WorldAABB.Center)))
                    continue;
                var key = KeyOf(block);
                if (!Reservations.IsHeldByOther(owner, key, now))
                    free.Add(block);
                else if (!Reservations.IsActiveForOther(owner, key, now))
                    idle.Add(block);
                else
                {
                    double d = Vector3D.DistanceSquared(from, block.WorldAABB.Center);
                    if (d < helpDistance)
                    {
                        helpDistance = d;
                        help = block;
                    }
                }
            }
        }

        // Repairs first; then ordered projections (HiredHandsCrewActions.Projection.cs); then helping.
        var pool = free.Count > 0 ? free : idle;
        if (pool.Count == 0 && squad == null && Assignment is Assignment a)
            pool = ProjectedWork(home, a, now);
        var batch = Route(pool, from, character)
            .Where(b => Reservations.TryTakeOver(owner, KeyOf(b), now)).ToList();
        if (batch.Count > 0)
        {
            if (m_repair != null)
                DropCurrent(owner);
            m_helping = false;
            m_repair = batch[0];
            m_batch.Clear();
            m_batch.AddRange(batch.Skip(1));
            return true;
        }

        if (help == null)
            return false;
        if (m_repair != help)
        {
            DropCurrent(owner);
            m_repair = help;
        }

        m_helping = true;
        return true;
    }

    /// <summary>
    /// The batch: from <paramref name="from"/>, the nearest block, then the nearest to that, and so on while the parts
    /// they still need (beyond what the bot carries) fit its free inventory, by volume and by mass, counting the scrap
    /// it will put down as free. The first block always joins, even when its parts don't all fit (the bot then makes
    /// more than one trip for it).
    /// </summary>
    private List<MySlimBlock> Route(List<MySlimBlock> pool, Vector3D from, MyCharacter character)
    {
        var batch = new List<MySlimBlock>();
        var inventory = character.GetInventory();
        double room = (double)(inventory.MaxVolume - inventory.CurrentVolume);
        double massRoom = (double)inventory.MaxMass - (double)inventory.CurrentMass;
        foreach (var kv in Surplus().Where(s => s.Key.TypeId != typeof(MyObjectBuilder_Component)))
        {
            // Scrap and other non-components it carries beyond its kit are put down at the store (TakeParts).
            var item = MyDefinitionManager.Static.GetPhysicalItemDefinition(kv.Key);
            room += kv.Value * (item?.Volume ?? 0f);
            massRoom += kv.Value * (item?.Mass ?? 0f);
        }

        var carried = new Dictionary<MyDefinitionId, int>();
        var missing = new Dictionary<string, int>();
        var at = from;
        while (pool.Count > 0 && batch.Count < MaxBatch)
        {
            int nearest = 0;
            double best = double.MaxValue;
            for (int i = 0; i < pool.Count; i++)
            {
                double d = Vector3D.DistanceSquared(at, pool[i].WorldAABB.Center);
                if (d < best)
                {
                    best = d;
                    nearest = i;
                }
            }

            var block = pool[nearest];
            missing.Clear();
            MissingParts(block, missing);
            double volume = 0;
            double mass = 0;
            var use = new Dictionary<MyDefinitionId, int>();
            foreach (var kv in missing)
            {
                var id = new MyDefinitionId(typeof(MyObjectBuilder_Component), kv.Key);
                if (!carried.TryGetValue(id, out var left))
                    left = CrewInventory.Count(inventory, id);
                int fromCarried = System.Math.Min(left, kv.Value);
                use[id] = left - fromCarried;
                var item = MyDefinitionManager.Static.GetPhysicalItemDefinition(id);
                volume += (kv.Value - fromCarried) * (item?.Volume ?? 0f);
                mass += (kv.Value - fromCarried) * (item?.Mass ?? 0f);
            }

            if (batch.Count > 0 && (volume > room || mass > massRoom))
                break;
            foreach (var kv in use)
                carried[kv.Key] = kv.Value;
            room -= volume;
            massRoom -= mass;
            batch.Add(block);
            at = block.WorldAABB.Center;
            pool[nearest] = pool[pool.Count - 1];
            pool.RemoveAt(pool.Count - 1);
        }

        return batch;
    }

    /// <summary>The blocks in the order the bot works through them: the one now, then the rest of the batch.</summary>
    private IEnumerable<MySlimBlock> Work()
    {
        if (m_repair != null)
            yield return m_repair;
        foreach (var block in m_batch)
            yield return block;
    }

    /// <summary>Where other characters stand near the block, for picking a work spot apart from them.</summary>
    private static List<Vector3D> OthersNear(MySlimBlock block, MyCharacter character)
    {
        var sphere = new BoundingSphereD(block.WorldAABB.Center, 8);
        return MyEntities.GetTopMostEntitiesInSphere(ref sphere).OfType<MyCharacter>()
            .Where(c => c != character && !c.IsDead).Select(c => c.PositionComp.GetPosition()).ToList();
    }

    private bool InReach(MySlimBlock block, float reach)
    {
        var head = Bot.HumanoidEntity.GetHeadMatrix(true).Translation;
        return block.WorldAABB.Distance(head) <= reach;
    }

    /// <summary>Within reach, and not standing on the block (the welder would point down through the bot).</summary>
    private bool AtWork(MySlimBlock block, float reach)
    {
        var grid = WorkArea(block, out var min, out var max, out var up);
        return InReach(block, reach) && !StandSpot.StandsOn(grid, min, max, up, Bot.HumanoidEntity.PositionComp.GetPosition());
    }

    /// <summary>A point just inside the block's surface nearest the eyes, so the welder's ray meets the block first.</summary>
    private static Vector3D AimPoint(MySlimBlock block, Vector3D eyes)
    {
        var grid = block.CubeGrid;
        double size = grid.GridSize;
        var box = new BoundingBoxD(((Vector3D)block.Min - 0.5) * size, ((Vector3D)block.Max + 0.5) * size);
        var local = Vector3D.Transform(eyes, grid.PositionComp.WorldMatrixNormalizedInv);
        var surface = Vector3D.Clamp(local, box.Min, box.Max);
        var inward = box.Center - surface;
        double length = inward.Length();
        var aim = length > 0.25 ? surface + inward * (0.25 / length) : box.Center;
        return Vector3D.Transform(aim, grid.WorldMatrix);
    }

    /// <summary>
    /// Keeps the hand welder's ray from finding its holder. The ray starts inside the holder's body
    /// (WeaponPosition.LogicalPositionWorld), so without this the welder burns the bot holding it; the hand drill
    /// ignores its holder the same way (MyHandDrill.OnControlAcquired).
    /// </summary>
    private static void IgnoreHolder(MyCharacter character)
    {
        var caster = (character.CurrentWeapon as MyEntity)?.Components.Get<MyCasterComponent>()?.Caster;
        caster?.IgnoredEntities.Add(character);
    }

    /// <summary>Another character on the hand welder's ray (the tool's caster, MyDrillSensorRayCast), or null.</summary>
    private static MyCharacter CharacterInWelderRay(MyCharacter character, float reach)
    {
        var from = character.WeaponPosition.LogicalPositionWorld;
        var to = from + character.WeaponPosition.LogicalOrientationWorld * reach;
        RayHits.Clear();
        MyPhysics.CastRay(from, to, RayHits, 24);
        foreach (var hit in RayHits)
        {
            if (hit.HkHitInfo.GetHitEntity()?.GetTopMostParent() is MyCharacter hitCharacter && hitCharacter != character)
                return hitCharacter;
        }

        return null;
    }

    /// <summary>The tier's welder: the assignment's Tool (Settings.xml), else the plugin's table by tier.</summary>
    private static MyDefinitionId WelderId(Assignment a)
    {
        if (!string.IsNullOrEmpty(a.Tool))
            return new MyDefinitionId(typeof(MyObjectBuilder_PhysicalGunObject), a.Tool);
        int tier = MathHelper.Clamp(a.Tier, 0, WelderByTier.Length - 1);
        return new MyDefinitionId(typeof(MyObjectBuilder_PhysicalGunObject), WelderByTier[tier]);
    }

    private static float WeldReach(Assignment a)
    {
        var id = WelderId(a);
        var hand = MyDefinitionManager.Static.TryGetHandItemForPhysicalItem(id) as MyEngineerToolBaseDefinition;
        return BaseWeldReach * (hand?.DistanceMultiplier ?? 1f);
    }
}
