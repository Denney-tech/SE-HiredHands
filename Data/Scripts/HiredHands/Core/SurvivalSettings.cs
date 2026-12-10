using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// When crew see to their needs (Settings.xml &lt;Survival&gt;; user 2026-11-28: player-like defaults). Each is a share
	/// of the stat: below it (above it, for radiation) the need is low; below half of it, critical. Health uses
	/// Settings' InjuredThresholdPercent.
	/// </summary>
	public class SurvivalSettings
	{
		public int EnergyPercent = 25;
		public int OxygenPercent = 25;
		public int HydrogenPercent = 25;
		public int FoodPercent = 30;
		public int RadiationPercent = 40;

		/// <summary>Air a helmetless crew member wants around it (Phase 16, user 2026-12-07); the game hurts below
		/// 50%.</summary>
		public int AirPercent = 60;

		/// <summary>Crew live by iSurvival's needs as players do (mod compatibility, user 2026-12-09: on by default): the
		/// mod lists them on its NEEDS channel, and crew drink, eat for their lowest food group, and sleep.</summary>
		public bool ModNeeds = true;

		/// <summary>iSurvival's Water, Fatigue and lowest food group, as shares.</summary>
		public int ThirstPercent = 30;
		public int RestPercent = 25;
		public int DietPercent = 30;

		public void Validate(List<string> warnings)
		{
			var d = new SurvivalSettings();
			EnergyPercent = Settings.Range("Survival/EnergyPercent", EnergyPercent, 1, 99, d.EnergyPercent, warnings);
			OxygenPercent = Settings.Range("Survival/OxygenPercent", OxygenPercent, 1, 99, d.OxygenPercent, warnings);
			HydrogenPercent = Settings.Range("Survival/HydrogenPercent", HydrogenPercent, 1, 99, d.HydrogenPercent, warnings);
			FoodPercent = Settings.Range("Survival/FoodPercent", FoodPercent, 1, 99, d.FoodPercent, warnings);
			RadiationPercent = Settings.Range("Survival/RadiationPercent", RadiationPercent, 1, 99, d.RadiationPercent, warnings);
			AirPercent = Settings.Range("Survival/AirPercent", AirPercent, 1, 99, d.AirPercent, warnings);
			ThirstPercent = Settings.Range("Survival/ThirstPercent", ThirstPercent, 1, 99, d.ThirstPercent, warnings);
			RestPercent = Settings.Range("Survival/RestPercent", RestPercent, 1, 99, d.RestPercent, warnings);
			DietPercent = Settings.Range("Survival/DietPercent", DietPercent, 1, 99, d.DietPercent, warnings);
		}
	}
}
