namespace HiredHands.Core
{
	/// <summary>What a posted crew member orders for its base (Phase 14 home duties).</summary>
	public enum OrderKind
	{
		/// <summary>Medkits, powerkits and bottles for the kits of the crew on the base.</summary>
		Kit,

		/// <summary>Meals for the stock, or the one ingredient a chef's recipe lacks.</summary>
		Meals,

		/// <summary>Seeds for empty plots.</summary>
		Seeds,

		/// <summary>The broker's wish list, up to each item's stock.</summary>
		Wish,
	}
}
