using System;
using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.World;
using VRage.Game;
using VRage.Game.AI;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// Squad members with their leader (<see cref="SquadRules"/>; user, 2026-11-26).
/// <para><b>Follow:</b> a wedge slot behind the leader, walked to once more than 3 m off it. <b>Hold:</b> the hold
/// point, fighting at most 10 m from it. <b>Attack:</b> the leader's target set as the bot's own, for the vanilla
/// engage actions; once it is down, "target-down" and back to the order before. <b>Regroup:</b> the slot, without
/// fighting, then "regrouped".</para>
/// <para><b>Boarding:</b> when the leader sits, each member takes the nearest free seat of the leader's ship that isn't a
/// control seat, else stands next to the leader's seat; when the leader gets up, so do they. Left behind by the
/// leader's ship, a member is put into a free seat aboard (<see cref="WatchMovement"/>).</para>
/// </summary>
public partial class HiredHandsCrewActions
{
    private bool m_followWalking;

    private bool m_holdWalking;

    private Vector3D m_followAimed;

    /// <summary>The attack target this bot has reported down, so it reports once.</summary>
    private long m_downReported;

    private static string SeatKey(long seatId) => "seat:" + seatId;

    /// <summary>The character of the player the bot goes with (its squad leader, or the VIP it escorts), alive, or null.</summary>
    private static MyCharacter Leader(Assignment a)
    {
        var c = a == null || !a.InGroup ? null : MySession.Static.Players.TryGetIdentity(a.GroupLeaderIdentityId)?.Character;
        return c == null || c.IsDead || c.MarkedForClose ? null : c;
    }

    /// <summary>Whether a job at <paramref name="at"/> is the bot's to do: anywhere for posted crew; for a squad member
    /// within <see cref="SquadRules.JobMeters"/> of its leader, so the away team works around the leader.</summary>
    private static bool NearLeader(Assignment a, Vector3D at)
    {
        if (a == null || !a.InGroup)
            return true;
        var leader = Leader(a);
        return leader != null && Vector3D.Distance(leader.PositionComp.GetPosition(), at) <= SquadRules.JobMeters;
    }

    /// <summary>
    /// The people an away team looks after, nearest the leader's needs first: the leader and the other squad members
    /// (alive, on foot, within <see cref="SquadRules.JobMeters"/> of the leader), then the faction's other people on the
    /// leader's grid group within that reach. Empty without a leader.
    /// </summary>
    private static IEnumerable<(MyCharacter Character, long IdentityId)> SquadPeople(Assignment a, MyCubeGrid home)
    {
        var leader = Leader(a);
        if (leader == null)
            yield break;
        var at = leader.PositionComp.GetPosition();
        var seen = new HashSet<long> { a.IdentityId };
        if (leader.Parent == null && seen.Add(a.LeaderIdentityId))
            yield return (leader, a.LeaderIdentityId);
        foreach (var m in CrewRegistry.All.Where(m => m.LeaderIdentityId == a.LeaderIdentityId).ToList())
        {
            if (MySession.Static.Players.TryGetIdentity(m.IdentityId)?.Character is MyCharacter c && !c.IsDead && !c.MarkedForClose
                && c.Parent == null && Vector3D.Distance(c.PositionComp.GetPosition(), at) <= SquadRules.JobMeters && seen.Add(m.IdentityId))
                yield return (c, m.IdentityId);
        }

        if (home == null)
            yield break;
        foreach (var p in People(home, a.IdentityId))
        {
            if (Vector3D.Distance(p.Character.PositionComp.GetPosition(), at) <= SquadRules.JobMeters && seen.Add(p.IdentityId))
                yield return p;
        }
    }

    /// <summary>The seat the leader sits in, or null.</summary>
    private static MyCockpit LeaderSeat(Assignment a)
    {
        return Leader(a)?.Parent as MyCockpit;
    }

    /// <summary>What the bot acts on now: an Attack whose target is down is the order before it, and a support role
    /// told to attack keeps to that order too (it doesn't go after the target).</summary>
    private SquadOrder EffectiveOrder(Assignment a)
    {
        bool down = a.Order == SquadOrder.Attack && SquadRules.Fights(a.Role) && TargetDown(a);
        return SquadRules.Effective(a.Order, a.ResumeOrder, down, a.Role);
    }

    /// <summary>Whether the squad member moves with its leader now (Follow or Regroup), so being left behind by the
    /// leader's ship counts; one holding or attacking stays where the order put it.</summary>
    private bool MovesWithLeader(Assignment a)
    {
        var order = EffectiveOrder(a);
        return order == SquadOrder.Follow || order == SquadOrder.Regroup;
    }

    /// <summary>Whether the ordered target is dead, gone or (a block) no longer working; says "target-down" once.</summary>
    private bool TargetDown(Assignment a)
    {
        if (a.TargetEntityId == 0)
            return true;
        bool down = !ResolveTarget(a, out _, out _);
        if (down && m_downReported != a.TargetEntityId)
        {
            m_downReported = a.TargetEntityId;
            var name = MyEntities.GetEntityById(a.TargetEntityId)?.DisplayName ?? a.TargetEntityId.ToString();
            ModLink.SendEvent(a.IdentityId, "target-down", name);
        }

        return down;
    }

    /// <summary>The ordered target, alive: a character, or a block (one with its own entity, or a grid's block nearest
    /// the bot). False when it is down.</summary>
    private bool ResolveTarget(Assignment a, out MyCharacter character, out MySlimBlock block)
    {
        return ResolveEntity(a.TargetEntityId, out character, out block);
    }

    /// <summary>As <see cref="ResolveTarget"/>, for any entity id.</summary>
    private bool ResolveEntity(long entityId, out MyCharacter character, out MySlimBlock block)
    {
        character = null;
        block = null;
        var entity = MyEntities.GetEntityById(entityId);
        if (entity == null || entity.MarkedForClose)
            return false;
        if (entity is MyCharacter c)
        {
            character = c;
            return !c.IsDead;
        }

        if (entity is MyCubeBlock fat)
        {
            block = fat.SlimBlock;
            return block != null && !block.IsDestroyed && fat.IsFunctional;
        }

        if (entity is MyCubeGrid grid && Bot?.HumanoidEntity is MyCharacter me)
        {
            var at = me.PositionComp.GetPosition();
            block = grid.GetBlocks().OrderBy(b => Vector3D.DistanceSquared(grid.GridIntegerToWorld(b.Position), at)).FirstOrDefault();
            return block != null;
        }

        return false;
    }

    /// <summary>Gets out of a seat when the leader isn't seated, or sits on another ship; not a seat a crew member
    /// without a helmet breathes from (Phase 16), then it stays aboard. Always succeeds.</summary>
    [MyBehaviorTreeAction("HH_LeaveSeatWithLeader", ReturnsRunning = false)]
    protected MyBehaviorTreeState LeaveSeatWithLeader()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a != null && a.InGroup && character?.Parent is MyCockpit seat && !(m_careNeed == Need.Air && seat == m_careBlock)
            && !BreathesFromSeat(a, character, seat))
        {
            var leaderSeat = LeaderSeat(a);
            if (leaderSeat == null || !MyCubeGridGroups.Static.Mechanical.HasSameGroup(leaderSeat.CubeGrid, seat.CubeGrid))
                seat.RemovePilot();
        }

        return MyBehaviorTreeState.SUCCESS;
    }

    [MyBehaviorTreeAction("HH_LeaderSeated", ReturnsRunning = false)]
    protected MyBehaviorTreeState LeaderSeated()
    {
        return LeaderSeat(Assignment) != null ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>
    /// Aims the vanilla walk and SitInSeat at the nearest free seat of the leader's ship that isn't a control seat
    /// (passenger seats, couches, benches, beds), reserved so two members don't walk to one; a pilot takes a free helm
    /// first (Phase 8), to fly or drive the leader's vehicle. Fails with none free.
    /// </summary>
    [MyBehaviorTreeAction("HH_TargetBoardSeat", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetBoardSeat()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var leaderSeat = LeaderSeat(a);
        if (character == null || leaderSeat == null)
            return MyBehaviorTreeState.FAILURE;
        var from = character.PositionComp.GetPosition();
        Func<MyCockpit, bool> breathable = s => !SeatWithoutAir(a, character, s); // without a helmet, only seats with air
        var seat = (a.Role == CrewRole.Pilot ? FreeSeat(leaderSeat.CubeGrid, a.IdentityId, from, true, breathable) : null)
            ?? FreeSeat(leaderSeat.CubeGrid, a.IdentityId, from, false, breathable);
        if (seat == null)
            return MyBehaviorTreeState.FAILURE;
        CrewRegistry.Reservations.TryReserve(a.IdentityId, SeatKey(seat.EntityId), Now);
        var goal = seat.GetDetectorPosition();
        SetCockpitNavTarget(seat, goal);
        RememberGoal(seat.CubeGrid, seat.Min, seat.Max, seat.Orientation.Up, goal);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>With no seat free, aims the walk at a floor spot next to the leader's seat.</summary>
    [MyBehaviorTreeAction("HH_TargetLeaderSeat", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetLeaderSeat()
    {
        var leaderSeat = LeaderSeat(Assignment);
        if (leaderSeat == null || !StandSpot.TryFind(leaderSeat, out var spot))
            return MyBehaviorTreeState.FAILURE;
        AstronautTargets.ClearBlockTargets(this);
        SetGridRelativeNavTarget(spot.Translation, leaderSeat.CubeGrid);
        RememberGoal(leaderSeat.CubeGrid, leaderSeat.Min, leaderSeat.Max, leaderSeat.Orientation.Up, spot.Translation);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>
    /// Aims the walk at this bot's wedge slot behind the walking leader: succeeds while the bot should walk there
    /// (more than 3 m off it, then until within 1.5 m), fails when it is in place or the leader isn't on foot.
    /// </summary>
    [MyBehaviorTreeAction("HH_TargetFormation", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetFormation()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var leader = Leader(a);
        if (character == null || leader == null || leader.Parent != null)
        {
            m_followWalking = false;
            return MyBehaviorTreeState.FAILURE;
        }

        var slot = FormationSlot(a, leader);
        double distance = Vector3D.Distance(character.PositionComp.GetPosition(), slot);
        m_followWalking = SquadRules.ShouldWalk(m_followWalking, distance, SquadRules.FollowStartMeters, SquadRules.FollowArriveMeters);
        if (!m_followWalking)
            return MyBehaviorTreeState.FAILURE;
        if (AiTargetBase.TargetType != MyAiTargetEnum.POSITION || Vector3D.Distance(slot, m_followAimed) > SquadRules.ReaimMeters)
        {
            AstronautTargets.ClearBlockTargets(this);
            SetGridRelativeNavTarget(slot, null);
            m_followAimed = slot;
        }

        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Succeeds when the bot is more than <paramref name="meters"/> from its hold point, and then walks all the
    /// way back (<see cref="TargetHold"/>).</summary>
    [MyBehaviorTreeAction("HH_BeyondHold", ReturnsRunning = false)]
    protected MyBehaviorTreeState BeyondHold([BTParam] float meters)
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || Vector3D.Distance(character.PositionComp.GetPosition(), HoldPoint(a)) <= meters)
            return MyBehaviorTreeState.FAILURE;
        m_holdWalking = true;
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Aims the walk at the hold point: succeeds while the bot should walk there (more than 2 m off it, then
    /// until within 1 m), fails when it is in place.</summary>
    [MyBehaviorTreeAction("HH_TargetHold", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetHold()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null)
            return MyBehaviorTreeState.FAILURE;
        var point = HoldPoint(a);
        double distance = Vector3D.Distance(character.PositionComp.GetPosition(), point);
        m_holdWalking = SquadRules.ShouldWalk(m_holdWalking, distance, SquadRules.HoldStartMeters, SquadRules.HoldArriveMeters);
        if (!m_holdWalking)
            return MyBehaviorTreeState.FAILURE;
        if (AiTargetBase.TargetType != MyAiTargetEnum.POSITION || Vector3D.Distance(point, AiTargetBase.TargetPosition) > 0.1)
        {
            AstronautTargets.ClearBlockTargets(this);
            SetGridRelativeNavTarget(point, null);
        }

        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>
    /// Makes the leader's target this bot's own, for the vanilla engage actions (IsTargetSeenRecently, ShootTarget,
    /// ChaseTarget) and GotoUntilArrival. Fails when it is down.
    /// </summary>
    [MyBehaviorTreeAction("HH_TargetOrdered", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetOrdered()
    {
        var a = Assignment;
        if (a == null || a.Order != SquadOrder.Attack || !SquadRules.Fights(a.Role) || TargetDown(a) || !ResolveTarget(a, out var character, out var block))
            return MyBehaviorTreeState.FAILURE;
        SetCombatTarget(character, block);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Makes a character (or else a block) the bot's own target, for the vanilla engage actions.</summary>
    private void SetCombatTarget(MyCharacter character, MySlimBlock block)
    {
        if (character != null)
        {
            if (AiTargetBase.TargetType != MyAiTargetEnum.CHARACTER || AiTargetBase.TargetEntity != character)
            {
                MyBBMemoryTarget memory = null;
                MyBBMemoryTarget.SetTargetEntity(ref memory, MyAiTargetEnum.CHARACTER, character.EntityId);
                AstronautTargets.ClearBlockTargets(this);
                ClearGridRelativeNavTarget();
                AiTargetBase.SetTargetFromMemory(memory);
            }
        }
        else if (AiTargetBase.TargetType != MyAiTargetEnum.CUBE || AiTargetBase.GetTargetBlock() != block)
        {
            AstronautTargets.ClearBlockTargets(this);
            ClearGridRelativeNavTarget();
            AiTargetBase.SetTargetBlock(block);
        }
    }

    private static Vector3D HoldPoint(Assignment a) => new Vector3D(a.HoldX, a.HoldY, a.HoldZ);

    /// <summary>This bot's wedge slot behind the leader, level with the leader's feet.</summary>
    private static Vector3D FormationSlot(Assignment a, MyCharacter leader)
    {
        var members = CrewRegistry.All.Where(m => m.LeaderIdentityId == a.LeaderIdentityId).Select(m => m.IdentityId);
        SquadRules.Slot(SquadRules.SlotIndex(a.IdentityId, members), out double right, out double back);
        var m = leader.WorldMatrix;
        var up = m.Up;
        var forward = Vector3D.Normalize(Vector3D.Reject(m.Forward, up));
        var side = Vector3D.Cross(forward, up);
        return m.Translation + (side * right) - (forward * back);
    }

    /// <summary>The nearest free seat on the grid's group that nobody else walks to: a control seat (a pilot taking the
    /// helm, Phase 8) or one that isn't; with <paramref name="ok"/>, only seats it accepts (air, Phase 16).</summary>
    private static MyCockpit FreeSeat(MyCubeGrid grid, long identityId, Vector3D from, bool helm, Func<MyCockpit, bool> ok = null)
    {
        MyCockpit best = null;
        double bestDistance = double.MaxValue;
        foreach (var seat in Seats(grid))
        {
            if (seat.EnableShipControl != helm || seat.Pilot != null || !seat.IsFunctional || !seat.HasPlayerAccess(identityId)
                || CrewRegistry.Reservations.IsHeldByOther(identityId, SeatKey(seat.EntityId), Now) || (ok != null && !ok(seat)))
                continue;
            double d = Vector3D.DistanceSquared(seat.PositionComp.GetPosition(), from);
            if (d < bestDistance)
            {
                best = seat;
                bestDistance = d;
            }
        }

        return best;
    }

    private static IEnumerable<MyCockpit> Seats(MyCubeGrid grid)
    {
        foreach (var node in MyCubeGridGroups.Static.Mechanical.GetGroupNodes(grid))
        {
            foreach (var block in node.GetFatBlocks())
            {
                if (block is MyCockpit seat && !seat.MarkedForClose)
                    yield return seat;
            }
        }
    }
}
