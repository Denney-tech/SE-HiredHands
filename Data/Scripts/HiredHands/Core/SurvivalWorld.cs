namespace HiredHands.Core
{
	/// <summary>The world's survival settings that decide which needs exist (MyObjectBuilder_SessionSettings).</summary>
	public class SurvivalWorld
	{
		public bool Oxygen = true;
		public bool Jetpack = true;
		public double FoodRate = 1;
		public bool Radiation = true;

		/// <summary>Crew live by another mod's needs (Settings Survival/ModNeeds: iSurvival drains them as players).</summary>
		public bool ModNeeds = true;
	}
}
