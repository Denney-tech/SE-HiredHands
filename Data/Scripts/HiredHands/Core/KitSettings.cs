using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// What each crew member keeps on them (Settings.xml &lt;Kit&gt;; user 2026-11-28: a small kit, while the quartermaster,
	/// medic and chef keep extras). Bottles and the radiation kit are kept only where those needs apply.
	/// </summary>
	public class KitSettings
	{
		public int Meals = 2;
		public int Medkits = 1;
		public int OxygenBottles = 1;
		public int HydrogenBottles = 1;
		public int Powerkits = 1;
		public int RadiationKits = 1;

		/// <summary>How many of each a supporting role keeps for others, on top of its own kit.</summary>
		public int Extras = 4;

		public void Validate(List<string> warnings)
		{
			var d = new KitSettings();
			Meals = Settings.Range("Kit/Meals", Meals, 0, 20, d.Meals, warnings);
			Medkits = Settings.Range("Kit/Medkits", Medkits, 0, 20, d.Medkits, warnings);
			OxygenBottles = Settings.Range("Kit/OxygenBottles", OxygenBottles, 0, 5, d.OxygenBottles, warnings);
			HydrogenBottles = Settings.Range("Kit/HydrogenBottles", HydrogenBottles, 0, 5, d.HydrogenBottles, warnings);
			Powerkits = Settings.Range("Kit/Powerkits", Powerkits, 0, 20, d.Powerkits, warnings);
			RadiationKits = Settings.Range("Kit/RadiationKits", RadiationKits, 0, 20, d.RadiationKits, warnings);
			Extras = Settings.Range("Kit/Extras", Extras, 0, 20, d.Extras, warnings);
		}
	}
}
