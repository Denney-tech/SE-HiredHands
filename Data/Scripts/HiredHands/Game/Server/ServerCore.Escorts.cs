using System.Collections.Generic;
using System.Linq;
using System.Text;
using HiredHands.Core;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRageMath;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// Escorts on the mod's side (Phase 7b; user decisions 2026-11-27): a higher-tier fighter leads an escort for a player
	/// (the VIP), recruits its own members under the joining rules, splits them into a close guard and a perimeter
	/// patrol, and is replaced by its best member when it is gone. Squad code does the rest: an escort member is "with" its
	/// VIP the way a squad member is with its leader (<see cref="CrewRecord.GroupLeaderIdentityId"/>).
	/// </summary>
	public partial class ServerCore
	{
		/// <summary>Everyone escorting this player: leader, members and leaderless members.</summary>
		private List<CrewRecord> EscortOf(long factionId, long vip)
		{
			var list = new List<CrewRecord>();
			foreach (var r in m_roster.ForFaction(factionId))
			{
				if (r.VipIdentityId == vip)
					list.Add(r);
			}

			return list;
		}

		private void HandleEscort(ulong sender, IMyFaction faction, bool mayManage, CrewRecord r, long identity)
		{
			var escort = EscortOf(faction.FactionId, identity);
			var current = escort.FirstOrDefault(e => e.EscortRank == EscortRank.Leader);
			string title = r != null ? m_settings.Tier(r.Role, r.Tier).Name + " " + CrewRoles.DisplayName(r.Role) : string.Empty;
			string other = r != null && r.InGroup && r.GroupLeaderIdentityId != identity ? IdentityName(r.GroupLeaderIdentityId) : null;
			string p = Rules.EscortProblem(r, faction.FactionId, mayManage, identity, title, other, current != null ? current.Name : null, m_settings.MaxSquadSize);
			var vip = LeaderBody(identity);
			if (p == null && vip == null)
				p = "You need to be out and about (not dead) to be escorted.";
			if (p == null && !CanReach(r, vip, faction))
				p = "There's no working medical room or survival kit of your faction within " + (int)SquadRules.JoinMeters + " m of you for " + r.Name + " to come out of.";
			if (p != null)
			{
				Reply(sender, p);
				return;
			}

			EscortRules.Start(r, identity);
			string q = Bring(r, faction, vip);
			if (q != null)
			{
				EscortRules.Leave(r);
				Reply(sender, q);
				return;
			}

			// Leaderless members of an earlier escort of this VIP come back under the new leader first.
			Refill(r, faction, vip, int.MaxValue);
			EscortRules.Split(r, EscortRules.MembersOf(m_roster.All, r));
			PublishEscort(faction.FactionId, identity);
			SayEvent(r, "escort-formed", string.Empty);
			Reply(sender, r.Name + " leads your escort and will bring up to " + EscortRules.MaxMembers(m_settings, r.Role, r.Tier) + " more from your reserve and posts.");
			Log.Info(r.Name + " leads an escort for " + IdentityName(identity) + ".");
			BroadcastPosts(faction.FactionId);
		}

		private void HandleStandDownEscort(ulong sender, IMyFaction faction, long identity)
		{
			var escort = EscortOf(faction.FactionId, identity);
			if (escort.Count == 0)
			{
				Reply(sender, "You have no escort.");
				return;
			}

			var lines = new List<string>();
			foreach (var m in escort)
			{
				var body = m.CharacterId != 0 ? MyAPIGateway.Entities.GetEntityById(m.CharacterId) as IMyCharacter : null;
				SayEvent(m, "squad-stood-down", string.Empty);
				lines.Add(StandDown(m, faction, body));
			}

			Reply(sender, string.Join(" ", lines));
		}

		/// <summary>
		/// Once a reconcile pass, for every escorted player: a leader that is gone is replaced (or the escort stands down);
		/// a leader that is out with its VIP refills one free slot and splits its patrols again when its escort changed.
		/// </summary>
		private void EscortPass()
		{
			var vips = new HashSet<long>();
			foreach (var r in m_roster.All)
			{
				if (r.InEscort)
					vips.Add(r.VipIdentityId);
			}

			foreach (long vip in vips)
			{
				var anyone = m_roster.All.First(r => r.VipIdentityId == vip);
				var faction = MyAPIGateway.Session.Factions.TryGetFactionById(anyone.FactionId);
				if (faction == null)
					continue;
				var escort = EscortOf(faction.FactionId, vip);
				var standDown = new List<CrewRecord>();
				var promoted = EscortRules.Repair(escort, e => EscortRules.MaxMembers(m_settings, e.Role, e.Tier), standDown);
				if (promoted != null)
				{
					SayEvent(promoted, "escort-takeover", string.Empty);
					foreach (var e in escort.Where(e => e.EscortRank == EscortRank.Leaderless))
						SayEvent(e, "escort-leaderless", promoted.Name);
					Log.Info(promoted.Name + " took over " + IdentityName(vip) + "'s escort.");
				}

				foreach (var e in standDown)
				{
					var body = e.CharacterId != 0 ? MyAPIGateway.Entities.GetEntityById(e.CharacterId) as IMyCharacter : null;
					Log.Info("Escort without anyone to lead it: " + StandDown(e, faction, body));
				}

				if (EscortRules.PlaceVehicles(escort.Where(e => e.IsEscortVehicle).ToList()))
					PublishEscort(faction.FactionId, vip);
				var leader = escort.FirstOrDefault(e => e.EscortRank == EscortRank.Leader && e.InEscort);
				if (leader == null)
					continue;
				var vipBody = LeaderBody(vip);
				if (leader.State == CrewState.Deployed && vipBody != null && !leader.Waiting)
					Refill(leader, faction, vipBody, 1);
				var members = EscortRules.MembersOf(m_roster.All, leader);
				if (EscortRules.Split(leader, members) || promoted != null)
				{
					var close = members.Concat(new[] { leader }).Where(e => e.Patrol == EscortPatrol.Close).Select(e => e.Name).ToList();
					if (members.Count > 0 && close.Count > 0)
						SayEvent(leader, "escort-split", string.Join(" and ", close));
					PublishEscort(faction.FactionId, vip);
				}
			}
		}

		/// <summary>Recruits up to <paramref name="most"/> members for the leader's free slots, in the leader's order
		/// (<see cref="EscortRules.Candidates"/>), skipping those who can't get there.</summary>
		private void Refill(CrewRecord leader, IMyFaction faction, IMyCharacter vip, int most)
		{
			int room = EscortRules.MaxMembers(m_settings, leader.Role, leader.Tier) - EscortRules.MembersOf(m_roster.All, leader).Count;
			if (room <= 0 || most <= 0)
				return;
			foreach (var c in EscortRules.Candidates(m_roster.ForFaction(faction.FactionId), faction.FactionId, leader))
			{
				if (room <= 0 || most <= 0)
					break;
				bool leaderless = c.EscortRank == EscortRank.Leaderless;
				if (!leaderless && !CanReach(c, vip, faction))
					continue;
				EscortRules.Enlist(c, leader);
				string p = leaderless ? null : Bring(c, faction, vip);
				if (p != null)
				{
					EscortRules.Leave(c);
					Log.Info(c.Name + " could not join " + leader.Name + "'s escort: " + p);
					continue;
				}

				room--;
				most--;
				Publish(c);
				SayEvent(leader, "escort-recruited", c.Name);
				Log.Info(c.Name + " joined " + leader.Name + "'s escort.");
			}
		}

		/// <summary>Whether a crew member can get to the VIP: deployed within <see cref="SquadRules.JoinMeters"/>, or a
		/// faction medical room or survival kit within that of the VIP to come out of.</summary>
		private bool CanReach(CrewRecord r, IMyCharacter vip, IMyFaction faction)
		{
			if (r == null || vip == null)
				return false;
			var body = r.CharacterId != 0 ? MyAPIGateway.Entities.GetEntityById(r.CharacterId) as IMyCharacter : null;
			if (r.State == CrewState.Deployed && body != null && !body.IsDead && Vector3D.Distance(body.GetPosition(), vip.GetPosition()) <= SquadRules.JoinMeters)
				return true;
			return KitNear(vip, faction) != null;
		}

		/// <summary>Gets a crew member who now has the VIP set to the VIP: deployed nearby, it walks (its body stays);
		/// otherwise it comes out of the kit nearest the VIP. Null on success, else why not.</summary>
		private string Bring(CrewRecord r, IMyFaction faction, IMyCharacter vip)
		{
			var body = r.CharacterId != 0 ? MyAPIGateway.Entities.GetEntityById(r.CharacterId) as IMyCharacter : null;
			bool alive = r.State == CrewState.Deployed && body != null && !body.IsDead && !body.MarkedForClose;
			if (alive && Vector3D.Distance(body.GetPosition(), vip.GetPosition()) <= SquadRules.JoinMeters)
			{
				r.Order = SquadOrder.None;
				m_leaderGrids[r.VipIdentityId] = FindLeaderGrid(vip, faction);
				Publish(r);
				return null;
			}

			if (KitNear(vip, faction) == null)
				return "no medical room or survival kit near the VIP";
			if (alive)
			{
				TakeBodyAway(r, faction, body);
				r.State = CrewState.Standby;
			}

			string p = SpawnForSquad(r, faction, vip);
			if (p != null && r.State == CrewState.Reserve)
				return p;
			return null; // on standby it comes out of a kit near the VIP when it can (Redeploy)
		}

		/// <summary>Republishes everyone escorting the VIP (after a split or a takeover).</summary>
		private void PublishEscort(long factionId, long vip)
		{
			foreach (var r in EscortOf(factionId, vip))
				Publish(r);
		}

		/// <summary>" Your escort (Name leading, n): ..." for /hh squad, or empty without one.</summary>
		private string EscortStatus(IMyFaction faction, long identity)
		{
			var escort = EscortOf(faction.FactionId, identity);
			if (escort.Count == 0)
				return string.Empty;
			var vip = LeaderBody(identity);
			var leader = escort.FirstOrDefault(e => e.EscortRank == EscortRank.Leader);
			var sb = new StringBuilder(" Your escort (" + (leader != null ? leader.Name + " leading, " : string.Empty) + escort.Count + "): ");
			for (int i = 0; i < escort.Count; i++)
			{
				var r = escort[i];
				var body = r.CharacterId != 0 ? MyAPIGateway.Entities.GetEntityById(r.CharacterId) as IMyCharacter : null;
				string doing = r.State != CrewState.Deployed ? "on the way" : r.Waiting ? "waiting for you" : r.EscortRank == EscortRank.Leaderless ? "on its own"
					: r.Patrol == EscortPatrol.Close ? "close guard" : r.Patrol == EscortPatrol.Perimeter ? "perimeter"
					: r.IsEscortVehicle ? "crewing " + r.GridName : "joining";
				if (i > 0)
					sb.Append("; ");
				sb.Append(r.Name).Append(" (").Append(doing);
				if (body != null && vip != null)
					sb.Append(", ").Append((int)Vector3D.Distance(body.GetPosition(), vip.GetPosition())).Append(" m");
				sb.Append(')');
			}

			return sb.Append('.').ToString();
		}
	}
}
