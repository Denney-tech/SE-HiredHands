using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// What a chef cooks (Phase 12; user, 2026-12-03). The menu: the best meals the stores allow for the crew it feeds,
	/// the ones they eat whole by the rules they eat by (<see cref="Consumables"/>), unless its own recipe is set. A
	/// Cook and a Chef cook the best meal they can make now; a Head Chef plans the menu, cooking what gets the most meal
	/// value out of the stores. The stock: <see cref="MealsPerCrew"/> per crew member fed. At a kitchen the chef is the
	/// processor and cooks at its tier's speed.
	/// </summary>
	public static class Cooking
	{
		/// <summary>Meals kept per crew member on the chef's grid group, by default (Settings.MealsPerCrew).</summary>
		public const int MealsPerCrew = 4;

		/// <summary>The most runs a Head Chef's plan looks ahead.</summary>
		public const int MaxPlanRuns = 200;

		/// <summary>A meal that crew can't eat whole at the food threshold counts this much of its value: they eat it
		/// only when hungrier, and may waste some.</summary>
		public const double PartValue = 0.5;

		/// <summary>The prefix vanilla meal packs carry in their subtype.</summary>
		private const string PackPrefix = "MealPack_";

		/// <summary>What one meal is worth: what it feeds (<see cref="ItemEffect.Feeds"/>: Food, and iSurvival's water
		/// and food groups) and heals; nothing for one that hurts or isn't food.</summary>
		public static double Value(ItemEffect meal)
		{
			if (meal == null || !meal.IsFood || meal.Hurts)
				return 0;
			return meal.Feeds + Math.Max(0, meal.Health);
		}

		/// <summary>Whether crew eat the meal whole at the food threshold: the routine's rule.</summary>
		public static bool EatenWhole(ItemEffect meal, double foodThreshold)
		{
			return meal != null && Consumables.Fits(meal, foodThreshold);
		}

		/// <summary>What one run is worth to the crew: its meals' value, part of it for meals too big to eat whole.</summary>
		public static double RunValue(Recipe r, double foodThreshold)
		{
			if (r == null || r.Amount <= 0)
				return 0;
			double v = Value(r.Meal) * r.Amount;
			return EatenWhole(r.Meal, foodThreshold) ? v : v * PartValue;
		}

		/// <summary>Whether the recipe makes a meal worth cooking.</summary>
		public static bool IsMeal(Recipe r)
		{
			return r != null && r.Amount > 0 && r.Inputs != null && r.Inputs.Count > 0 && Value(r.Meal) > 0;
		}

		/// <summary>How many runs the stores allow.</summary>
		public static int Runs(Recipe r, Dictionary<string, int> stores)
		{
			if (!IsMeal(r) || stores == null)
				return 0;
			int runs = int.MaxValue;
			foreach (var kv in r.Inputs)
			{
				if (kv.Value <= 0)
					continue;
				int have;
				stores.TryGetValue(kv.Key, out have);
				runs = Math.Min(runs, have / kv.Value);
			}

			return runs == int.MaxValue ? 0 : runs;
		}

		/// <summary>
		/// The recipe to cook next, or null with nothing to cook. With <paramref name="own"/> set (the chef's recipe),
		/// only that one. Otherwise a planner picks the run after which the rest of the stores still cook the most
		/// value; any other chef the best run it can make now (meals eaten whole first, then the most value; ties: the
		/// fewest ingredients, then the id).
		/// </summary>
		public static Recipe Pick(IList<Recipe> recipes, Dictionary<string, int> stores, double foodThreshold, string own, bool plansMenu)
		{
			if (recipes == null || stores == null)
				return null;
			if (!string.IsNullOrEmpty(own))
			{
				foreach (var r in recipes)
				{
					if (Matches(r, own) && Runs(r, stores) > 0)
						return r;
				}

				return null;
			}

			if (!plansMenu)
				return Best(recipes, stores, foodThreshold);

			Recipe pick = null;
			double pickTotal = 0;
			foreach (var r in recipes)
			{
				if (Runs(r, stores) <= 0)
					continue;
				var left = new Dictionary<string, int>(stores);
				Take(r, left);
				double total = RunValue(r, foodThreshold) + Greedy(recipes, left, foodThreshold, MaxPlanRuns - 1);
				if (pick == null || total > pickTotal + 1e-9 || (Math.Abs(total - pickTotal) <= 1e-9 && Better(r, pick, foodThreshold)))
				{
					pick = r;
					pickTotal = total;
				}
			}

			return pick;
		}

		/// <summary>The meal value the stores cook to when each run is the best one left, up to <paramref name="maxRuns"/>.</summary>
		public static double Greedy(IList<Recipe> recipes, Dictionary<string, int> stores, double foodThreshold, int maxRuns)
		{
			double total = 0;
			for (int i = 0; i < maxRuns; i++)
			{
				var r = Best(recipes, stores, foodThreshold);
				if (r == null)
					break;
				Take(r, stores);
				total += RunValue(r, foodThreshold);
			}

			return total;
		}

		/// <summary>Meals the stock still lacks: <paramref name="mealsPerCrew"/> for each crew member fed (at least the
		/// chef), less those stored and those already queued.</summary>
		public static int StockShort(int mealsPerCrew, int crewFed, int stored, int queued)
		{
			return Math.Max(0, (mealsPerCrew * Math.Max(1, crewFed)) - Math.Max(0, stored) - Math.Max(0, queued));
		}

		/// <summary>Runs that make at least <paramref name="meals"/> meals.</summary>
		public static int RunsFor(int meals, Recipe r)
		{
			if (meals <= 0 || r == null || r.Amount <= 0)
				return 0;
			return (meals + r.Amount - 1) / r.Amount;
		}

		/// <summary>How long a chef at <paramref name="speedPercent"/> of a Food Processor's speed takes over a run.</summary>
		public static double CookSeconds(Recipe r, int speedPercent)
		{
			double seconds = r == null ? 0 : Math.Max(0, r.Seconds);
			return Math.Max(0.5, seconds * 100.0 / Math.Max(10, speedPercent));
		}

		/// <summary>A meal's short name from its item id text or subtype: the subtype without the meal pack prefix.</summary>
		public static string MealName(string itemId)
		{
			if (string.IsNullOrEmpty(itemId))
				return string.Empty;
			int slash = itemId.LastIndexOf('/');
			string subtype = slash >= 0 ? itemId.Substring(slash + 1) : itemId;
			return subtype.StartsWith(PackPrefix, StringComparison.OrdinalIgnoreCase) ? subtype.Substring(PackPrefix.Length) : subtype;
		}

		/// <summary>Whether <paramref name="name"/> names the recipe's meal (its short name or subtype).</summary>
		public static bool Matches(Recipe r, string name)
		{
			if (r == null || r.Meal == null || string.IsNullOrEmpty(name))
				return false;
			string n = name.Trim();
			if (string.Equals(r.Name, n, StringComparison.OrdinalIgnoreCase))
				return true;
			int slash = r.Meal.Id.LastIndexOf('/');
			return string.Equals(slash >= 0 ? r.Meal.Id.Substring(slash + 1) : r.Meal.Id, n, StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>
		/// A meal named in <c>/hh cook &lt;meal&gt;</c>: a known meal's name as listed, case and spaces aside; empty for
		/// "menu" or nothing (back to the menu); null when unknown.
		/// </summary>
		public static string ParseMeal(string text, IEnumerable<string> known)
		{
			if (text == null)
				return null;
			string t = text.Trim();
			if (t.Length == 0 || string.Equals(t, "menu", StringComparison.OrdinalIgnoreCase))
				return string.Empty;
			string squeezed = t.Replace(" ", string.Empty);
			foreach (var meal in known)
			{
				if (string.Equals(meal, t, StringComparison.OrdinalIgnoreCase)
					|| string.Equals(meal.Replace(" ", string.Empty), squeezed, StringComparison.OrdinalIgnoreCase))
					return meal;
			}

			return null;
		}

		/// <summary>The next meal on the crew screen's picker after <paramref name="current"/>; empty (the menu) after
		/// the last.</summary>
		public static string NextMeal(string current, IList<string> known)
		{
			return FieldRules.NextOre(current, known);
		}

		/// <summary><c>/hh cook</c> aimed at a grid: the faction's chefs posted on that grid group
		/// (<paramref name="gridIds"/>), on duty or on standby, not out with a squad or an escort.</summary>
		public static List<CrewRecord> PostedChefs(IEnumerable<CrewRecord> roster, long factionId, ICollection<long> gridIds)
		{
			var list = new List<CrewRecord>();
			if (roster == null || gridIds == null || gridIds.Count == 0)
				return list;
			foreach (var r in roster)
			{
				if (r.FactionId == factionId && r.Role == CrewRole.Chef && r.State != CrewState.Reserve && !r.InGroup && r.GridId != 0 && gridIds.Contains(r.GridId))
					list.Add(r);
			}

			return list;
		}

		private static Recipe Best(IList<Recipe> recipes, Dictionary<string, int> stores, double foodThreshold)
		{
			Recipe best = null;
			foreach (var r in recipes)
			{
				if (Runs(r, stores) > 0 && (best == null || Better(r, best, foodThreshold)))
					best = r;
			}

			return best;
		}

		/// <summary>Meals eaten whole first, then the run's value, the fewest ingredients, the id.</summary>
		private static bool Better(Recipe a, Recipe b, double foodThreshold)
		{
			bool wa = EatenWhole(a.Meal, foodThreshold);
			if (wa != EatenWhole(b.Meal, foodThreshold))
				return wa;
			double va = RunValue(a, foodThreshold);
			double vb = RunValue(b, foodThreshold);
			if (Math.Abs(va - vb) > 1e-9)
				return va > vb;
			int ia = InputCount(a);
			int ib = InputCount(b);
			if (ia != ib)
				return ia < ib;
			return string.CompareOrdinal(a.Id, b.Id) < 0;
		}

		private static int InputCount(Recipe r)
		{
			int n = 0;
			foreach (var kv in r.Inputs)
				n += Math.Max(0, kv.Value);
			return n;
		}

		private static void Take(Recipe r, Dictionary<string, int> stores)
		{
			foreach (var kv in r.Inputs)
			{
				int have;
				stores.TryGetValue(kv.Key, out have);
				stores[kv.Key] = have - kv.Value;
			}
		}
	}
}
