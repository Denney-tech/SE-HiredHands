using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// Which carried item to use (Phase 11, user 2026-11-28): read from each item's effects, never from a list, so
	/// modded food counts. Don't overeat: the meal that covers the most of what is missing without going over it; an
	/// item that hurts only when starving with nothing else and health to spare. One effect at a time is the game's
	/// own rule (it refuses a new item while one works).
	/// </summary>
	public static class Consumables
	{
		/// <summary>How far a meal may go over what is missing and still count as fitting.</summary>
		public const double Slack = 0.05;

		/// <summary>A meal bigger than what is missing is eaten only while at least this share of it is used.</summary>
		public const double MinUse = 0.5;

		/// <summary>
		/// The meal to eat at <paramref name="food"/>: the biggest that fits the room left; else, unless
		/// <paramref name="wholeOnly"/> (the routine's meals), the smallest of which half is used. Items that hurt only
		/// when <paramref name="starving"/>, nothing else is carried, and <paramref name="health"/> stays above
		/// <paramref name="healthThreshold"/>. Null: nothing to eat.
		/// </summary>
		public static ItemEffect Meal(IEnumerable<ItemEffect> items, double food, double health, double healthThreshold, bool starving, bool wholeOnly)
		{
			var safe = new List<ItemEffect>();
			var hurts = new List<ItemEffect>();
			foreach (var i in items)
			{
				if (i == null || !i.IsFood || i.Food <= 0)
					continue; // vanilla hunger: only what fills the Food stat (not iSurvival's water or groups)
				if (i.Hurts)
				{
					if (starving && health + i.Health > healthThreshold)
						hurts.Add(i);
				}
				else
				{
					safe.Add(i);
				}
			}

			var pick = Fit(safe, food, wholeOnly);
			if (pick == null && safe.Count == 0)
				pick = Fit(hurts, food, wholeOnly);
			return pick;
		}

		/// <summary>A meal that also heals (out of a fight, before the medical supplies), while food has room for it:
		/// the one that heals most, the smaller of equals. Null: none.</summary>
		public static ItemEffect HealingMeal(IEnumerable<ItemEffect> items, double food)
		{
			ItemEffect best = null;
			foreach (var i in items)
			{
				if (i == null || !i.IsFood || i.Hurts || i.Health <= 0 || !Fits(i, food))
					continue;
				if (best == null || i.Health > best.Health || (i.Health == best.Health && i.Food < best.Food))
					best = i;
			}

			return best;
		}

		/// <summary>A meal that lowers radiation (modded food; no vanilla food does), while food has room for it.</summary>
		public static ItemEffect RadiationMeal(IEnumerable<ItemEffect> items, double food)
		{
			ItemEffect best = null;
			foreach (var i in items)
			{
				if (i == null || !i.IsFood || i.Hurts || i.Radiation >= 0 || !Fits(i, food))
					continue;
				if (best == null || i.Radiation < best.Radiation || (i.Radiation == best.Radiation && i.Food < best.Food))
					best = i;
			}

			return best;
		}

		/// <summary>The medical supply for a need (not food): the medkit, powerkit or radiation kit that does most.</summary>
		public static ItemEffect Kit(IEnumerable<ItemEffect> items, Need need)
		{
			ItemEffect best = null;
			double bestGain = 0;
			foreach (var i in items)
			{
				if (i == null || i.IsFood)
					continue;
				double gain = Gain(i, need);
				if (gain > bestGain)
				{
					best = i;
					bestGain = gain;
				}
			}

			return best;
		}

		/// <summary>What an item does for a need (positive helps).</summary>
		public static double Gain(ItemEffect i, Need need)
		{
			switch (need)
			{
				case Need.Health: return i.Health;
				case Need.Energy: return i.Energy;
				case Need.Food: return i.Food;
				case Need.Thirst: return i.Water;
				case Need.Diet: return i.Diet;
				case Need.Radiation: return -i.Radiation;
				default: return 0;
			}
		}

		/// <summary>A drink for iSurvival's Water at <paramref name="water"/>: the one that fills most without going over
		/// (within <see cref="Slack"/>), else the smallest. Nothing that hurts. Null: none carried.</summary>
		public static ItemEffect Drink(IEnumerable<ItemEffect> items, double water)
		{
			ItemEffect fits = null, smallest = null;
			foreach (var i in items)
			{
				if (i == null || i.Water <= 0 || i.Hurts)
					continue;
				if (i.Water <= 1 - water + Slack && (fits == null || i.Water > fits.Water))
					fits = i;
				if (smallest == null || i.Water < smallest.Water)
					smallest = i;
			}

			return fits ?? smallest;
		}

		/// <summary>
		/// Food for iSurvival's lowest group (mod compatibility, 2026-12-09): the item that adds most to it, the smaller
		/// overall of equals, nothing that hurts, and nothing at all into a stomach <see cref="SurvivalRules.StomachFull"/>
		/// full. Null: none carried, or no room.
		/// </summary>
		public static ItemEffect DietMeal(IEnumerable<ItemEffect> items, Vitals v)
		{
			if (v == null || v.Diet < 0 || (v.Stomach >= 0 && v.Stomach >= SurvivalRules.StomachFull))
				return null;
			ItemEffect best = null;
			double bestGain = 0;
			foreach (var i in items)
			{
				if (i == null || i.Hurts)
					continue;
				double gain = Lowest(i, v);
				if (gain > bestGain || (gain > 0 && gain == bestGain && i.Diet < best.Diet))
				{
					best = i;
					bestGain = gain;
				}
			}

			return best;
		}

		/// <summary>
		/// The meals a kit takes, best first (mod compatibility, 2026-12-09). With vanilla hunger (<paramref name="food"/>)
		/// the meal its owner eats whole at <paramref name="foodThreshold"/> leads; with iSurvival's thirst and diet, drinks
		/// and food take turns, the biggest first, so the kit holds some of each. Nothing that hurts.
		/// </summary>
		public static List<ItemEffect> KitMeals(IEnumerable<ItemEffect> items, double foodThreshold, bool food, bool thirst, bool diet)
		{
			var safe = new List<ItemEffect>();
			foreach (var i in items)
			{
				if (i != null && !i.Hurts)
					safe.Add(i);
			}

			var result = new List<ItemEffect>();
			if (food)
			{
				var meal = Meal(safe, foodThreshold, 1, 0, false, true);
				if (meal != null)
					result.Add(meal);
			}

			var drinks = new List<ItemEffect>();
			var meals = new List<ItemEffect>();
			foreach (var i in safe)
			{
				if (thirst && i.Water > 0 && i.Water >= i.Diet)
					drinks.Add(i);
				else if (diet && i.Diet > 0)
					meals.Add(i);
			}

			drinks.Sort((x, y) => y.Water.CompareTo(x.Water));
			meals.Sort((x, y) => y.Diet.CompareTo(x.Diet));
			for (int n = 0; n < drinks.Count || n < meals.Count; n++)
			{
				if (n < drinks.Count && !result.Contains(drinks[n]))
					result.Add(drinks[n]);
				if (n < meals.Count && !result.Contains(meals[n]))
					result.Add(meals[n]);
			}

			return result;
		}

		/// <summary>Whether food has room for the whole item (within <see cref="Slack"/>).</summary>
		public static bool Fits(ItemEffect i, double food)
		{
			return i.Food <= 1 - food + Slack;
		}

		private static ItemEffect Fit(List<ItemEffect> items, double food, bool wholeOnly)
		{
			double room = 1 - food;
			ItemEffect biggest = null;
			ItemEffect smallestOver = null;
			foreach (var i in items)
			{
				if (Fits(i, food))
				{
					if (biggest == null || i.Food > biggest.Food || (i.Food == biggest.Food && i.Health > biggest.Health))
						biggest = i;
				}
				else if (!wholeOnly && room >= i.Food * MinUse)
				{
					if (smallestOver == null || i.Food < smallestOver.Food)
						smallestOver = i;
				}
			}

			return biggest ?? smallestOver;
		}

		/// <summary>What an item adds to the body's lowest food group.</summary>
		private static double Lowest(ItemEffect i, Vitals v)
		{
			double low = v.Diet;
			if (v.Carbs == low)
				return i.Carbs;
			if (v.Protein == low)
				return i.Protein;
			if (v.Vitamins == low)
				return i.Vitamins;
			return i.Fats;
		}
	}
}
