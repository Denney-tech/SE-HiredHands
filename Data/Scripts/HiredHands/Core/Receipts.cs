using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// A crew member's purchases the mod hasn't yet taken off its balance (Phase 15, the plugin's <c>PurseWatch</c>).
	/// Each receipt is numbered; the mod names the last one it took off in the crew member's assignment
	/// (<see cref="Assignment.Settled"/>), and until then the charge is left out of what the crew member may spend, so a
	/// stale balance is never spent twice, whatever else (a payday) changes it meanwhile.
	/// </summary>
	public class Receipts
	{
		/// <summary>How long a receipt the mod never acknowledges holds money back (it should take a tick).</summary>
		public const double WaitSeconds = 300;

		private readonly Dictionary<string, List<Entry>> m_open = new Dictionary<string, List<Entry>>();

		private long m_last;

		/// <summary>Notes a charge; returns the receipt's number (from 1, rising).</summary>
		public long Add(string crewId, long charge, double now)
		{
			List<Entry> list;
			if (!m_open.TryGetValue(crewId ?? string.Empty, out list))
				m_open[crewId ?? string.Empty] = list = new List<Entry>();
			long number = ++m_last;
			list.Add(new Entry { Number = number, Charge = Math.Max(0, charge), At = now });
			return number;
		}

		/// <summary>What the crew member may spend: <paramref name="balance"/> less the receipts numbered above
		/// <paramref name="settled"/> (those that waited too long are dropped).</summary>
		public long Available(string crewId, long balance, long settled, double now)
		{
			List<Entry> list;
			if (!m_open.TryGetValue(crewId ?? string.Empty, out list))
				return Math.Max(0, balance);
			list.RemoveAll(e => e.Number <= settled || now - e.At > WaitSeconds);
			long held = 0;
			foreach (var e in list)
				held += e.Charge;
			if (list.Count == 0)
				m_open.Remove(crewId ?? string.Empty);
			return Math.Max(0, balance - held);
		}

		public void Clear()
		{
			m_open.Clear();
		}

		private sealed class Entry
		{
			public long Number;
			public long Charge;
			public double At;
		}
	}
}
