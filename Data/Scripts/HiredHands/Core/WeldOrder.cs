namespace HiredHands.Core
{
	/// <summary>A player's order to crew engineers: weld what this projector projects (<see cref="WeldOrders"/>).</summary>
	public sealed class WeldOrder
	{
		public long ProjectorId;

		/// <summary>The player who ticked the order, told when it ends.</summary>
		public long OrderedBy;

		/// <summary>The blueprint projected when the order was given (<see cref="WeldOrders.Blueprint"/>).</summary>
		public string Blueprint = string.Empty;
	}
}
