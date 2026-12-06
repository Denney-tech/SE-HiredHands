using System;
using System.Collections.Generic;
using System.Globalization;

namespace HiredHands.Core
{
	/// <summary>A broker's lists (user, 2026-12-06): what it may buy besides the crew's needs (a wish list, each item
	/// with the stock to keep), and what it may sell, each with a reserve it keeps. Items by definition id text ("MyObjectBuilder_Ingot/Iron").</summary>
	public static class TradeLists
	{
		/// <summary>The wish list: each item with the stock to keep (0: none set). The same text as the sell list; an
		/// old list of bare ids reads as items without a stock.</summary>
		public static string EncodeWants(Dictionary<string, int> wants)
		{
			return EncodeSells(wants);
		}

		public static Dictionary<string, int> ParseWants(string text)
		{
			return ParseSells(text);
		}

		public static string EncodeSells(Dictionary<string, int> sells)
		{
			var parts = new List<string>();
			foreach (var kv in sells)
				parts.Add(kv.Key + "=" + Math.Max(0, kv.Value).ToString(CultureInfo.InvariantCulture));
			parts.Sort(StringComparer.Ordinal);
			return string.Join(";", parts);
		}

		public static Dictionary<string, int> ParseSells(string text)
		{
			var d = new Dictionary<string, int>();
			if (string.IsNullOrEmpty(text))
				return d;
			foreach (var part in text.Split(';'))
			{
				int eq = part.LastIndexOf('=');
				string id = (eq >= 0 ? part.Substring(0, eq) : part).Trim();
				int keep = 0;
				if (eq >= 0)
					int.TryParse(part.Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out keep);
				if (id.Length > 0)
					d[id] = Math.Max(0, keep);
			}

			return d;
		}
	}
}
