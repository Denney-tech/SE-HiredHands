using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace HiredHands.Core
{
	/// <summary>
	/// A broker's authorizations (user, 2026-12-06: per broker, Off / Ask / Auto per category and a per-deal credit
	/// cap; all Off at hire). Kept on the record as "0000000000|50000".
	/// </summary>
	public class BrokerAuthority
	{
		public const int Categories = 10;

		public const long DefaultCap = 50000;

		public const long MaxCap = 1000000000;

		public long Cap = DefaultCap;

		private readonly AuthorityLevel[] m_levels = new AuthorityLevel[Categories];

		public bool AnyOn
		{
			get
			{
				foreach (var l in m_levels)
				{
					if (l != AuthorityLevel.Off)
						return true;
				}

				return false;
			}
		}

		/// <summary>Reads <see cref="Encode"/>'s text; anything unreadable is Off, a bad cap the default.</summary>
		public static BrokerAuthority Parse(string text)
		{
			var a = new BrokerAuthority();
			if (string.IsNullOrEmpty(text))
				return a;
			int bar = text.IndexOf('|');
			string levels = bar >= 0 ? text.Substring(0, bar) : text;
			for (int i = 0; i < Categories && i < levels.Length; i++)
			{
				int v = levels[i] - '0';
				a.m_levels[i] = v >= 0 && v <= 2 ? (AuthorityLevel)v : AuthorityLevel.Off;
			}

			long cap;
			if (bar >= 0 && long.TryParse(text.Substring(bar + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out cap) && cap >= 0)
				a.Cap = Math.Min(cap, MaxCap);
			return a;
		}

		public AuthorityLevel Of(TradeCategory c)
		{
			int i = (int)c;
			return i >= 0 && i < Categories ? m_levels[i] : AuthorityLevel.Off;
		}

		public void Set(TradeCategory c, AuthorityLevel level)
		{
			int i = (int)c;
			if (i >= 0 && i < Categories)
				m_levels[i] = level;
		}

		public string Encode()
		{
			var sb = new StringBuilder(Categories + 12);
			foreach (var l in m_levels)
				sb.Append((int)l);
			return sb.Append('|').Append(Cap.ToString(CultureInfo.InvariantCulture)).ToString();
		}

		/// <summary>"buying auto, selling ask, deliveries auto; cap 50,000 SC", or "everything off; cap 50,000 SC".</summary>
		public string Describe()
		{
			var parts = new List<string>();
			for (int i = 0; i < Categories; i++)
			{
				if (m_levels[i] != AuthorityLevel.Off)
					parts.Add(Brokerage.CategoryName((TradeCategory)i) + " " + m_levels[i].ToString().ToLowerInvariant());
			}

			return (parts.Count == 0 ? "everything off" : string.Join(", ", parts)) + "; cap " + Brokerage.Credits(Cap);
		}
	}
}
