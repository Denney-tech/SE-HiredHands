namespace HiredHands.Core
{
	/// <summary>A deal worth telling the leader about: a price here, and for a cross-station one the price elsewhere.</summary>
	public class Tip
	{
		public StorePrice Here;

		/// <summary>The other side of a cross-station deal, or null for one against cost.</summary>
		public StorePrice There;

		/// <summary>What the deal is worth: the share under or over cost, or the gap between the two stations.</summary>
		public double Margin;
	}
}
