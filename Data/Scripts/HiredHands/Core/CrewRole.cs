namespace HiredHands.Core
{
	/// <summary>The jobs a crew member can be hired for. The numbers are stored, so only ever append.</summary>
	public enum CrewRole
	{
		Security = 0,
		Mercenary = 1,
		Engineer = 2,
		Medic = 3,
		Quartermaster = 4,
		Pilot = 5,

		/// <summary>Mines ore with a hand drill near its base, or with a squad (field jobs; user, 2026-11-28).</summary>
		Miner = 6,

		/// <summary>Cooks meals for the crew at a Food Processor or a kitchen and keeps a meal stock (Phase 12).</summary>
		Chef = 7,

		/// <summary>Tends farm plots: harvests, replants and hauls produce, and empties algae farms (Phase 13).</summary>
		Farmer = 8,

		/// <summary>Trades at economy stations for the faction: price tips, buying, selling and contracts within the
		/// authority it is given (Phase 14).</summary>
		Broker = 9,
	}
}
