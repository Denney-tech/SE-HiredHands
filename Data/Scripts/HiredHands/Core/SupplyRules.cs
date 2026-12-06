using System;

namespace HiredHands.Core
{
	/// <summary>
	/// How much a quartermaster brings (user, 2026-11-26). Turrets: below the definition's InventoryFillFactorMin,
	/// filled to its InventoryFillFactorMax. Fixed guns and rocket launchers: below InventoryFillFactorMin, filled to
	/// full. Reactors: below <see cref="ReactorLowMinutes"/> of full-power use, topped up to
	/// <see cref="ReactorFullMinutes"/>. O2/H2 generators: as the conveyor does, by fill factor. Amounts are whole units.
	/// </summary>
	public static class SupplyRules
	{
		/// <summary>With "Use conveyor" on, a block stays low this long before a quartermaster comes: the conveyor may
		/// still fill it.</summary>
		public const double ConveyorGraceSeconds = 10;

		public const double ReactorLowMinutes = 30;

		public const double ReactorFullMinutes = 60;

		/// <summary>A character with fewer magazines than this for a gun gets more.</summary>
		public const int MagazinesLow = 2;

		/// <summary>Magazines per gun a character is topped up to.</summary>
		public const int MagazinesFull = 5;

		/// <summary>Medkits, energy kits and food, each, a player is topped up to.</summary>
		public const int KitsFull = 2;

		/// <summary>Health below this share is low (the plan's InjuredThresholdPercent; Settings.xml takes it over).</summary>
		public const double HealthLow = 0.5;

		/// <summary>Suit energy below this share is low.</summary>
		public const double EnergyLow = 0.25;

		/// <summary>Food below this share is low (worlds where characters need food).</summary>
		public const double FoodLow = 0.25;

		/// <summary>How far outside its grid group's bounds a quartermaster goes to supply a character.</summary>
		public const double PersonRangeMeters = 25;

		/// <summary>How close a quartermaster comes to hand items over.</summary>
		public const double HandOverMeters = 2;

		/// <summary>Magazines to bring for one gun: up to <see cref="MagazinesFull"/> when below
		/// <see cref="MagazinesLow"/>, or whenever the character asked.</summary>
		public static int Magazines(int have, bool requested)
		{
			if (have >= MagazinesFull || (!requested && have >= MagazinesLow))
				return 0;
			return MagazinesFull - have;
		}

		/// <summary>Kits of one kind (medkits, or energy kits) to bring a player: up to <see cref="KitsFull"/> when that
		/// need is low, or whenever the player asked.</summary>
		public static int Kits(bool low, bool requested, int have)
		{
			return (low || requested) && have < KitsFull ? KitsFull - have : 0;
		}

		/// <summary>Medkits a medic carries by tier (Orderly, Nurse, Doctor): 2, 4, 8.</summary>
		public static int MedicKits(int tier)
		{
			return tier <= 0 ? 2 : tier == 1 ? 4 : 8;
		}

		/// <summary>Medkits to bring a medic: what keeps it at its tier's count.</summary>
		public static int MedicTopUp(int tier, int have)
		{
			return System.Math.Max(0, MedicKits(tier) - have);
		}

		/// <summary>Medkits a medic carries: its tier's Carry from Settings.xml, else <see cref="MedicKits(int)"/>.</summary>
		public static int MedicKits(Assignment a)
		{
			return a.Carry > 0 ? a.Carry : MedicKits(a.Tier);
		}

		/// <summary>Medkits to bring a medic: what keeps it at its count.</summary>
		public static int MedicTopUp(Assignment a, int have)
		{
			return System.Math.Max(0, MedicKits(a) - have);
		}

		/// <summary>Jobs per trip for a quartermaster: its tier's Carry from Settings.xml, else <see cref="JobsPerTrip(int)"/>.</summary>
		public static int JobsPerTrip(Assignment a)
		{
			return a.Carry > 0 ? a.Carry : JobsPerTrip(a.Tier);
		}

		/// <summary>Jobs per trip by tier (Clerk, Supply Officer, Logistics Chief): 1, 2, 4.</summary>
		public static int JobsPerTrip(int tier)
		{
			return tier <= 0 ? 1 : tier == 1 ? 2 : 4;
		}

		/// <summary>Whether an inventory filled to <paramref name="fill"/> (0 to 1) needs supply.</summary>
		public static bool IsLow(double fill, double fillMin)
		{
			return fill < fillMin;
		}

		/// <summary>Units of <paramref name="unitVolume"/> that bring the inventory up to <paramref name="fillTarget"/>
		/// of <paramref name="maxVolume"/>, rounded up (the block's own room caps the delivery).</summary>
		public static int UnitsToFill(double currentVolume, double maxVolume, double fillTarget, double unitVolume)
		{
			if (unitVolume <= 0 || maxVolume <= 0)
				return 0;
			double room = (maxVolume * fillTarget) - currentVolume;
			return room <= 0 ? 0 : (int)Math.Ceiling((room / unitVolume) - 1e-9);
		}

		/// <summary>Whether a reactor holding <paramref name="amount"/> of a fuel it burns at <paramref name="perMinute"/>
		/// at full power needs more.</summary>
		public static bool ReactorLow(double amount, double perMinute)
		{
			return perMinute > 0 && amount < ReactorLowMinutes * perMinute;
		}

		/// <summary>Units that top a reactor up to <see cref="ReactorFullMinutes"/> of full-power use.</summary>
		public static int ReactorUnits(double amount, double perMinute)
		{
			double want = (ReactorFullMinutes * perMinute) - amount;
			return perMinute <= 0 || want <= 0 ? 0 : (int)Math.Ceiling(want - 1e-9);
		}
	}
}
