namespace HiredHands.Core
{
	/// <summary>A crew member's place in an escort (Phase 7b). The numbers are saved and travel to the plugin, so only
	/// ever append.</summary>
	public enum EscortRank
	{
		None = 0,

		/// <summary>Leads the escort: recruits, splits the patrols, calls the rush.</summary>
		Leader = 1,

		/// <summary>In the leader's escort.</summary>
		Member = 2,

		/// <summary>Left over when its leader died and the new one had no room: it keeps guarding the VIP on its own and
		/// is the first taken back when a slot opens (user, 2026-11-27).</summary>
		Leaderless = 3,

		/// <summary>A posted pilot crewing its vehicle (the ship or rover of its helm) for this VIP's escort (Phase 8; user,
		/// 2026-11-27). It belongs to the VIP, not to a leader: outside the leader's members, split and takeover.</summary>
		Vehicle = 4,
	}
}
