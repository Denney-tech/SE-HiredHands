using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// Spawns the game refused (mod compatibility, 2026-12-09): the reason as the mod can see it
	/// (<see cref="SpawnRefusal"/>), and the owner told once per crew member and reason when a redeploy fails.
	/// </summary>
	public partial class ServerCore
	{
		/// <summary>Crew ids and reasons the owner has been told of; cleared when the crew member spawns.</summary>
		private readonly HashSet<string> m_refusalTold = new HashSet<string>();

		/// <summary>The tag of another faction whose bots stand on the grid (its squad holds it), or null.</summary>
		private static string OtherCrewOn(IMyCubeGrid grid, IMyFaction faction)
		{
			if (grid == null)
				return null;
			var box = grid.WorldAABB;
			var found = new HashSet<IMyEntity>();
			MyAPIGateway.Entities.GetEntities(found, e => e is IMyCharacter && !e.MarkedForClose && box.Contains(e.GetPosition()) != ContainmentType.Disjoint);
			// Not IMyCharacter.IsBot: a bot from the game's SpawnBot has no NPC identity, so the game calls it a player.
			// A character is a bot unless a human player controls it.
			var humans = new List<IMyPlayer>();
			MyAPIGateway.Players.GetPlayers(humans, p => !p.IsBot);
			foreach (var e in found)
			{
				long id = ((IMyCharacter)e).ControllerInfo != null ? ((IMyCharacter)e).ControllerInfo.ControllingIdentityId : 0;
				if (id == 0 || humans.Exists(p => p.IdentityId == id))
					continue;
				var theirs = MyAPIGateway.Session.Factions.TryGetPlayerFaction(id);
				if (theirs != null && (faction == null || theirs.FactionId != faction.FactionId))
					return theirs.Tag;
			}

			return null;
		}

		/// <summary>Why the game refused to spawn <paramref name="r"/> (for a post, on <paramref name="squadGrid"/>).</summary>
		private string Refusal(CrewRecord r, IMyFaction faction, IMyCubeGrid squadGrid)
		{
			int bots = 0, others = 0;
			var ours = new HashSet<long>();
			foreach (var x in m_roster.All)
			{
				if (x.CharacterId != 0)
					ours.Add(x.CharacterId);
			}

			var found = new HashSet<IMyEntity>();
			MyAPIGateway.Entities.GetEntities(found, e => e is IMyCharacter && ((IMyCharacter)e).IsBot && !e.MarkedForClose);
			foreach (var e in found)
			{
				bots++;
				if (!ours.Contains(e.EntityId))
					others++;
			}

			return SpawnRefusal.Why(r.Name, bots, MyAPIGateway.Session.SessionSettings.TotalBotLimit, others, OtherCrewOn(squadGrid, faction));
		}

		/// <summary>Tells each admin online, once a session, about a mod crew aren't supported under.</summary>
		private void WarnAdmins()
		{
			m_players.Clear();
			MyAPIGateway.Players.GetPlayers(m_players);
			foreach (var p in m_players)
			{
				if (!p.IsBot && p.PromoteLevel >= MyPromoteLevel.Admin && m_warnedAdmins.Add(p.SteamUserId))
					Reply(p.SteamUserId, m_warnAdmins);
			}
		}

		/// <summary>Tells the owner once why a redeploy failed; logs every time.</summary>
		private void TellRefusal(CrewRecord r, string why)
		{
			Log.Info(why);
			// Marked told only once someone heard it: refused with the faction offline, it is news when one logs in.
			if (!m_refusalTold.Contains(r.Id + "|" + why) && NotifyFaction(r.FactionId, why))
				m_refusalTold.Add(r.Id + "|" + why);
		}

		/// <summary>The crew member spawned: a later refusal is news again.</summary>
		private void ForgetRefusals(CrewRecord r)
		{
			m_refusalTold.RemoveWhere(k => k.StartsWith(r.Id + "|", System.StringComparison.Ordinal));
		}
	}
}
