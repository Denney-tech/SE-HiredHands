namespace HiredHands.Core
{
	/// <summary>One price at a station's store: an offer (the station sells) or an order (it buys).</summary>
	public class StorePrice
	{
		public string Item = string.Empty;

		public string Name = string.Empty;

		public bool Offer;

		public int Price;

		/// <summary>The item's cost: the economy's minimal price, which store prices drift around.</summary>
		public int Cost;

		public int Amount;

		public string Station = string.Empty;
	}
}
