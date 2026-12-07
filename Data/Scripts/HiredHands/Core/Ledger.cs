using System;
using System.Collections.Generic;
using System.Text;

namespace HiredHands.Core
{
	/// <summary>
	/// The faction ledger (Phase 15; user, 2026-12-06 and 2026-12-07): what each faction's crew cost and earned today
	/// and yesterday, by <see cref="LedgerCategory"/>, from its own account (costs negative). The routine day it is on
	/// is also the last payday. Saved in the world's state as one "W" line and "L" lines.
	/// </summary>
	public class Ledger
	{
		public const string DayTag = "W";

		public const string Tag = "L";

		/// <summary>The plugin's report of an amount ("ledger"; detail "Category|amount").</summary>
		public const string Event = "ledger";

		private static readonly int Count = Enum.GetValues(typeof(LedgerCategory)).Length;

		private readonly Dictionary<long, long[]> m_today = new Dictionary<long, long[]>();

		private readonly Dictionary<long, long[]> m_yesterday = new Dictionary<long, long[]>();

		/// <summary>The routine day the ledger is on; -1 before the first payday.</summary>
		public long Day { get; private set; } = -1;

		/// <summary>The detail of a "ledger" event: the category, the amount and the faction whose account it moved.</summary>
		public static string EventDetail(LedgerCategory category, long amount, long factionId)
		{
			return category + "|" + amount + "|" + factionId;
		}

		/// <summary>Reads a "ledger" event's detail; false when it isn't one. <paramref name="factionId"/> is 0 when the
		/// detail names none.</summary>
		public static bool TryParse(string detail, out LedgerCategory category, out long amount, out long factionId)
		{
			category = LedgerCategory.Orders;
			amount = 0;
			factionId = 0;
			var parts = (detail ?? string.Empty).Split('|');
			if ((parts.Length != 2 && parts.Length != 3) || !Enum.TryParse(parts[0], true, out category) || !Enum.IsDefined(typeof(LedgerCategory), category)
				|| !long.TryParse(parts[1], out amount))
				return false;
			return parts.Length == 2 || long.TryParse(parts[2], out factionId);
		}

		/// <summary>Credits with a sign and thousands separators: "+2,000", "-150".</summary>
		public static string Credits(long amount)
		{
			return (amount > 0 ? "+" : amount < 0 ? "-" : string.Empty) + Math.Abs(amount).ToString("#,0", System.Globalization.CultureInfo.InvariantCulture);
		}

		public void Add(long factionId, LedgerCategory category, long amount)
		{
			if (amount == 0 || factionId == 0)
				return;
			Of(m_today, factionId)[(int)category] += amount;
		}

		/// <summary>The sum of one category today, or yesterday.</summary>
		public long Sum(long factionId, LedgerCategory category, bool yesterday)
		{
			long[] sums;
			return (yesterday ? m_yesterday : m_today).TryGetValue(factionId, out sums) ? sums[(int)category] : 0;
		}

		/// <summary>Moves to <paramref name="day"/>: today becomes yesterday (or, after a gap, both start empty).</summary>
		public void Roll(long day)
		{
			if (day == Day)
				return;
			m_yesterday.Clear();
			if (day == Day + 1)
			{
				foreach (var kv in m_today)
					m_yesterday[kv.Key] = kv.Value;
			}

			m_today.Clear();
			Day = day;
		}

		/// <summary>Moves the ledger's day back to <paramref name="day"/> without a payday, keeping its sums: the routine
		/// clock fell behind the saved day (a longer sun rotation), and the next payday is the next day boundary.</summary>
		public void Rebase(long day)
		{
			if (day < Day)
				Day = day;
		}

		/// <summary>The morning summary of yesterday, or null when nothing moved.</summary>
		public string Summary(long factionId)
		{
			long[] sums;
			if (!m_yesterday.TryGetValue(factionId, out sums))
				return null;
			var sb = new StringBuilder();
			long net = 0;
			foreach (LedgerCategory c in Enum.GetValues(typeof(LedgerCategory)))
			{
				long v = sums[(int)c];
				if (v == 0)
					continue;
				net += v;
				sb.Append(sb.Length > 0 ? ", " : string.Empty).Append(Name(c)).Append(' ').Append(Credits(v));
			}

			return sb.Length == 0 ? null : "Yesterday: " + sb + "; net " + Credits(net) + ".";
		}

		/// <summary>Today's and yesterday's sums, one category a line (<c>/hh ledger</c> and the crew screen).</summary>
		public List<string> Lines(long factionId)
		{
			var lines = new List<string>();
			long[] today;
			long[] yesterday;
			m_today.TryGetValue(factionId, out today);
			m_yesterday.TryGetValue(factionId, out yesterday);
			long netToday = 0;
			long netYesterday = 0;
			foreach (LedgerCategory c in Enum.GetValues(typeof(LedgerCategory)))
			{
				long t = today != null ? today[(int)c] : 0;
				long y = yesterday != null ? yesterday[(int)c] : 0;
				netToday += t;
				netYesterday += y;
				lines.Add(Name(c) + ": today " + Credits(t) + ", yesterday " + Credits(y));
			}

			lines.Add("Net: today " + Credits(netToday) + ", yesterday " + Credits(netYesterday));
			return lines;
		}

		public string WriteAll()
		{
			var sb = new StringBuilder();
			TextCodec.Line(sb).Add(DayTag).Add(Day).End();
			Write(sb, m_today, false);
			Write(sb, m_yesterday, true);
			return sb.ToString();
		}

		/// <summary>Reads the lines <see cref="WriteAll"/> wrote, ignoring others.</summary>
		public void Load(string text)
		{
			m_today.Clear();
			m_yesterday.Clear();
			Day = -1;
			foreach (var row in TextCodec.Parse(text))
			{
				if (row.Length >= 2 && row[0] == DayTag)
				{
					Day = TextCodec.ReadLong(row, 1);
					continue;
				}

				if (row.Length < 3 || row[0] != Tag)
					continue;
				var sums = Of(TextCodec.ReadBool(row, 2) ? m_yesterday : m_today, TextCodec.ReadLong(row, 1));
				for (int i = 0; i < Count && i + 3 < row.Length; i++)
					sums[i] = TextCodec.ReadLong(row, i + 3);
			}
		}

		private static string Name(LedgerCategory c)
		{
			switch (c)
			{
				case LedgerCategory.Bought:
					return "bought";
				case LedgerCategory.Sold:
					return "sold";
				case LedgerCategory.Contracts:
					return "contracts";
				case LedgerCategory.Hiring:
					return "hiring";
				case LedgerCategory.Orders:
					return "orders";
				default:
					return "wages";
			}
		}

		private static long[] Of(Dictionary<long, long[]> days, long factionId)
		{
			long[] sums;
			if (!days.TryGetValue(factionId, out sums))
				days[factionId] = sums = new long[Count];
			return sums;
		}

		private static void Write(StringBuilder sb, Dictionary<long, long[]> days, bool yesterday)
		{
			foreach (var kv in days)
			{
				var line = TextCodec.Line(sb).Add(Tag).Add(kv.Key).Add(yesterday);
				foreach (long v in kv.Value)
					line.Add(v);
				line.End();
			}
		}
	}
}
