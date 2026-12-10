namespace HiredHands.Core
{
	/// <summary>What using one item does in all, each as a share of its stat (the definition's value times time; a
	/// powerkit's BatteryCharge is <see cref="Energy"/>). Radiation below zero lowers it.</summary>
	public class ItemEffect
	{
		public string Id = string.Empty;
		public double Health;
		public double Food;
		public double Radiation;
		public double Energy;
		public double Immunity;

		/// <summary>Food or drink, rather than a medical supply: it feeds, and nothing else it does is
		/// <see cref="KitKinds.Dominance"/> times that (a modded tablet that feeds a little is still a kit).</summary>
		public bool IsFood
		{
			get { return KitKinds.Of(this) == KitItem.Meal; }
		}

		/// <summary>It costs health (raw meat, expired slop, Clang Crunchies, Hardtack).</summary>
		public bool Hurts
		{
			get { return Health < 0; }
		}
	}
}
