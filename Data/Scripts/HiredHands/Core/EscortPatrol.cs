namespace HiredHands.Core
{
	/// <summary>Which patrol the escort leader put a member in (Phase 7b). Travels to the plugin; only ever append.</summary>
	public enum EscortPatrol
	{
		None = 0,

		/// <summary>Within <see cref="EscortRules.CloseMeters"/> of the VIP, fighting within
		/// <see cref="EscortRules.CloseLeashMeters"/> of them.</summary>
		Close = 1,

		/// <summary>Walking a ring about <see cref="EscortRules.PerimeterMeters"/> out, rushing to threats.</summary>
		Perimeter = 2,

		/// <summary>At the helm of its vehicle: holding a position covering the VIP, patrolling the wide ring
		/// (<see cref="HelmRules.RingMeters"/>) or rushing the threat, as the leader decides (Phase 8).</summary>
		Vehicle = 3,
	}
}
