using System;
using System.Collections.Generic;
using System.Globalization;

namespace HiredHands.Core
{
	/// <summary>Which of a broker's lists the item window edits.</summary>
	public enum ItemListKind
	{
		Wants = 0,
		Sells = 1,
	}

	/// <summary>
	/// The broker's item window (user, 2026-12-06: lists in a screen instead of typing): a search over the items the
	/// world knows, the list's items with their stock, and steppers. Changes go to the server as the chat commands
	/// would ("want SteelPlate Component keep 500"), naming the item by subtype and type so that exactly one item
	/// matches (<see cref="Brokerage.MatchItem"/>) even where display names repeat.
	/// </summary>
	public static class ItemListModel
	{
		/// <summary>The most search results listed.</summary>
		public const int MaxResults = 40;

		/// <summary>The words that name the item to the broker: "SteelPlate Component".</summary>
		public static string ItemText(string id)
		{
			string s = id ?? string.Empty;
			int slash = s.IndexOf('/');
			if (slash < 0)
				return s;
			return s.Substring(slash + 1) + " " + s.Substring(0, slash).Replace("MyObjectBuilder_", string.Empty);
		}

		/// <summary>"want SteelPlate Component keep 500" or "sell Gold Ingot keep 0": puts the item on the list with
		/// that stock (or changes it).</summary>
		public static string SetCommand(ItemListKind kind, string id, int keep)
		{
			return Word(kind) + " " + ItemText(id) + " keep " + Math.Max(0, keep).ToString(CultureInfo.InvariantCulture);
		}

		/// <summary>"want remove SteelPlate Component".</summary>
		public static string RemoveCommand(ItemListKind kind, string id)
		{
			return Word(kind) + " remove " + ItemText(id);
		}

		/// <summary>
		/// What the window lists, as (id, display name) pairs. With no search text, the list's own items by name. With
		/// search text, the known items whose name or subtype contains it (any case), those already on the list first,
		/// at most <see cref="MaxResults"/>.
		/// </summary>
		public static List<KeyValuePair<string, string>> Matches(IList<KeyValuePair<string, string>> known, string search, IDictionary<string, int> list)
		{
			var onList = new List<KeyValuePair<string, string>>();
			var others = new List<KeyValuePair<string, string>>();
			string s = (search ?? string.Empty).Trim();
			if (known != null)
			{
				foreach (var kv in known)
				{
					bool listed = list != null && list.ContainsKey(kv.Key);
					if (s.Length == 0)
					{
						if (listed)
							onList.Add(kv);
						continue;
					}

					if (!Contains(kv.Value, s) && !Contains(Subtype(kv.Key), s))
						continue;
					if (listed)
						onList.Add(kv);
					else
						others.Add(kv);
				}
			}

			if (s.Length == 0 && list != null)
			{
				// Items on the list the world no longer knows (a removed mod) still show, by subtype, so they can go.
				foreach (var id in list.Keys)
				{
					if (!Has(onList, id))
						onList.Add(new KeyValuePair<string, string>(id, Subtype(id)));
				}
			}

			onList.Sort(ByName);
			others.Sort(ByName);
			onList.AddRange(others);
			if (onList.Count > MaxResults)
				onList.RemoveRange(MaxResults, onList.Count - MaxResults);
			return onList;
		}

		/// <summary>The stock one step up or down: steps of 1 below 10, 10 below 100, 100 below 1,000 and 1,000 above,
		/// never below 0.</summary>
		public static int Step(int keep, bool up)
		{
			int k = Math.Max(0, keep);
			int basis = up ? k : k - 1;
			int step = basis < 10 ? 1 : basis < 100 ? 10 : basis < 1000 ? 100 : 1000;
			return up ? k + step : Math.Max(0, k - step);
		}

		private static int ByName(KeyValuePair<string, string> a, KeyValuePair<string, string> b)
		{
			int c = string.Compare(a.Value, b.Value, StringComparison.OrdinalIgnoreCase);
			return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key);
		}

		private static string Word(ItemListKind kind)
		{
			return kind == ItemListKind.Wants ? ChatCommands.Want : ChatCommands.Sell;
		}

		private static string Subtype(string id)
		{
			string s = id ?? string.Empty;
			int slash = s.IndexOf('/');
			return slash >= 0 ? s.Substring(slash + 1) : s;
		}

		private static bool Contains(string text, string part)
		{
			return text != null && text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
		}

		private static bool Has(List<KeyValuePair<string, string>> items, string id)
		{
			foreach (var kv in items)
			{
				if (kv.Key == id)
					return true;
			}

			return false;
		}
	}
}
