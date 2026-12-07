namespace HiredHands.Core
{
	/// <summary>
	/// What the server tells a player who pressed Use on one of their faction's crew members (the quick menu; user,
	/// 2026-12-06): who it is and what the player may do with it now. The server works it out, so the client never
	/// decides what is allowed.
	/// </summary>
	public class CrewContact
	{
		public string CrewId = string.Empty;
		public string Name = string.Empty;

		/// <summary>Tier and role, "Veteran Mercenary".</summary>
		public string Title = string.Empty;

		/// <summary>It is in the player's own squad.</summary>
		public bool InMySquad;

		/// <summary>The player may take it into their squad now (<see cref="Rules.JoinSquadProblem"/> found nothing).</summary>
		public bool CanJoin;

		/// <summary>Its post, for the crew screen's block context; 0 when it has none.</summary>
		public long PostId;
	}
}
