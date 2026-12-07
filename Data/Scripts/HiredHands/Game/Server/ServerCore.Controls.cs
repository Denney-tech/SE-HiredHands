using HiredHands.Core;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRageMath;

namespace HiredHands.Game.Server
{
	/// <summary>The server's half of the controls on Rich HUD (user, 2026-12-06): the quick menu a player gets by
	/// pressing Use on a crew member, and the deal prompts players answer by clicking.</summary>
	public partial class ServerCore
	{
		/// <summary>The crew member's deal closed: every online member of its faction drops the prompt if shown.</summary>
		private static void SendDealClosed(CrewRecord r, string kind = "", long proposal = 0)
		{
			var faction = MyAPIGateway.Session.Factions.TryGetFactionById(r.FactionId);
			if (faction == null)
				return;
			string encoded = MessageCodec.EncodeDealClosed(r.Id, kind, proposal);
			foreach (long member in faction.Members.Keys)
			{
				ulong steamId = MyAPIGateway.Players.TryGetSteamId(member);
				if (steamId != 0)
					Net.SendToClient(steamId, encoded);
			}
		}

		/// <summary>
		/// Use on a character: if it is a crew member of the sender's faction within reach of the sender, tells the
		/// sender what the quick menu offers (<see cref="QuickMenu"/>). Anything else gets no answer, so Use on other
		/// characters stays silent as in vanilla.
		/// </summary>
		private void HandleInteract(ulong sender, IMyFaction faction, bool mayManage, long identity, long characterId)
		{
			var r = characterId != 0 ? m_roster.FindByCharacter(characterId) : null;
			if (r == null || r.FactionId != faction.FactionId)
				return;
			var body = MyAPIGateway.Entities.GetEntityById(characterId) as IMyCharacter;
			var me = LeaderBody(identity);
			if (body == null || body.IsDead || me == null || Vector3D.Distance(body.GetPosition(), me.GetPosition()) > QuickMenu.ReachMeters)
				return;

			bool mine = r.InSquad && r.LeaderIdentityId == identity;
			bool canJoin = false;
			if (!mine)
			{
				string other = r.InGroup && r.GroupLeaderIdentityId != identity ? IdentityName(r.GroupLeaderIdentityId) : null;
				canJoin = Rules.JoinSquadProblem(r, faction.FactionId, mayManage, identity, other, SquadOf(faction.FactionId, identity).Count, m_settings.MaxSquadSize) == null;
			}

			var contact = new CrewContact
			{
				CrewId = r.Id,
				Name = r.Name,
				Title = m_settings.Tier(r.Role, r.Tier).Name + " " + CrewRoles.DisplayName(r.Role),
				InMySquad = mine,
				CanJoin = canJoin,
				PostId = r.PostId,
			};
			if (sender != 0)
				Net.SendToClient(sender, MessageCodec.EncodeContact(contact));
		}

		/// <summary>A crew member proposed a deal: the prompt goes to whoever may answer it, its squad's leader, or for
		/// crew at a base the faction members who manage crew (any of them may answer; user, 2026-12-06).</summary>
		private void SendDealPrompt(CrewRecord r, string text, string kind = "", long proposal = 0)
		{
			string encoded = MessageCodec.EncodeDeal(r.Id, r.Name, text, kind, proposal);
			if (r.InGroup)
			{
				ulong leader = MyAPIGateway.Players.TryGetSteamId(r.GroupLeaderIdentityId);
				if (leader != 0)
					Net.SendToClient(leader, encoded);
				return;
			}

			var faction = MyAPIGateway.Session.Factions.TryGetFactionById(r.FactionId);
			if (faction == null)
				return;
			foreach (long member in faction.Members.Keys)
			{
				if (m_settings.ManageLeadersOnly && !FactionOps.IsLeader(faction, member))
					continue;
				ulong steamId = MyAPIGateway.Players.TryGetSteamId(member);
				if (steamId != 0)
					Net.SendToClient(steamId, encoded);
			}
		}
	}
}
