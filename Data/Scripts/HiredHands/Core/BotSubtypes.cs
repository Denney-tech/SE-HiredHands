namespace HiredHands.Core
{
	/// <summary>
	/// The mod's crew bot definitions (Data/Bots_HiredHands.sbc, built by tools/botdata/Build-BotData.py). They differ
	/// only in the suits they wear by default: the vanilla NPC suit, or the armoured copies with more health.
	/// </summary>
	public static class BotSubtypes
	{
		public const string Crew = "HH_Crew";
		public const string Armored = "HH_CrewArmored";
		public const string Heavy = "HH_CrewHeavy";

		/// <summary>The one bot every tier spawned before Phase 6.</summary>
		public const string Phase4 = "Mercenary";

		/// <summary>The definition whose default suits fit a tier's health band.</summary>
		public static string ForHealth(int minHealth)
		{
			if (minHealth > 150)
				return Heavy;
			return minHealth > 100 ? Armored : Crew;
		}
	}
}
