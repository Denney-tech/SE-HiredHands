namespace HiredHands.Core
{
	/// <summary>
	/// When crew are hurt and how far they are treated (user, 2026-11-26): below <see cref="InjuredBelow"/> of their
	/// health a crew member is injured; a medic gives one medkit at a time until the patient is at the threshold again;
	/// a medical room or survival kit heals to <see cref="HealedAt"/>.
	/// </summary>
	public static class CareRules
	{
		/// <summary>The plan's InjuredThresholdPercent (50); Settings.xml takes it over in Phase 4.</summary>
		public const double InjuredBelow = 0.5;

		/// <summary>A medical room's patient is healed once this full (the room is free, so all the way).</summary>
		public const double HealedAt = 0.99;

		/// <summary>How far a medic goes to a patient: as far as a quartermaster goes to supply one.</summary>
		public const double PatientRangeMeters = SupplyRules.PersonRangeMeters;

		/// <summary>How close a medic comes to treat.</summary>
		public const double TreatMeters = SupplyRules.HandOverMeters;

		/// <summary>The injured threshold an assignment carries (Settings.xml's InjuredThresholdPercent), else
		/// <see cref="InjuredBelow"/>.</summary>
		public static double Threshold(Assignment a)
		{
			return a != null && a.InjuredPercent > 0 && a.InjuredPercent < 100 ? a.InjuredPercent / 100.0 : InjuredBelow;
		}

		public static bool IsInjured(double healthRatio)
		{
			return IsInjured(healthRatio, InjuredBelow);
		}

		public static bool IsInjured(double healthRatio, double threshold)
		{
			return healthRatio < threshold;
		}

		/// <summary>Whether a medic gives another medkit: the patient is still injured and the last one has worked.</summary>
		public static bool NeedsMedkit(double healthRatio, bool underTreatment)
		{
			return NeedsMedkit(healthRatio, underTreatment, InjuredBelow);
		}

		public static bool NeedsMedkit(double healthRatio, bool underTreatment, double threshold)
		{
			return !underTreatment && IsInjured(healthRatio, threshold);
		}

		public static bool IsHealed(double healthRatio)
		{
			return healthRatio >= HealedAt;
		}
	}
}
