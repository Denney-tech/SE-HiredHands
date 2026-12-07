namespace HiredHands.Core
{
	/// <summary>One slice of the command wheel (<see cref="WheelMenu"/>).</summary>
	public class WheelEntry
	{
		public string Label = string.Empty;
		public WheelAction Action;
		public SquadOrder Order;
	}
}
