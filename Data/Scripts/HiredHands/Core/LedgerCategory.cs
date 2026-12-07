namespace HiredHands.Core
{
	/// <summary>What a ledger amount was for (<see cref="Ledger"/>). Saved by number: append new ones.</summary>
	public enum LedgerCategory
	{
		/// <summary>Crew wages paid from the faction's account.</summary>
		Wages = 0,

		/// <summary>Hire fees (paid by the hiring player).</summary>
		Hiring = 1,

		/// <summary>Deliveries ordered for a base: goods and fees.</summary>
		Orders = 2,

		/// <summary>A broker's purchases at a station.</summary>
		Bought = 3,

		/// <summary>A broker's sales at a station.</summary>
		Sold = 4,

		/// <summary>Contract deposits and rewards.</summary>
		Contracts = 5,
	}
}
