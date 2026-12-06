namespace HiredHands.Core
{
	/// <summary>What the server saw of one crew member's world this pass. Filled by the game layer.</summary>
	public struct Observation
	{
		public bool FactionExists;

		/// <summary>The record's current identity still exists in the session.</summary>
		public bool IdentityExists;

		/// <summary>The record's current identity is a member of the record's faction.</summary>
		public bool IdentityIsMember;

		/// <summary>The bot's character exists and is alive (Deployed only).</summary>
		public bool BodyAlive;

		/// <summary>The bot's character died since the last pass.</summary>
		public bool BodyDied;

		public bool RecallRequested;

		/// <summary>The post's grid exists.</summary>
		public bool GridExists;

		/// <summary>The post block still exists and belongs to the record's faction. Damage doesn't count: crew can
		/// still go and repair it.</summary>
		public bool PostUsable;

		/// <summary>The record has a bed whose block is gone or no longer the faction's.</summary>
		public bool BedGone;

		/// <summary>A human player of any faction is within redeploy range of the post (the same players whose
		/// distance keeps the game's fauna cleanup from removing bots).</summary>
		public bool PlayerNear;

		/// <summary>A squad member's leader is still a member of its faction (its identity exists).</summary>
		public bool LeaderInFaction;

		/// <summary>A squad member's leader is online with a live body, and (for a deployed member) within
		/// <see cref="SquadRules.WaitMeters"/> of it.</summary>
		public bool LeaderPresent;

		/// <summary>A working faction medical room or survival kit is within <see cref="SquadRules.JoinMeters"/> of a
		/// squad member's leader: where the member appears.</summary>
		public bool SpawnNearLeader;

		/// <summary>The record changed moments ago, so faction membership may still be on its way; skip
		/// membership checks this pass.</summary>
		public bool InGrace;
	}
}
