using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// Wages (Phase 15; user, 2026-12-07). With wages on, hiring costs <see cref="Settings.HireFeePercent"/> of the
	/// offer's price, and each crew member is paid its tier's daily wage (1% of the tier's price unless set) from the
	/// faction's account at the start of each routine day (the world's sun rotation). What the account can't cover is
	/// owed and paid first at the next payday, as far as funds allow (the rest stays owed).
	/// </summary>
	public static class Payroll
	{
		public const int DefaultHireFeePercent = 50;

		/// <summary>The default wage's share of the tier's price, in percent.</summary>
		public const int DefaultWagePercent = 1;

		/// <summary>The routine day a moment falls in: whole days of <paramref name="dayMinutes"/> since the world's start.</summary>
		public static long DayIndex(double elapsedSeconds, double dayMinutes)
		{
			if (dayMinutes <= 0 || elapsedSeconds <= 0)
				return 0;
			return (long)Math.Floor(elapsedSeconds / (dayMinutes * 60));
		}

		/// <summary>A tier's default daily wage: 1% of its price.</summary>
		public static int DefaultWage(int price)
		{
			return (int)Math.Max(0, (long)price * DefaultWagePercent / 100);
		}

		/// <summary>What hiring at <paramref name="price"/> costs: the whole price without wages, else its fee share,
		/// rounded to 100 credits (never below 0).</summary>
		public static int HireFee(int price, bool wages, int feePercent)
		{
			if (!wages || price <= 0)
				return Math.Max(0, price);
			long fee = (long)Math.Round((long)price * Math.Max(0, Math.Min(100, feePercent)) / 10000.0) * 100L;
			return (int)Math.Max(0, Math.Min(int.MaxValue, fee));
		}

		/// <summary>The fee rule in force: the share of an offer's price that hiring costs (100 without wages).</summary>
		public static int FeePercent(bool wages, int feePercent)
		{
			return wages ? Math.Max(0, Math.Min(100, feePercent)) : 100;
		}

		/// <summary>The days of pay <paramref name="owed"/> stands for (rounded up; 0 when nothing is owed).</summary>
		public static int OwedDays(long owed, int wage)
		{
			if (owed <= 0)
				return 0;
			if (wage <= 0)
				return 1;
			return (int)Math.Min(int.MaxValue, (owed + wage - 1) / wage);
		}

		/// <summary>
		/// One payday for one faction's crew: the owed wages first, then the day's, longest-serving first, while the
		/// balance lasts. Each record's <see cref="CrewRecord.Balance"/> and <see cref="CrewRecord.Owed"/> change; the
		/// result says what was paid and who was paid in full.
		/// </summary>
		public static PayResult Pay(IList<CrewRecord> crew, Func<CrewRecord, int> wageOf, long balance)
		{
			var result = new PayResult();
			var order = new List<CrewRecord>(crew);
			order.Sort(BySeniority);
			long left = Math.Max(0, balance);
			foreach (var r in order)
			{
				long paid = Math.Min(left, r.Owed);
				r.Owed -= paid;
				r.Balance += paid;
				left -= paid;
				result.Paid += paid;
			}

			foreach (var r in order)
			{
				long wage = Math.Max(0, wageOf(r));
				long paid = Math.Min(left, wage);
				r.Owed += wage - paid;
				r.Balance += paid;
				left -= paid;
				result.Paid += paid;
				if (r.Owed == 0)
					result.PaidInFull.Add(r.Id);
			}

			return result;
		}

		private static int BySeniority(CrewRecord a, CrewRecord b)
		{
			int c = a.HiredAtSeconds.CompareTo(b.HiredAtSeconds);
			return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
		}
	}
}
