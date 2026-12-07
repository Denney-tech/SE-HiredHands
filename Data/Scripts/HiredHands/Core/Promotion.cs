using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// Experience and promotion (Phase 15; user, 2026-12-07). Crew gain a day of experience for each day on the job
	/// (assigned to a grid) and a little for notable work. Crew whose next tier has better gear (its tool, field tool or
	/// weapons) save up and buy it once halfway there; with the experience and the gear they ask for the raise, which a
	/// faction manager grants or refuses. Refused, they ask again after <see cref="RetryDays"/> days.
	/// </summary>
	public static class Promotion
	{
		/// <summary>Experience is kept in tenths of a day.</summary>
		public const int PerDay = 10;

		/// <summary>Notable work: each counts this much (tenths), at most <see cref="MaxBonusPerDay"/> a day.</summary>
		public const int PerNotable = 1;

		public const int MaxBonusPerDay = 5;

		public const int RetryDays = 3;

		/// <summary>Radio events: the crew member asks for the raise, gets it, or is refused.</summary>
		public const string AskEvent = "raise-asked";

		public const string PromotedEvent = "promoted";

		public const string RefusedEvent = "raise-refused";

		/// <summary>Reports that count as notable work.</summary>
		private static readonly HashSet<string> Notable = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"target-down", "treated", "repaired", "placed", "cooked", "harvested", "hunted", "foraged", "salvaged", "hauled",
			"supplied", "delivered", "bought", "sold", "contract-done", "deal-arranged", "flight-arrived",
		};

		/// <summary>The default days of experience for a tier (user: 10 to the second, 30 more to the third).</summary>
		public static int DefaultExperienceDays(int tier)
		{
			if (tier <= 0)
				return 0;
			if (tier == 1)
				return 10;
			return 40 + (30 * (tier - 2));
		}

		public static bool IsNotable(string eventName)
		{
			return !string.IsNullOrEmpty(eventName) && Notable.Contains(eventName);
		}

		/// <summary>Experience for notable work, given what it already earned that way today (tenths).</summary>
		public static int Bonus(int earnedToday)
		{
			return earnedToday >= MaxBonusPerDay ? 0 : Math.Min(PerNotable, MaxBonusPerDay - earnedToday);
		}

		/// <summary>The gear the next tier carries that this one doesn't: its tool, its field tool and the weapons of its
		/// loadout (item ids).</summary>
		public static List<string> NextGear(TierSettings current, TierSettings next)
		{
			var gear = new List<string>();
			if (current == null || next == null)
				return gear;
			AddTool(gear, current, next.Tool);
			AddTool(gear, current, next.FieldTool);
			var have = Loadouts.Weapons(current.WeaponsContainer);
			foreach (string w in Loadouts.Weapons(next.WeaponsContainer))
			{
				if (!have.Contains(w) && !gear.Contains(w))
					gear.Add(w);
			}

			return gear;
		}

		/// <summary>The ids in <paramref name="needed"/> not yet in <paramref name="bought"/> (";"-separated).</summary>
		public static List<string> Missing(List<string> needed, string bought)
		{
			var have = Split(bought);
			var left = new List<string>();
			foreach (string id in needed)
			{
				if (!Contains(have, id))
					left.Add(id);
			}

			return left;
		}

		/// <summary>Adds an item to a ";"-separated list once.</summary>
		public static string AddTo(string list, string id)
		{
			var items = Split(list);
			if (string.IsNullOrEmpty(id) || Contains(items, id))
				return list ?? string.Empty;
			items.Add(id.Trim());
			return string.Join(";", items.ToArray());
		}

		public static List<string> Split(string list)
		{
			var items = new List<string>();
			foreach (string s in (list ?? string.Empty).Split(';'))
			{
				if (s.Trim().Length > 0)
					items.Add(s.Trim());
			}

			return items;
		}

		/// <summary>Whether to start buying the next tier's gear: halfway to its experience.</summary>
		public static bool SavesForGear(int experience, int daysNeeded)
		{
			return experience * 2 >= daysNeeded * PerDay;
		}

		/// <summary>Whether it asks for the raise today.</summary>
		public static bool Ready(int experience, int daysNeeded, int gearMissing, long today, long raiseAfterDay)
		{
			return experience >= daysNeeded * PerDay && gearMissing == 0 && today >= raiseAfterDay;
		}

		/// <summary>A refused raise's next day after the routine clock moved back from <paramref name="oldDay"/> to
		/// <paramref name="newDay"/> (a longer sun rotation): the wait left, at most <see cref="RetryDays"/>, from the new day;
		/// a wait already over stays over.</summary>
		public static long RebaseRetry(long raiseAfterDay, long oldDay, long newDay)
		{
			long left = raiseAfterDay - oldDay;
			if (left <= 0)
				return Math.Min(raiseAfterDay, newDay);
			return newDay + Math.Min(left, RetryDays);
		}

		/// <summary>The deal prompt's words.</summary>
		public static string AskText(string tierName, int wage, int currentWage)
		{
			return "Asks for promotion to " + tierName + " at " + wage + " SC a day (now " + currentWage + ").";
		}

		private static void AddTool(List<string> gear, TierSettings current, string tool)
		{
			if (string.IsNullOrEmpty(tool) || tool == current.Tool || tool == current.FieldTool)
				return;
			string id = Loadouts.Gun(tool);
			if (!gear.Contains(id))
				gear.Add(id);
		}

		private static bool Contains(List<string> list, string id)
		{
			foreach (string s in list)
			{
				if (string.Equals(s, id, StringComparison.OrdinalIgnoreCase))
					return true;
			}

			return false;
		}
	}
}
