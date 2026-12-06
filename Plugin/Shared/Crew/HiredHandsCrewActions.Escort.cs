using System;
using System.Linq;
using HiredHands.Core;
using Sandbox.Game.AI;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.GameSystems;
using VRage.Game;
using VRage.Game.AI;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// Escorts (Phase 7b; user decisions 2026-11-27): the leader's split puts each member in the close guard (a spot beside
/// the VIP, never chasing: <see cref="MayChase"/>) or the perimeter patrol (walking a ring about 40 m out, on ground it
/// can reach, and rushing whatever <see cref="EscortWatch"/> has as the VIP's threat). The leader calls the split and the
/// rush with a gesture and a radio line. Boarding, waiting, left behind and the player's Attack work as for squads.
/// </summary>
public partial class HiredHandsCrewActions
{
    /// <summary>A perimeter step around the ring when the bot reaches its waypoint.</summary>
    private const double PatrolStepRadians = Math.PI / 6;

    /// <summary>A new waypoint at the latest this often, so a bot that can't reach one doesn't stand about.</summary>
    private const double PatrolWaypointSeconds = 20;

    private static readonly string[] RushEmotes = { "EmoteCharge", "EmotePointAggressive" };

    private bool m_closeWalking;

    private bool m_patrolHasPoint;

    private Vector3D m_patrolPoint;

    private double m_patrolAngle = double.NaN;

    private double m_patrolPickedAt;

    private long m_patrolFor;

    /// <summary>The split this leader last called, and the threat it last called.</summary>
    private int m_splitCalled;

    private long m_threatCalled;

    private int m_rushCalls;

    [MyBehaviorTreeAction("HH_InEscort", ReturnsRunning = false)]
    protected MyBehaviorTreeState InEscort()
    {
        return Assignment?.InEscort == true ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Whether the escort member is in the named patrol (Close, Perimeter, None for one not split yet).</summary>
    [MyBehaviorTreeAction("HH_IsPatrol", ReturnsRunning = false)]
    protected MyBehaviorTreeState IsPatrol([BTParam] string patrol)
    {
        var a = Assignment;
        return a != null && a.InEscort && Enum.TryParse(patrol, true, out EscortPatrol wanted) && a.Patrol == wanted
            ? MyBehaviorTreeState.SUCCESS
            : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>The VIP's threat becomes this bot's target (perimeter patrol); fails when there is none.</summary>
    [MyBehaviorTreeAction("HH_TargetThreat", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetThreat()
    {
        var a = Assignment;
        long threat = a != null && a.InEscort ? EscortWatch.ThreatOf(a.VipIdentityId, out _) : 0;
        if (threat == 0 || !ResolveEntity(threat, out var character, out var block))
            return MyBehaviorTreeState.FAILURE;
        SetCombatTarget(character, block);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>
    /// Aims the walk at this bot's spot beside the VIP (the close guard: 2 m to one side, a step behind; a member not
    /// split yet goes there too): succeeds while it should walk (more than 2.5 m off, then until within 1 m), fails when
    /// it is in place or the VIP isn't on foot.
    /// </summary>
    [MyBehaviorTreeAction("HH_TargetCloseGuard", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetCloseGuard()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var vip = Leader(a);
        if (a == null || character == null || vip == null || vip.Parent != null)
        {
            m_closeWalking = false;
            return MyBehaviorTreeState.FAILURE;
        }

        var m = vip.WorldMatrix;
        var forward = Vector3D.Normalize(Vector3D.Reject(m.Forward, m.Up));
        var side = Vector3D.Cross(forward, m.Up);
        var spot = m.Translation + (side * (a.PatrolIndex % 2 == 0 ? 2 : -2)) - forward;
        double distance = Vector3D.Distance(character.PositionComp.GetPosition(), spot);
        m_closeWalking = SquadRules.ShouldWalk(m_closeWalking, distance, 2.5, 1);
        if (!m_closeWalking)
            return MyBehaviorTreeState.FAILURE;
        if (AiTargetBase.TargetType != MyAiTargetEnum.POSITION || Vector3D.Distance(spot, m_followAimed) > SquadRules.ReaimMeters)
        {
            AstronautTargets.ClearBlockTargets(this);
            SetGridRelativeNavTarget(spot, MyEntities.GetEntityById(a.GridId) as MyCubeGrid);
            m_followAimed = spot;
        }

        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>
    /// Aims the walk at this bot's waypoint on the perimeter, a ring about <see cref="EscortRules.PerimeterMeters"/>
    /// around the VIP with the patrol's members spread around it; on arrival (or after
    /// <see cref="PatrolWaypointSeconds"/>) it steps on around the ring, alternate members each way. The waypoint is a
    /// floor spot on the VIP's grid group, or the planet's surface; in open space the ring pulls in. Fails when the VIP
    /// isn't on foot or no waypoint is found.
    /// </summary>
    [MyBehaviorTreeAction("HH_TargetPerimeter", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetPerimeter()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var vip = Leader(a);
        if (a == null || character == null || vip == null || vip.Parent != null)
            return MyBehaviorTreeState.FAILURE;

        double now = Now;
        int count = Math.Max(1, a.PatrolCount);
        if (double.IsNaN(m_patrolAngle) || m_patrolFor != a.VipIdentityId)
        {
            m_patrolAngle = 2 * Math.PI * a.PatrolIndex / count;
            m_patrolFor = a.VipIdentityId;
            m_patrolHasPoint = false;
        }

        var at = character.PositionComp.GetPosition();
        bool arrived = m_patrolHasPoint && Vector3D.Distance(at, m_patrolPoint) <= 2.5;
        if (!m_patrolHasPoint || arrived || now - m_patrolPickedAt > PatrolWaypointSeconds)
        {
            if (m_patrolHasPoint)
                m_patrolAngle += a.PatrolIndex % 2 == 0 ? PatrolStepRadians : -PatrolStepRadians;
            m_patrolHasPoint = PerimeterPoint(a, vip, m_patrolAngle, out m_patrolPoint);
            m_patrolPickedAt = now;
            if (!m_patrolHasPoint)
                return MyBehaviorTreeState.FAILURE;
            AstronautTargets.ClearBlockTargets(this);
            SetGridRelativeNavTarget(m_patrolPoint, MyEntities.GetEntityById(a.GridId) as MyCubeGrid);
        }

        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>
    /// Called by <see cref="CrewWatch"/>: the escort's leader calls a new split (pointing toward the perimeter, or
    /// waving the escort in when it formed) and a new threat (a charge or an aggressive point, and "escort-contact"
    /// naming it), as a player leading would.
    /// </summary>
    internal void WatchEscort()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || a.EscortRank != EscortRank.Leader || character == null || character.IsDead || character.MarkedForClose)
            return;

        var escort = CrewRegistry.All.Where(m => m.VipIdentityId == a.VipIdentityId && m.IdentityId != a.IdentityId).ToList();
        int split = escort.Aggregate(17, (h, m) => unchecked((h * 31) + (int)m.IdentityId + ((int)m.Patrol * 7) + (m.PatrolIndex * 101)));
        if (split != m_splitCalled && escort.Count > 0)
        {
            bool first = m_splitCalled == 0;
            m_splitCalled = split;
            if (character.Parent == null)
                PlayEmote(character, first ? "EmoteAssistCome" : PointToward(character, escort.FirstOrDefault(m => m.Patrol == EscortPatrol.Perimeter)));
        }

        long threat = EscortWatch.ThreatOf(a.VipIdentityId, out string name);
        if (threat == 0)
        {
            m_threatCalled = 0;
            return;
        }

        if (threat == m_threatCalled)
            return;
        m_threatCalled = threat;
        if (character.Parent == null)
            PlayEmote(character, RushEmotes[m_rushCalls++ % RushEmotes.Length]);
        ModLink.SendEvent(a.IdentityId, "escort-contact", name);
    }

    /// <summary>The pointing gesture toward a member (forward, left, right or back of the leader); "come here" for none.</summary>
    private static string PointToward(MyCharacter leader, Assignment member)
    {
        var other = member != null ? Sandbox.Game.World.MySession.Static.Players.TryGetIdentity(member.IdentityId)?.Character : null;
        if (other == null)
            return "EmoteAssistCome";
        var m = leader.WorldMatrix;
        var to = Vector3D.Reject(other.PositionComp.GetPosition() - m.Translation, m.Up);
        if (to.LengthSquared() < 0.01)
            return "EmotePointForward";
        to.Normalize();
        double ahead = Vector3D.Dot(to, m.Forward);
        double right = Vector3D.Dot(to, m.Right);
        if (Math.Abs(ahead) >= Math.Abs(right))
            return ahead >= 0 ? "EmotePointForward" : "EmotePointBack";
        return right >= 0 ? "EmotePointRight" : "EmotePointLeft";
    }

    /// <summary>The perimeter waypoint at <paramref name="angle"/> around the VIP, on ground the bot can reach.</summary>
    private static bool PerimeterPoint(Assignment a, MyCharacter vip, double angle, out Vector3D point)
    {
        var centre = vip.PositionComp.GetPosition();
        var gravity = (Vector3D)MyGravityProviderSystem.CalculateTotalGravityInPoint(centre);
        var up = gravity.LengthSquared() > 0.01 ? -Vector3D.Normalize(gravity) : vip.WorldMatrix.Up;
        var forward = Vector3D.Reject(vip.WorldMatrix.Forward, up);
        forward = forward.LengthSquared() > 0.01 ? Vector3D.Normalize(forward) : Vector3D.CalculatePerpendicularVector(up);
        var side = Vector3D.Cross(forward, up);
        var direction = (forward * Math.Cos(angle)) + (side * Math.Sin(angle));

        if (MyEntities.GetEntityById(a.GridId) is MyCubeGrid grid && !grid.MarkedForClose)
        {
            // On the VIP's ship or base: the floor spot nearest the ring point, inside the grid; nearer in if none.
            foreach (double radius in new[] { EscortRules.PerimeterMeters, EscortRules.PerimeterMeters / 2, EscortRules.CloseLeashMeters })
            {
                var target = Vector3D.Clamp(centre + (direction * radius), grid.PositionComp.WorldAABB.Min, grid.PositionComp.WorldAABB.Max);
                var cell = Vector3I.Clamp(grid.WorldToGridInteger(target), grid.Min, grid.Max);
                var gridUp = Base6Directions.GetClosestDirection((Vector3)Vector3D.TransformNormal(up, grid.PositionComp.WorldMatrixNormalizedInv));
                if (StandSpot.TryFind(grid, cell, cell, gridUp, out var spot) && Vector3D.Distance(spot.Translation, centre) > EscortRules.CloseMeters)
                {
                    point = spot.Translation;
                    return true;
                }
            }

            point = centre;
            return false;
        }

        var planet = MyGamePruningStructure.GetClosestPlanet(centre);
        if (planet != null && gravity.LengthSquared() > 0.01)
        {
            point = planet.GetClosestSurfacePointGlobal(centre + (direction * EscortRules.PerimeterMeters));
            return true;
        }

        // In open space, off any grid: the ring pulls in to the close guard's reach.
        point = centre + (direction * EscortRules.CloseLeashMeters);
        return true;
    }
}
