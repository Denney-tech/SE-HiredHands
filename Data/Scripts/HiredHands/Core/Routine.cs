using System;

namespace HiredHands.Core
{
	/// <summary>
	/// A posted crew member's day (user, 2026-11-26): equal thirds of Duty, Lounge (free time) and Sleep, in that
	/// order from the start of its watch. Lunch (<see cref="LunchShare"/>) comes in the middle of the duty shift and
	/// doesn't count against it: the shift runs that much longer and free time is that much shorter. The three
	/// watches start a third of a day apart; the player picks each crew member's watch.
	/// </summary>
	public static class Routine
	{
		public const string Duty = "Duty";

		public const string Meal = "Meal";

		public const string Lounge = "Lounge";

		public const string Sleep = "Sleep";

		public const int Watches = 3;

		/// <summary>Lunch lasts 1/24 of the day: one in-game hour.</summary>
		public const double LunchShare = 1.0 / 24;

		/// <summary>The share of the day from the world's start, 0 to 1, for a day of <paramref name="dayMinutes"/>
		/// (the session's sun rotation interval).</summary>
		public static double DayFraction(double elapsedSeconds, double dayMinutes)
		{
			if (dayMinutes <= 0)
				return 0;
			double f = (elapsedSeconds / (dayMinutes * 60)) % 1;
			return f < 0 ? f + 1 : f;
		}

		/// <summary>What a crew member of watch <paramref name="watch"/> (0 to 2) does at <paramref name="dayFraction"/>.</summary>
		public static string ActivityAt(double dayFraction, int watch)
		{
			if (watch < 0 || watch >= Watches)
				watch = 0;
			double t = (dayFraction - ((double)watch / Watches)) % 1;
			if (t < 0)
				t += 1;
			const double third = 1.0 / 3;
			double lunchStart = third / 2;
			if (t < lunchStart)
				return Duty;
			if (t < lunchStart + LunchShare)
				return Meal;
			if (t < third + LunchShare)
				return Duty;
			if (t < 2 * third)
				return Lounge;
			return Sleep;
		}

		/// <summary>The next day fraction after <paramref name="dayFraction"/> at which the activity changes, so the
		/// mod republishes only then (the four boundaries of the watch's day).</summary>
		public static double NextChange(double dayFraction, int watch)
		{
			if (watch < 0 || watch >= Watches)
				watch = 0;
			const double third = 1.0 / 3;
			double start = (double)watch / Watches;
			double[] marks = { 0, third / 2, (third / 2) + LunchShare, third + LunchShare, 2 * third };
			double best = double.MaxValue;
			foreach (double m in marks)
			{
				double at = (start + m) % 1;
				double ahead = at - dayFraction;
				if (ahead <= 1e-12)
					ahead += 1;
				best = Math.Min(best, ahead);
			}

			return (dayFraction + best) % 1;
		}
	}
}
