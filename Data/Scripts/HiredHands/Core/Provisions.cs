namespace HiredHands.Core
{
	/// <summary>The kinds of thing a crew member's personal kit holds.</summary>
	public enum KitItem
	{
		Meal,
		Medkit,
		OxygenBottle,
		HydrogenBottle,
		Powerkit,
		RadiationKit,
	}

	/// <summary>
	/// The personal kit (Phase 11, user 2026-11-28): every crew member keeps a little of what its needs call for, and
	/// the supporting roles keep extras of their own supplies for others (<see cref="RoleDuties.KeepsExtra"/>). Kits
	/// are topped up from faction stores at the post while idle, or at the leader's vehicle.
	/// </summary>
	public static class Provisions
	{
		public static readonly KitItem[] All =
		{
			KitItem.Meal, KitItem.Medkit, KitItem.OxygenBottle, KitItem.HydrogenBottle, KitItem.Powerkit, KitItem.RadiationKit,
		};

		/// <summary>The need an item serves.</summary>
		public static Need For(KitItem item)
		{
			switch (item)
			{
				case KitItem.Meal: return Need.Food;
				case KitItem.Medkit: return Need.Health;
				case KitItem.OxygenBottle: return Need.Oxygen;
				case KitItem.HydrogenBottle: return Need.Hydrogen;
				case KitItem.Powerkit: return Need.Energy;
				default: return Need.Radiation;
			}
		}

		/// <summary>The needs an item serves: a meal also serves iSurvival's thirst and diet (mod compatibility,
		/// 2026-12-09: its drinks and food are meals).</summary>
		public static Need[] Serves(KitItem item)
		{
			return item == KitItem.Meal ? new[] { Need.Food, Need.Thirst, Need.Diet } : new[] { For(item) };
		}

		/// <summary>Whether a body keeps any of an item at all: one of the needs it serves applies.</summary>
		public static bool Applies(KitItem item, SurvivalWorld world, SuitTraits suit)
		{
			foreach (var n in Serves(item))
			{
				if (SurvivalRules.Applies(n, world, suit))
					return true;
			}

			return false;
		}

		/// <summary>How many of <paramref name="item"/> a crew member of <paramref name="role"/> keeps: none when its
		/// need doesn't apply to it (<paramref name="applies"/>), else the kit's count plus the role's extras.</summary>
		public static int Wanted(KitItem item, KitSettings kit, CrewRole role, bool applies)
		{
			if (!applies || kit == null || RoleDuties.RestocksItself(role, item))
				return 0;
			int own;
			switch (item)
			{
				case KitItem.Meal: own = kit.Meals; break;
				case KitItem.Medkit: own = kit.Medkits; break;
				case KitItem.OxygenBottle: own = kit.OxygenBottles; break;
				case KitItem.HydrogenBottle: own = kit.HydrogenBottles; break;
				case KitItem.Powerkit: own = kit.Powerkits; break;
				default: own = kit.RadiationKits; break;
			}

			return own + (RoleDuties.KeepsExtra(role, item) ? kit.Extras : 0);
		}

		/// <summary>How many to take from stores: what is missing, no more than <paramref name="fits"/>.</summary>
		public static int TopUp(int wanted, int have, int fits)
		{
			int missing = wanted - have;
			if (missing <= 0 || fits <= 0)
				return 0;
			return missing < fits ? missing : fits;
		}
	}
}
