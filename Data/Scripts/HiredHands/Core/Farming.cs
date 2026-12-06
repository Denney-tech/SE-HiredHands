using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// What a farmer plants and tends (Phase 13; user, 2026-12-03 and 2026-12-05). Crops are balanced for the meals the
	/// chef can cook: the crop whose produce, stored and growing, covers the least of what the meal recipes call for,
	/// unless the farmer's own crop is set. Each farmer claims the nearest plots up to its tier's count. The crops it
	/// tends grow faster and give more than a player's; the Agronomist also makes seeds from produce, keeping some back
	/// for the chef.
	/// </summary>
	public static class Farming
	{
		/// <summary>Produce of each crop that seed-making leaves in the stores for the chef.</summary>
		public const int ProduceKept = 2;

		/// <summary>What the meal recipes call for, per ingredient id: one run of each.</summary>
		public static Dictionary<string, int> Demand(IEnumerable<Recipe> recipes)
		{
			var demand = new Dictionary<string, int>();
			if (recipes == null)
				return demand;
			foreach (var r in recipes)
			{
				if (!Cooking.IsMeal(r))
					continue;
				foreach (var kv in r.Inputs)
				{
					int n;
					demand.TryGetValue(kv.Key, out n);
					demand[kv.Key] = n + Math.Max(0, kv.Value);
				}
			}

			return demand;
		}

		/// <summary>What a plant of the crop is expected to give: the middle of the game's roll, plus the bonus.</summary>
		public static int ExpectedYield(Crop c, int bonus)
		{
			return c == null ? 0 : ((c.MinYield + c.MaxYield) / 2) + Math.Max(0, bonus);
		}

		/// <summary>
		/// The crop to plant next, or null when no seed is to hand (<paramref name="stocks"/> counts seeds and produce by
		/// id: the stores and what the farmer carries). With <paramref name="own"/> set, only that crop. Otherwise the
		/// crop with the least produce, stored plus <paramref name="growing"/>, for what the recipes call for of it; a crop
		/// no recipe uses comes last; ties go to the one the recipes call for most, then the most seeds, then the name.
		/// </summary>
		public static Crop PickCrop(IList<Crop> crops, Dictionary<string, int> demand, Dictionary<string, int> stocks, Dictionary<string, int> growing, string own, int seedsPerPlot)
		{
			if (crops == null || stocks == null)
				return null;
			Crop best = null;
			double bestCover = 0;
			int bestWanted = 0;
			int bestSeeds = 0;
			foreach (var c in crops)
			{
				int seeds = Count(stocks, c.Seed);
				if (seeds < Math.Max(1, seedsPerPlot))
					continue;
				if (!string.IsNullOrEmpty(own))
				{
					if (Matches(c, own))
						return c;
					continue;
				}

				int wanted = Count(demand, c.Produce);
				double cover = wanted <= 0 ? double.MaxValue : (Count(stocks, c.Produce) + Count(growing, c.Produce)) / (double)wanted;
				bool tie = best != null && Math.Abs(cover - bestCover) <= 1e-9;
				if (best == null || cover < bestCover - 1e-9
					|| (tie && (wanted > bestWanted || (wanted == bestWanted && (seeds > bestSeeds || (seeds == bestSeeds && string.CompareOrdinal(c.Name, best.Name) < 0))))))
				{
					best = c;
					bestCover = cover;
					bestWanted = wanted;
					bestSeeds = seeds;
				}
			}

			return best;
		}

		/// <summary>
		/// Seeds an Agronomist queues for a crop: what its empty plots lack, less the seeds stored and queued, and no
		/// more than the produce above <see cref="ProduceKept"/> (one produce makes one seed).
		/// </summary>
		public static int SeedsToMake(int emptyPlots, int seedsPerPlot, int seedsStored, int seedsQueued, int produceStored)
		{
			int lacking = (Math.Max(0, emptyPlots) * Math.Max(1, seedsPerPlot)) - Math.Max(0, seedsStored) - Math.Max(0, seedsQueued);
			return Math.Max(0, Math.Min(lacking, produceStored - ProduceKept));
		}

		/// <summary>
		/// The plots a farmer tends: of <paramref name="plotsByDistance"/> (nearest its post first), the first
		/// <paramref name="max"/> that no other farmer holds.
		/// </summary>
		public static List<long> Claim(IList<long> plotsByDistance, ICollection<long> heldByOthers, int max)
		{
			var claimed = new List<long>();
			if (plotsByDistance == null)
				return claimed;
			foreach (long id in plotsByDistance)
			{
				if (claimed.Count >= max)
					break;
				if (heldByOthers == null || !heldByOthers.Contains(id))
					claimed.Add(id);
			}

			return claimed;
		}

		/// <summary>How many more frames of growth a tended plant gets over <paramref name="frames"/> of the game's: the
		/// share of its pace above 100%.</summary>
		public static float ExtraGrowthFrames(int growthPercent, float frames)
		{
			return Math.Max(0, growthPercent - 100) * frames / 100f;
		}

		/// <summary>
		/// Whether a farmer leaves a grown plant to heal before harvesting it (user, 2026-12-06): the game gives its
		/// full 2-4 roll only at full health, else its minimum. Only while the plant is healing (watered, and no extreme
		/// heat or cold), so a plot that won't heal isn't held up.
		/// </summary>
		public static bool WaitToHeal(bool grown, bool alive, float health, bool healing)
		{
			return grown && alive && health < 100f && healing;
		}

		/// <summary>What a harvest gives: the game's amount, plus the bonus for a live, grown plant; a dead one nothing.</summary>
		public static int Yield(int gameAmount, int bonus, bool alive)
		{
			return alive ? Math.Max(0, gameAmount) + Math.Max(0, bonus) : 0;
		}

		/// <summary>
		/// What a farmer adds to the game's take from a wild bush or a kill (user, 2026-12-05): the game gives a player
		/// <paramref name="gameAmount"/>; a farmer gets <paramref name="multiplier"/> times that, so this is the rest.
		/// </summary>
		public static int ExtraForage(int gameAmount, int multiplier)
		{
			return Math.Max(0, gameAmount) * (Math.Max(1, multiplier) - 1);
		}

		/// <summary>An animal's name for the radio from its character subtype: "Space_Wolf" a wolf, "Space_spider_black"
		/// a spider; a mod's animal by the first word after any "Space_".</summary>
		public static string AnimalName(string characterSubtype)
		{
			if (string.IsNullOrEmpty(characterSubtype))
				return "animal";
			string s = characterSubtype;
			if (s.StartsWith("Space_", StringComparison.OrdinalIgnoreCase))
				s = s.Substring(6);
			int cut = s.IndexOf('_');
			if (cut > 0)
				s = s.Substring(0, cut);
			return s.Length == 0 ? "animal" : s.ToLowerInvariant();
		}

		/// <summary>A crop's name from its produce id text or subtype: the subtype.</summary>
		public static string CropName(string itemId)
		{
			if (string.IsNullOrEmpty(itemId))
				return string.Empty;
			int slash = itemId.LastIndexOf('/');
			return slash >= 0 ? itemId.Substring(slash + 1) : itemId;
		}

		/// <summary>Whether <paramref name="name"/> names the crop (its produce or seed subtype).</summary>
		public static bool Matches(Crop c, string name)
		{
			if (c == null || string.IsNullOrEmpty(name))
				return false;
			string n = name.Trim();
			return string.Equals(c.Name, n, StringComparison.OrdinalIgnoreCase) || string.Equals(CropName(c.Seed), n, StringComparison.OrdinalIgnoreCase);
		}

		/// <summary>
		/// A crop named in <c>/hh plant &lt;crop&gt;</c>: a known crop's name, case aside, a trailing "s" optional; empty
		/// for "balanced" or nothing; null when unknown.
		/// </summary>
		public static string ParseCrop(string text, IEnumerable<string> known)
		{
			if (text == null)
				return null;
			string t = text.Trim();
			if (t.Length == 0 || string.Equals(t, "balanced", StringComparison.OrdinalIgnoreCase))
				return string.Empty;
			foreach (var crop in known)
			{
				if (string.Equals(crop, t, StringComparison.OrdinalIgnoreCase) || string.Equals(crop, t + "s", StringComparison.OrdinalIgnoreCase)
					|| string.Equals(crop + "s", t, StringComparison.OrdinalIgnoreCase))
					return crop;
			}

			return null;
		}

		/// <summary>The next crop on the crew screen's picker after <paramref name="current"/>; empty (balanced) after
		/// the last.</summary>
		public static string NextCrop(string current, IList<string> known)
		{
			return FieldRules.NextOre(current, known);
		}

		/// <summary><c>/hh plant</c> aimed at a grid: the faction's farmers posted on that grid group, on duty or on
		/// standby, not out with a squad or an escort.</summary>
		public static List<CrewRecord> PostedFarmers(IEnumerable<CrewRecord> roster, long factionId, ICollection<long> gridIds)
		{
			var list = new List<CrewRecord>();
			if (roster == null || gridIds == null || gridIds.Count == 0)
				return list;
			foreach (var r in roster)
			{
				if (r.FactionId == factionId && r.Role == CrewRole.Farmer && r.State != CrewState.Reserve && !r.InGroup && r.GridId != 0 && gridIds.Contains(r.GridId))
					list.Add(r);
			}

			return list;
		}

		private static int Count(Dictionary<string, int> d, string key)
		{
			int n;
			return d != null && d.TryGetValue(key, out n) ? n : 0;
		}
	}
}
