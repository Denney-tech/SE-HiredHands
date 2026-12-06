namespace HiredHands.Core
{
	/// <summary>What a character's definition gives it: oxygen use, a hydrogen jetpack, the food and radiation stats,
	/// a battery that drains. A droid without oxygen use or a jetpack never needs either.</summary>
	public class SuitTraits
	{
		public bool UsesOxygen;
		public bool HydrogenJetpack;
		public bool HasFood;
		public bool HasRadiation;
		public bool UnlimitedEnergy;
	}
}
