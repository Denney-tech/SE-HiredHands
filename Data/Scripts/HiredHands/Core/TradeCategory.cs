namespace HiredHands.Core
{
	/// <summary>What a broker may do, each under its own <see cref="AuthorityLevel"/> (user, 2026-12-06). Stored as numbers:
	/// only ever append.</summary>
	public enum TradeCategory
	{
		Buying = 0,
		Selling = 1,
		Deliveries = 2,
		Acquisitions = 3,
		ShipHauling = 4,
		Combat = 5,
		Escort = 6,
		Find = 7,
		Repair = 8,
		Salvage = 9,
	}
}
