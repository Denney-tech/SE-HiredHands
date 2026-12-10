using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// How crew feel about the job (Phase 15; user, 2026-12-06 and 2026-12-07), 0 to 100. Pay, meals, a bed of their own,
	/// drinks on a break and won fights raise it; missed pay, hunger and crewmates' deaths lower it, and each day it
	/// drifts a little back towards where new crew start. It colours their radio lines, moves their work speed up to 10%
	/// either way, and crew unhappy for <see cref="QuitDays"/> days give notice and then leave.
	/// </summary>
	public static class Morale
	{
		/// <summary>Where new crew, and crew saved before wages, start.</summary>
		public const int Start = 60;

		public const int Max = 100;

		/// <summary>At or above this crew are content; below <see cref="UnhappyBelow"/> unhappy.</summary>
		public const int ContentFrom = 70;

		public const int UnhappyBelow = 30;

		/// <summary>Crew ending this many days in a row under <see cref="QuitBelow"/> give notice, and leave at the next
		/// day's end if still under it.</summary>
		public const int QuitBelow = 25;

		public const int QuitDays = 3;

		/// <summary>Radio line moods (<see cref="RadioLineEntry.Mood"/>).</summary>
		public const string Content = "content";

		public const string Unhappy = "unhappy";

		/// <summary>Daily: paid in full; each day of pay still owed (up to <see cref="MaxUnpaid"/>).</summary>
		public const int Paid = 4;

		public const int UnpaidPerDay = -6;

		public const int MaxUnpaid = -20;

		/// <summary>Daily: a bed of its own, or none.</summary>
		public const int OwnBed = 2;

		public const int NoBed = -2;

		/// <summary>Daily: the share of the way back to <see cref="Start"/> it drifts, in percent.</summary>
		public const int DriftPercent = 10;

		/// <summary>Events: a cooked meal (a recipe's), a ration (anything else), going hungry, a drink or snack on a break
		/// (at most <see cref="MaxTreatsPerDay"/> count a day), a target down (at most <see cref="MaxFightsPerDay"/> a
		/// day).</summary>
		public const int CookedMeal = 2;

		public const int Ration = 0;

		public const int Hungry = -4;

		public const int Treat = 2;

		public const int MaxTreatsPerDay = 2;

		public const int TargetDown = 3;

		public const int MaxFightsPerDay = 2;

		/// <summary>A crewmate's death: in the same squad or grid group, or elsewhere in the faction.</summary>
		public const int DeathNear = -10;

		public const int DeathFaction = -4;

		/// <summary>A raise granted or refused.</summary>
		public const int Promoted = 10;

		public const int Refused = -8;

		/// <summary>The most work speed moves either way, in percent.</summary>
		public const int MaxWorkPercent = 10;

		/// <summary>Drinks and snacks crew buy for their breaks (Phase 15; user, 2026-12-07), by subtype: Settings.xml
		/// Treats, these by default.</summary>
		public static readonly string[] DefaultTreats = { "ClangCola", "CosmicCoffee", "MealPack_FruitPastry" };

		public static int Clamp(int morale)
		{
			return Math.Max(0, Math.Min(Max, morale));
		}

		public static int Change(int morale, int delta)
		{
			return Clamp(morale + delta);
		}

		/// <summary>The radio mood: <see cref="Content"/>, <see cref="Unhappy"/> or empty.</summary>
		public static string MoodOf(int morale)
		{
			if (morale >= ContentFrom)
				return Content;
			return morale < UnhappyBelow ? Unhappy : string.Empty;
		}

		/// <summary>The day's end for one crew member: the drift back towards <see cref="Start"/>, then pay and, for crew
		/// assigned to a grid, the bed. <paramref name="owedDays"/> is the pay still owed after the payday
		/// (<see cref="Payroll.OwedDays"/>).</summary>
		public static int Daily(int morale, int owedDays, bool assigned, bool hasBed)
		{
			int drift = (int)Math.Round((Start - morale) * DriftPercent / 100.0);
			int m = morale + drift;
			m += owedDays <= 0 ? Paid : (int)Math.Max(MaxUnpaid, (long)UnpaidPerDay * owedDays);
			if (assigned)
				m += hasBed ? OwnBed : NoBed;
			return Clamp(m);
		}

		/// <summary>How fast it works, in percent of normal: 100 at <see cref="Start"/>, 110 at <see cref="Max"/>, 90 at 0.</summary>
		public static int WorkPercent(int morale)
		{
			int m = Clamp(morale);
			if (m >= Start)
				return 100 + (int)Math.Round((m - Start) * (double)MaxWorkPercent / (Max - Start));
			return 100 - (int)Math.Round((Start - m) * (double)MaxWorkPercent / Start);
		}

		/// <summary>Scales a tier's work value (a cooking or growth speed) by <see cref="WorkPercent"/>.</summary>
		public static int Scaled(int value, int morale)
		{
			return (int)Math.Round(value * WorkPercent(morale) / 100.0);
		}

		/// <summary>Whether an item is a drink or snack for breaks, by the default list.</summary>
		public static bool IsTreat(string subtype)
		{
			return IsTreat(subtype, null);
		}

		/// <summary>Whether an item is one of <paramref name="treats"/> (the wire's ","-separated subtypes; empty: the
		/// defaults).</summary>
		public static bool IsTreat(string subtype, string treats)
		{
			if (string.IsNullOrEmpty(subtype))
				return false;
			foreach (string t in TreatSubtypes(treats))
			{
				if (string.Equals(t, subtype, StringComparison.OrdinalIgnoreCase))
					return true;
			}

			return false;
		}

		/// <summary>The treat subtypes, in order (empty <paramref name="treats"/>: the defaults).</summary>
		public static List<string> TreatSubtypes(string treats = null)
		{
			var list = new List<string>();
			foreach (string s in string.IsNullOrEmpty(treats) ? DefaultTreats : treats.Split(','))
			{
				if (s.Trim().Length > 0)
					list.Add(s.Trim());
			}

			list.Sort(StringComparer.Ordinal);
			return list;
		}

		/// <summary>The wire form of a treat list.</summary>
		public static string JoinTreats(IEnumerable<string> treats)
		{
			return treats == null ? string.Empty : string.Join(",", treats);
		}

		/// <summary>What eating does to morale: a treat on a break, a cooked meal (one a loaded recipe makes), a ration.</summary>
		public static int MealDelta(bool treat, bool cooked)
		{
			if (treat)
				return Treat;
			return cooked ? CookedMeal : Ration;
		}

		/// <summary>
		/// The quitting check at a day's end: <paramref name="lowDays"/> counts the days in a row it ended under
		/// <see cref="QuitBelow"/>. After <see cref="QuitDays"/> it gives notice; with notice given, another low day and it
		/// leaves. A better day takes the notice back.
		/// </summary>
		public static QuitStep Quitting(int morale, int lowDays, bool notice)
		{
			var s = new QuitStep { LowDays = lowDays, Notice = notice };
			if (morale >= QuitBelow)
			{
				s.Withdrawn = notice;
				s.LowDays = 0;
				s.Notice = false;
				return s;
			}

			s.LowDays = lowDays + 1;
			if (notice)
				s.Quits = true;
			else if (s.LowDays >= QuitDays)
				s.Notice = s.GivesNotice = true;
			return s;
		}
	}
}
