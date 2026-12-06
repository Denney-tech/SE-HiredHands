namespace HiredHands.Core
{
	/// <summary>What the server saw of a pilot's vehicle this update, for <see cref="HelmRules.Goal"/>.</summary>
	public struct HelmSituation
	{
		/// <summary>A flight order is set (the pilot panel, <c>/hh fly</c>).</summary>
		public bool Flying;

		/// <summary>The pilot is in its leader's squad and at a helm.</summary>
		public bool InSquad;

		/// <summary>The squad leader sits aboard this vehicle.</summary>
		public bool LeaderAboard;

		/// <summary>The squad's order as the pilot acts on it (<see cref="SquadRules.Effective(SquadOrder, SquadOrder, bool)"/>).</summary>
		public SquadOrder Order;

		/// <summary>The pilot crews a vehicle of an escort (<see cref="EscortRank.Vehicle"/>).</summary>
		public bool EscortVehicle;

		/// <summary>The escort has a threat to rush (squad: an Attack target that is up).</summary>
		public bool Threat;

		/// <summary>The VIP moved more than <see cref="HelmRules.VipMovingMeters"/> in the last
		/// <see cref="HelmRules.VipMovingSeconds"/>.</summary>
		public bool VipMoving;
	}
}
