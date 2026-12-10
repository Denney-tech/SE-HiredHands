namespace HiredHands.Core
{
	/// <summary>An item the game has loaded, as <see cref="KitKinds.Pick"/> weighs it.</summary>
	public class KitCandidate
	{
		public string Id = string.Empty;

		/// <summary>Shipped with the game, not a mod.</summary>
		public bool Vanilla;

		/// <summary>A consumable's effects (null for a bottle).</summary>
		public ItemEffect Effect;

		/// <summary>A bottle's gas ("Oxygen", "Hydrogen"); null for a consumable.</summary>
		public string Gas;

		/// <summary>A bottle's capacity in litres.</summary>
		public double Capacity;

		/// <summary>The item's volume in litres.</summary>
		public double Volume;
	}
}
