using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.GameSystems;
using Sandbox.Game.World;
using Sandbox.Game.Weapons;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// What each escort is protecting its VIP from (Phase 7b; user, 2026-11-27). The protected group is the VIP, the VIP's
/// own squad and the escort itself. A threat is whoever damaged one of them, or else the nearest hostile character
/// within <see cref="EscortRules.ThreatMeters"/> of one of them. It lasts until it is down, gone, or neither seen nor
/// attacking for <see cref="ForgetSeconds"/>; the perimeter patrol rushes it.
/// </summary>
public static class EscortWatch
{
    private const double ForgetSeconds = 10;

    private static readonly Dictionary<long, Threat> Threats = new();

    /// <summary>The threat last told to the mod per VIP (its escort vehicles rush it too; Phase 8).</summary>
    private static readonly Dictionary<long, long> Told = new();

    private static MyDamageSystem s_hooked;

    private sealed class Threat
    {
        public long EntityId;
        public string Name = string.Empty;
        public double LastSeen;
    }

    /// <summary>The entity the VIP's escort rushes now (a character, a block or a grid), or 0.</summary>
    public static long ThreatOf(long vip, out string name)
    {
        name = string.Empty;
        if (!Threats.TryGetValue(vip, out var t))
            return 0;
        name = t.Name;
        return t.EntityId;
    }

    /// <summary>Called by <see cref="CrewWatch"/> about twice a second.</summary>
    public static void Update(double now)
    {
        Hook();
        var vips = new HashSet<long>(CrewRegistry.All.Where(a => a.InEscort).Select(a => a.VipIdentityId));
        foreach (long gone in Threats.Keys.Where(v => !vips.Contains(v)).ToList())
            Threats.Remove(gone);
        foreach (long vip in vips)
        {
            if (Threats.TryGetValue(vip, out var t) && (Down(t.EntityId) || now - t.LastSeen > ForgetSeconds))
                Threats.Remove(vip);
            var seen = NearestHostile(vip);
            if (seen == null)
                continue;
            if (!Threats.TryGetValue(vip, out t))
                Threats[vip] = t = new Threat { EntityId = seen.EntityId, Name = seen.DisplayName ?? string.Empty };
            if (t.EntityId == seen.EntityId)
                t.LastSeen = now;
        }

        Tell(vips);
    }

    /// <summary>Tells the mod each VIP's threat when it changes ("escort-threat", from one of the escort).</summary>
    private static void Tell(HashSet<long> vips)
    {
        foreach (long gone in Told.Keys.Where(v => !vips.Contains(v)).ToList())
            Told.Remove(gone);
        foreach (long vip in vips)
        {
            long now = Threats.TryGetValue(vip, out var t) ? t.EntityId : 0;
            if (Told.TryGetValue(vip, out long before) ? before == now : now == 0)
                continue;
            var from = CrewRegistry.All.FirstOrDefault(a => a.VipIdentityId == vip);
            if (from == null)
                continue;
            Told[vip] = now;
            ModLink.SendEvent(from.IdentityId, PluginProtocol.EscortThreatEvent, now.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    public static void Clear()
    {
        Threats.Clear();
        Told.Clear();
    }

    /// <summary>Everyone the VIP's escort protects, alive: the VIP, the VIP's squad and the escort.</summary>
    private static IEnumerable<MyCharacter> Protected(long vip)
    {
        var who = new List<long> { vip };
        who.AddRange(CrewRegistry.All.Where(a => a.GroupLeaderIdentityId == vip).Select(a => a.IdentityId));
        foreach (long id in who)
        {
            if (MySession.Static.Players.TryGetIdentity(id)?.Character is MyCharacter c && !c.IsDead && !c.MarkedForClose)
                yield return c;
        }
    }

    private static bool IsProtected(long vip, long identity)
    {
        return identity == vip || CrewRegistry.Get(identity)?.GroupLeaderIdentityId == vip;
    }

    private static bool Hostile(long vip, long identity)
    {
        return identity == 0 || MyIDModule.GetRelationPlayerPlayer(vip, identity) == MyRelationsBetweenPlayers.Enemies;
    }

    private static MyCharacter NearestHostile(long vip)
    {
        MyCharacter best = null;
        double bestDistance = double.MaxValue;
        foreach (var p in Protected(vip))
        {
            var at = p.PositionComp.GetPosition();
            var sphere = new BoundingSphereD(at, EscortRules.ThreatMeters);
            foreach (var e in MyEntities.GetEntitiesInSphere(ref sphere))
            {
                if (e is not MyCharacter c || c.IsDead || c.MarkedForClose)
                    continue;
                long id = c.GetPlayerIdentityId();
                if (id == 0 || IsProtected(vip, id) || !Hostile(vip, id))
                    continue;
                double d = Vector3D.Distance(at, c.PositionComp.GetPosition());
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = c;
                }
            }
        }

        return best;
    }

    private static bool Down(long entityId)
    {
        var e = MyEntities.GetEntityById(entityId);
        return e == null || e.MarkedForClose || (e is MyCharacter c && c.IsDead) || (e is MyCubeBlock b && !b.IsFunctional);
    }

    /// <summary>Hooks the session's damage system once (a new session has a new one).</summary>
    private static void Hook()
    {
        var system = MyDamageSystem.Static;
        if (system == null || system == s_hooked)
            return;
        s_hooked = system;
        Threats.Clear();
        system.RegisterAfterDamageHandler(0, OnDamage);
    }

    /// <summary>Someone the escort protects was hurt: whoever did it becomes the threat.</summary>
    private static void OnDamage(object target, MyDamageInformation info)
    {
        if (target is not MyCharacter victim || victim.IsDead || info.AttackerId == 0)
            return;
        long hurt = victim.GetPlayerIdentityId();
        var attacker = Attacker(info.AttackerId, out long attackerIdentity);
        if (attacker == null)
            return;
        double now = MySession.Static.ElapsedPlayTime.TotalSeconds;
        foreach (long vip in CrewRegistry.All.Where(a => a.InEscort).Select(a => a.VipIdentityId).Distinct().ToList())
        {
            if (!IsProtected(vip, hurt) || IsProtected(vip, attackerIdentity) || !Hostile(vip, attackerIdentity))
                continue;
            Threats[vip] = new Threat { EntityId = attacker.EntityId, Name = attacker.DisplayName ?? string.Empty, LastSeen = now };
        }
    }

    /// <summary>The attacking character (a hand weapon's holder), turret or other block, or grid, and its owner.</summary>
    private static MyEntity Attacker(long attackerId, out long identity)
    {
        identity = 0;
        var e = MyEntities.GetEntityById(attackerId);
        if (e is IMyHandheldGunObject<MyDeviceBase> gun && MyEntities.GetEntityById(gun.OwnerId) is MyCharacter holder)
            e = holder;
        switch (e)
        {
            case MyCharacter c:
                identity = c.GetPlayerIdentityId();
                return c;
            case MyCubeBlock b:
                identity = b.OwnerId;
                return b;
            case MyCubeGrid g:
                identity = g.BigOwners.FirstOrDefault();
                return g;
            default:
                return null;
        }
    }
}
