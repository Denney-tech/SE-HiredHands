namespace HiredHands.Core
{
	/// <summary>What crew do for one another's needs.</summary>
	public enum Duty
	{
		/// <summary>Treat the injured with medkits (and the irradiated with radiation kits).</summary>
		Treat,

		/// <summary>Bring people what they lack: food, bottles, kits.</summary>
		SupplyPeople,

		/// <summary>Cook meals (Phase 12).</summary>
		Cook,
	}

	/// <summary>
	/// Support roles overlap (user, 2026-11-28): each has a main duty and takes on secondary ones when no specialist
	/// is near or free; specialists focus on their main duty and get the bonus there (double carry of their own
	/// supplies, and the job first). The matrix (README's roles table):
	/// <list type="bullet">
	/// <item>Medic: Treat; keeps extra medkits and radiation kits.</item>
	/// <item>Quartermaster: SupplyPeople; Treat when no medic can (one kit at a time); keeps extras of everything.</item>
	/// <item>Chef: Cook; SupplyPeople with meals only (<see cref="SuppliesOnly"/>); keeps extra meals.</item>
	/// </list>
	/// </summary>
	public static class RoleDuties
	{
		/// <summary>Whether <paramref name="role"/> does <paramref name="duty"/> at all.</summary>
		public static bool Does(CrewRole role, Duty duty)
		{
			return Main(role, duty) || Secondary(role, duty);
		}

		/// <summary>The role's own duty: it takes such jobs first and gets the bonus.</summary>
		public static bool Main(CrewRole role, Duty duty)
		{
			switch (duty)
			{
				case Duty.Treat: return role == CrewRole.Medic;
				case Duty.SupplyPeople: return role == CrewRole.Quartermaster;
				case Duty.Cook: return role == CrewRole.Chef;
				default: return false;
			}
		}

		/// <summary>A duty the role takes when no specialist is near or free.</summary>
		public static bool Secondary(CrewRole role, Duty duty)
		{
			return (duty == Duty.Treat && role == CrewRole.Quartermaster) || (duty == Duty.SupplyPeople && role == CrewRole.Chef);
		}

		/// <summary>Whether a helper of <paramref name="role"/> hands out <paramref name="item"/> on a SupplyPeople job: a
		/// chef only meals, everyone else whatever the job is for.</summary>
		public static bool SuppliesOnly(CrewRole role, KitItem item)
		{
			return role != CrewRole.Chef || item == KitItem.Meal;
		}

		/// <summary>Whether a role keeps extras of an item for others. A medic's medkits are its own restock's
		/// (<see cref="RestocksItself"/>), so the kit counts only its radiation kits.</summary>
		public static bool KeepsExtra(CrewRole role, KitItem item)
		{
			switch (role)
			{
				case CrewRole.Quartermaster: return true;
				case CrewRole.Medic: return item == KitItem.RadiationKit;
				case CrewRole.Chef: return item == KitItem.Meal;
				default: return false;
			}
		}

		/// <summary>Whether the role's own duty restocks the item (the medic's medkits, up to its tier's carry), so the
		/// personal kit leaves it alone: two top-ups of one stock would race over the same store.</summary>
		public static bool RestocksItself(CrewRole role, KitItem item)
		{
			return role == CrewRole.Medic && item == KitItem.Medkit;
		}

		/// <summary>How much more a specialist carries of its own supplies: double.</summary>
		public static int CarryFactor(CrewRole role, Duty duty)
		{
			return Main(role, duty) ? 2 : 1;
		}

		/// <summary>Whether a helper of <paramref name="role"/> takes a job of <paramref name="duty"/> now: a specialist
		/// always; a secondary only when no specialist is free within reach (<paramref name="specialistFree"/>).</summary>
		public static bool Takes(CrewRole role, Duty duty, bool specialistFree)
		{
			return Main(role, duty) || (Secondary(role, duty) && !specialistFree);
		}
	}
}
