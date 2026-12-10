namespace HiredHands.Core
{
	/// <summary>What a character's definition gives it: oxygen use, a hydrogen jetpack, the food and radiation stats,
	/// a battery that drains. A droid without oxygen use or a jetpack never needs either.</summary>
	public class SuitTraits
	{
		public bool UsesOxygen;
		public bool HydrogenJetpack;

		/// <summary>The gas the jetpack burns (<see cref="Need.Hydrogen"/> is that fuel): hydrogen, unless another mod's
		/// suit names another gas; its bottles are the fuel bottles (<see cref="KitKinds.Gas"/>).</summary>
		public string FuelGas = KitKinds.Hydrogen;
		public bool HasFood;
		public bool HasRadiation;
		public bool UnlimitedEnergy;

		/// <summary>No helmet: the body breathes the air around it (<see cref="Need.Air"/>), and its suit's oxygen
		/// tank is never used.</summary>
		public bool Breathes;

		/// <summary>iSurvival's stats on the body (mod compatibility): Water, Fatigue, and the four food groups.</summary>
		public bool HasWater;
		public bool HasFatigue;
		public bool HasDiet;
	}
}
