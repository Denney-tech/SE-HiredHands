using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// Escorts (Phase 7b; user decisions 2026-11-27): a crew-led squad that protects a player, the VIP. A higher-tier
	/// fighter leads it and recruits its own members; it splits them into a close guard and a perimeter patrol; when the
	/// leader is gone the best member takes over. The VIP can lead a squad of their own at the same time.
	/// </summary>
	public static class EscortRules
	{
		/// <summary>The close guard stays this close to the VIP.</summary>
		public const double CloseMeters = 5;

		/// <summary>The close guard fights at most this far from the VIP.</summary>
		public const double CloseLeashMeters = 10;

		/// <summary>The perimeter patrol walks a ring this far out from the VIP.</summary>
		public const double PerimeterMeters = 40;

		/// <summary>A hostile character this close to anyone the escort protects makes it rush in.</summary>
		public const double ThreatMeters = 60;

		/// <summary>At most this many vehicles crew one escort (my call, Phase 8).</summary>
		public const int MaxVehicles = 2;

		public static EscortRank ReadRank(int v)
		{
			return v >= (int)EscortRank.None && v <= (int)EscortRank.Vehicle ? (EscortRank)v : EscortRank.None;
		}

		public static EscortPatrol ReadPatrol(int v)
		{
			return v >= (int)EscortPatrol.None && v <= (int)EscortPatrol.Vehicle ? (EscortPatrol)v : EscortPatrol.None;
		}

		/// <summary>Security and Mercenaries above their first tier (Sergeant, Warden, Veteran, Elite by default) lead.</summary>
		public static bool CanLead(CrewRole role, int tier)
		{
			return SquadRules.Fights(role) && tier >= 1;
		}

		/// <summary>How many members (the leader not counted) a leader of this tier takes: MaxSquadSize, two more for the
		/// role's top tier; 0 when the server allows no squads or the crew member can't lead.</summary>
		public static int MaxMembers(Settings settings, CrewRole role, int tier)
		{
			if (settings.MaxSquadSize <= 0 || !CanLead(role, tier))
				return 0;
			var tiers = settings.Role(role).Tiers;
			bool top = tiers != null && tier == tiers.Count - 1;
			return settings.MaxSquadSize + (top ? 2 : 0);
		}

		/// <summary>Makes <paramref name="r"/> the leader of an escort for <paramref name="vip"/>, out of any squad.</summary>
		public static void Start(CrewRecord r, long vip)
		{
			SquadRules.Leave(r);
			r.VipIdentityId = vip;
			r.EscortRank = EscortRank.Leader;
			r.EscortLeaderId = string.Empty;
			r.Patrol = EscortPatrol.None;
			r.PatrolIndex = 0;
			r.PatrolCount = 0;
		}

		/// <summary>Puts <paramref name="r"/> in <paramref name="leader"/>'s escort, out of any squad.</summary>
		public static void Enlist(CrewRecord r, CrewRecord leader)
		{
			SquadRules.Leave(r);
			r.VipIdentityId = leader.VipIdentityId;
			r.EscortRank = EscortRank.Member;
			r.EscortLeaderId = leader.Id;
			r.Patrol = EscortPatrol.None;
		}

		/// <summary>Puts a posted pilot and its vehicle in <paramref name="vip"/>'s escort (Phase 8). It keeps its post: its
		/// helm is its vehicle.</summary>
		public static void JoinVehicle(CrewRecord r, long vip)
		{
			SquadRules.Leave(r);
			r.VipIdentityId = vip;
			r.EscortRank = EscortRank.Vehicle;
			r.EscortLeaderId = string.Empty;
			r.Patrol = EscortPatrol.Vehicle;
			r.PatrolIndex = 0;
			r.PatrolCount = 0;
		}

		/// <summary>The VIP's vehicle crews, in record id order, each given its place among them (spacing the ring); true
		/// when a place changed.</summary>
		public static bool PlaceVehicles(List<CrewRecord> vehicles)
		{
			vehicles.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
			bool changed = false;
			for (int i = 0; i < vehicles.Count; i++)
				changed |= Put(vehicles[i], EscortPatrol.Vehicle, i, vehicles.Count);
			return changed;
		}

		/// <summary>Takes a record out of its escort.</summary>
		public static void Leave(CrewRecord r)
		{
			r.VipIdentityId = 0;
			r.EscortRank = EscortRank.None;
			r.EscortLeaderId = string.Empty;
			r.Patrol = EscortPatrol.None;
			r.PatrolIndex = 0;
			r.PatrolCount = 0;
			r.Order = SquadOrder.None;
			r.ResumeOrder = SquadOrder.None;
			r.TargetEntityId = 0;
			r.Waiting = false;
		}

		/// <summary>The leader's members, in record id order.</summary>
		public static List<CrewRecord> MembersOf(IEnumerable<CrewRecord> all, CrewRecord leader)
		{
			var list = new List<CrewRecord>();
			foreach (var r in all)
			{
				if (r.EscortRank == EscortRank.Member && r.EscortLeaderId == leader.Id && r.VipIdentityId == leader.VipIdentityId)
					list.Add(r);
			}

			list.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
			return list;
		}

		/// <summary>
		/// The leader's call on patrols: one close guard for an escort of up to three (the leader included), two for more;
		/// the rest walk the perimeter. Security make the better bodyguards, then the higher tier; on a tie the leader
		/// stays by the VIP to command. Members on standby or waiting for the VIP are left out of the count until back.
		/// True when anyone's patrol or place changed (the leader announces it).
		/// </summary>
		public static bool Split(CrewRecord leader, List<CrewRecord> members)
		{
			var everyone = new List<CrewRecord> { leader };
			everyone.AddRange(members);
			var present = everyone.FindAll(r => r.State == CrewState.Deployed);
			int close = present.Count <= 3 ? 1 : 2;
			var ranked = new List<CrewRecord>(present);
			ranked.Sort((a, b) =>
			{
				int c = CloseScore(b).CompareTo(CloseScore(a));
				if (c != 0)
					return c;
				if (a == leader || b == leader)
					return a == leader ? -1 : 1;
				return string.CompareOrdinal(a.Id, b.Id);
			});

			var closeGuard = ranked.GetRange(0, Math.Min(close, ranked.Count));
			var perimeter = ranked.GetRange(closeGuard.Count, ranked.Count - closeGuard.Count);
			closeGuard.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
			perimeter.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
			bool changed = false;
			for (int i = 0; i < closeGuard.Count; i++)
				changed |= Put(closeGuard[i], EscortPatrol.Close, i, closeGuard.Count);
			for (int i = 0; i < perimeter.Count; i++)
				changed |= Put(perimeter[i], EscortPatrol.Perimeter, i, perimeter.Count);
			foreach (var r in everyone)
			{
				if (!present.Contains(r))
					changed |= Put(r, EscortPatrol.None, 0, 0);
			}

			return changed;
		}

		/// <summary>
		/// Who the leader recruits for its free slots, in order (user, 2026-11-27): this VIP's leaderless members first,
		/// then Security and Mercenaries in reserve, then posted Security; the higher tier first within each. Crew in a
		/// squad or another escort aren't free. Whether a candidate can get there (a kit near the VIP, or close enough to
		/// walk) is the server's to check.
		/// </summary>
		public static List<CrewRecord> Candidates(IEnumerable<CrewRecord> all, long factionId, CrewRecord leader)
		{
			var leaderless = new List<CrewRecord>();
			var reserve = new List<CrewRecord>();
			var posted = new List<CrewRecord>();
			foreach (var r in all)
			{
				if (r == leader || r.FactionId != factionId)
					continue;
				if (r.EscortRank == EscortRank.Leaderless && r.VipIdentityId == leader.VipIdentityId)
					leaderless.Add(r);
				else if (r.InGroup)
					continue;
				else if (r.State == CrewState.Reserve && SquadRules.Fights(r.Role))
					reserve.Add(r);
				else if (r.State != CrewState.Reserve && r.Role == CrewRole.Security)
					posted.Add(r);
			}

			leaderless.Sort(BestFirst);
			reserve.Sort(BestFirst);
			posted.Sort(BestFirst);
			leaderless.AddRange(reserve);
			leaderless.AddRange(posted);
			return leaderless;
		}

		/// <summary>
		/// Mends a VIP's escort whose leader is gone (died, dismissed, stood down): the highest-tier member who can lead
		/// takes over, the members it has room for stay, and the rest carry on leaderless (user, 2026-11-27). Returns the
		/// new leader; null when the escort still has its leader (nothing changed) or when nobody can lead, in which case
		/// <paramref name="standDown"/> gets everyone left, to stand down.
		/// </summary>
		/// <param name="escort">Every record escorting this VIP.</param>
		/// <param name="maxMembers">A leader's room (<see cref="MaxMembers"/>).</param>
		public static CrewRecord Repair(List<CrewRecord> escort, Func<CrewRecord, int> maxMembers, List<CrewRecord> standDown)
		{
			if (escort.Exists(r => r.EscortRank == EscortRank.Leader))
				return null;
			var orphans = escort.FindAll(r => r.EscortRank == EscortRank.Member);
			if (orphans.Count == 0)
				return null; // only leaderless members: they carry on until a leader takes them back
			var ranked = new List<CrewRecord>(orphans);
			ranked.Sort(BestFirst);
			var leader = ranked.Find(r => CanLead(r.Role, r.Tier));
			if (leader == null)
			{
				standDown.AddRange(escort);
				return null;
			}

			long vip = leader.VipIdentityId;
			Start(leader, vip);
			int room = maxMembers(leader);
			foreach (var r in ranked)
			{
				if (r == leader)
					continue;
				if (room > 0)
				{
					Enlist(r, leader);
					room--;
				}
				else
				{
					r.EscortRank = EscortRank.Leaderless;
					r.EscortLeaderId = string.Empty;
				}
			}

			return leader;
		}

		/// <summary>The higher tier first, then by record id.</summary>
		private static int BestFirst(CrewRecord a, CrewRecord b)
		{
			return b.Tier != a.Tier ? b.Tier.CompareTo(a.Tier) : string.CompareOrdinal(a.Id, b.Id);
		}

		private static int CloseScore(CrewRecord r)
		{
			return (r.Role == CrewRole.Security ? 100 : 0) + r.Tier;
		}

		private static bool Put(CrewRecord r, EscortPatrol patrol, int index, int count)
		{
			if (r.Patrol == patrol && r.PatrolIndex == index && r.PatrolCount == count)
				return false;
			r.Patrol = patrol;
			r.PatrolIndex = index;
			r.PatrolCount = count;
			return true;
		}
	}
}
