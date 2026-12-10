namespace HiredHands.Core
{
	/// <summary>
	/// Water Mod (2200451495; its public API on mod channel 50271, mod compatibility 2026-12-09). Water reads as no air
	/// at a head under it (its own oxygen rule, and drowning), and its pressure crushes a body past about 2,940 kPa: a
	/// crew member walks nowhere deeper than <see cref="SafeShare"/> of that.
	/// </summary>
	public static class WaterRules
	{
		/// <summary>The mod-message channel its API arrives on (from its BeforeStart).</summary>
		public const long Channel = 50271;

		/// <summary>The API version this mod is written for.</summary>
		public const int ApiVersion = 22;

		/// <summary>The pressure where it starts crushing a character, in kPa.</summary>
		public const double MaxPressureKPa = 2940;

		/// <summary>How much of that pressure a walk may reach.</summary>
		public const double SafeShare = 0.8;

		/// <summary>Water's density, kg/m3.</summary>
		public const double Density = 1000;

		/// <summary>How far above a walk's goal the head is.</summary>
		public const double HeadMeters = 1.6;

		/// <summary>The pressure <paramref name="depth"/> metres under the surface in <paramref name="gravity"/> m/s2,
		/// as it reckons it (the water's density times gravity times depth), in kPa. A density it doesn't give is
		/// water's.</summary>
		public static double Pressure(double depth, double gravity, double density = Density)
		{
			return depth <= 0 ? 0 : (density > 0 ? density : Density) * gravity * depth / 1000;
		}

		/// <summary>Whether a goal <paramref name="depth"/> metres down is too deep to walk to.</summary>
		public static bool TooDeep(double depth, double gravity, double density = Density)
		{
			return Pressure(depth, gravity, density) > MaxPressureKPa * SafeShare;
		}
	}
}
