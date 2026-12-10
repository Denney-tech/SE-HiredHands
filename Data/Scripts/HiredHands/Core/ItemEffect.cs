namespace HiredHands.Core
{
	/// <summary>What using one item does in all, each as a share of its stat (the definition's value times time; a
	/// powerkit's BatteryCharge is <see cref="Energy"/>). Radiation below zero lowers it.</summary>
	public class ItemEffect
	{
		/// <summary>How many of iSurvival's diet shares make one share of a vanilla Food bar: a whole vanilla bar is 130
		/// of the 400 points its food groups hold (its POINTS_PER_FOOD), so its foods classify as they did before.</summary>
		public const double DietScale = 400.0 / 130.0;

		public string Id = string.Empty;
		public double Health;
		public double Food;
		public double Radiation;
		public double Energy;
		public double Immunity;

		/// <summary>iSurvival's effects (mod compatibility, 2026-12-09): Water, and its four food groups (EatCarbs and
		/// the like), each as a share of its bar.</summary>
		public double Water;
		public double Carbs;
		public double Protein;
		public double Vitamins;
		public double Fats;

		/// <summary>All four food groups together.</summary>
		public double Diet
		{
			get { return Carbs + Protein + Vitamins + Fats; }
		}

		/// <summary>How much it feeds, as vanilla food: Food, Water, and iSurvival's groups scaled back
		/// (<see cref="DietScale"/>).</summary>
		public double Feeds
		{
			get { return Food + Water + (Diet * DietScale); }
		}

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
