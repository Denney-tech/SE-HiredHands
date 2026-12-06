namespace HiredHands.Core
{
	/// <summary>A crop a farm plot can grow, read from a seed definition (mods' seeds count).</summary>
	public class Crop
	{
		/// <summary>The seed item, as its definition id text.</summary>
		public string Seed = string.Empty;

		/// <summary>The produce item the plant gives, as its definition id text.</summary>
		public string Produce = string.Empty;

		/// <summary>The produce a grown plant gives at full health, before any bonus: the seed's minimum and maximum.</summary>
		public int MinYield = 2;

		public int MaxYield = 4;

		/// <summary>The crop's name: the produce's subtype (<see cref="Farming.CropName"/>).</summary>
		public string Name
		{
			get { return Farming.CropName(Produce); }
		}
	}
}
