namespace HiredHands.Core
{
	/// <summary>
	/// The mod's weapon loadouts (Data/ContainerTypes_HiredHands.sbc, one fixed roll each), named by a tier's
	/// WeaponsContainer.
	/// </summary>
	public static class Loadouts
	{
		/// <summary>A pistol, for the support roles.</summary>
		public const string Sidearm = "HH_Sidearm";

		public const string GuardLight = "HH_GuardLight";
		public const string GuardMedium = "HH_GuardMedium";
		public const string GuardHeavy = "HH_GuardHeavy";
		public const string MercMedium = "HH_MercMedium";
		public const string MercHeavy = "HH_MercHeavy";

		/// <summary>A rifle, a rocket launcher and four rockets.</summary>
		public const string MercElite = "HH_MercElite";

		/// <summary>What a tier carried by default before Phase 6 (the game's random NPC containers).</summary>
		public static string Phase4Default(CrewRole role, int tier)
		{
			string[] list;
			switch (role)
			{
				case CrewRole.Security:
					list = new[] { "NpcCombatWeaponsLight", "NpcCombatWeaponsMedium", "NpcCombatWeaponsHeavy" };
					break;
				case CrewRole.Mercenary:
					list = new[] { "NpcCombatWeaponsMedium", "NpcCombatWeaponsHeavy", "NpcCombatWeaponsHeavy" };
					break;
				default:
					list = new[] { "NpcCombatWeaponsLight", "NpcCombatWeaponsLight", "NpcCombatWeaponsLight" };
					break;
			}

			return tier >= 0 && tier < list.Length ? list[tier] : null;
		}
	}
}
