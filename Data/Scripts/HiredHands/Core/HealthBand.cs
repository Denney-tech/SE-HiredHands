namespace HiredHands.Core
{
	/// <summary>
	/// The character models a tier may wear, by their maximum health (the plan's model groups): from Min to Max, Max 0
	/// meaning no upper limit. The bot definition's own models (an empty model name) always fit.
	/// </summary>
	public struct HealthBand
	{
		public int Min;
		public int Max;

		public HealthBand(int min, int max)
		{
			Min = min;
			Max = max;
		}

		public static HealthBand Of(TierSettings tier)
		{
			return tier == null ? new HealthBand(0, 0) : new HealthBand(tier.MinHealth, tier.MaxHealth);
		}

		public bool Fits(int health)
		{
			return health >= Min && (Max == 0 || health <= Max);
		}

		/// <summary>"up to 100 health", "101-150 health", "151 health or more", "any health".</summary>
		public string Describe()
		{
			if (Max == 0)
				return Min <= 0 ? "any health" : Min + " health or more";
			return Min <= 0 ? "up to " + Max + " health" : Min + "-" + Max + " health";
		}
	}
}
