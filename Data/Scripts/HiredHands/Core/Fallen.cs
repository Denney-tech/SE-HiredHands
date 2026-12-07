namespace HiredHands.Core
{
	/// <summary>One crew member who was killed (<see cref="Memorial"/>).</summary>
	public class Fallen
	{
		public long FactionId;

		public string Name = string.Empty;

		/// <summary>Tier and role when killed: "Veteran Mercenary".</summary>
		public string Title = string.Empty;

		/// <summary>The routine day of the death.</summary>
		public long Day;

		/// <summary>Where: its grid's name, or empty.</summary>
		public string Place = string.Empty;
	}
}
