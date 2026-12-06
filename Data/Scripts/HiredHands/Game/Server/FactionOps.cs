using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace HiredHands.Game.Server
{
	/// <summary>Faction membership and identity lookups, all on the server.</summary>
	public class FactionOps
	{
		private readonly List<IMyIdentity> m_identities = new List<IMyIdentity>();
		private readonly Dictionary<long, string> m_names = new Dictionary<long, string>();

		public static bool IsMember(IMyFaction faction, long identityId)
		{
			return faction != null && identityId != 0 && faction.Members.ContainsKey(identityId);
		}

		public static bool IsLeader(IMyFaction faction, long identityId)
		{
			return faction != null && (faction.IsLeader(identityId) || faction.IsFounder(identityId));
		}

		/// <summary>A faction made by players (not an NPC economy, pirate or mod faction).</summary>
		public static bool IsPlayerFaction(IMyFaction faction)
		{
			return faction != null && !faction.IsEveryoneNpc() &&
				   (faction.FactionType == VRage.Game.MyFactionTypes.PlayerMade || faction.FactionType == VRage.Game.MyFactionTypes.None);
		}

		/// <summary>Removes a member, unless it is the last one (the game would dissolve the faction).</summary>
		public static bool Kick(IMyFaction faction, long identityId)
		{
			if (!IsMember(faction, identityId) || faction.Members.Count <= 1)
				return false;
			MyAPIGateway.Session.Factions.KickMember(faction.FactionId, identityId);
			return true;
		}

		/// <summary>Re-reads every identity's name. Called once per reconcile pass.</summary>
		public void RefreshIdentities()
		{
			m_identities.Clear();
			m_names.Clear();
			MyAPIGateway.Players.GetAllIdentites(m_identities);
			foreach (var i in m_identities)
				m_names[i.IdentityId] = i.DisplayName ?? string.Empty;
		}

		public bool IdentityExists(long identityId)
		{
			return identityId != 0 && m_names.ContainsKey(identityId);
		}

		/// <summary>
		/// Returns the faction member that stands for <paramref name="name"/> while it has no body, creating it with
		/// the game's "add NPC to faction" when there is none. An existing member of that name that no crew member
		/// claims is adopted first, so a creation whose answer arrived late never leaves a duplicate. 0 when the
		/// game has not produced the member yet; the next reconcile pass asks again.
		/// </summary>
		public long EnsurePlaceholder(IMyFaction faction, string name, Roster roster)
		{
			long found = FindUnclaimedMember(faction, name, roster);
			if (found != 0)
				return found;
			MyAPIGateway.Session.Factions.AddNewNPCToFaction(faction.FactionId, name);
			RefreshIdentities();
			return FindUnclaimedMember(faction, name, roster);
		}

		private long FindUnclaimedMember(IMyFaction faction, string name, Roster roster)
		{
			foreach (var member in faction.Members)
			{
				long id = member.Key;
				string memberName;
				if (m_names.TryGetValue(id, out memberName) && memberName == name && roster.FindByIdentity(id) == null &&
					MyAPIGateway.Players.TryGetSteamId(id) == 0)
					return id;
			}

			return 0;
		}
	}
}
