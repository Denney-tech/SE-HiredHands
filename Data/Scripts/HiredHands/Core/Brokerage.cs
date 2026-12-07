using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace HiredHands.Core
{
	/// <summary>
	/// The broker's trade rules (Phase 14; user, 2026-12-06). Station prices drift around each item's cost: offers
	/// start at 1.35x and fall to 0.85x while unsold, orders start at 0.8x and climb to 1.1x while unfilled
	/// (.claude/docs/broker-research.md). A deal is an offer under cost or an order over cost, or a price gap between
	/// this station and one the faction visited. A broker haggles its tier's share off what it buys and onto what it
	/// sells, buys the crew's needs and its wish list only at or under cost, sells its sell list only at or over cost,
	/// and never spends more than its cap or the faction's balance on one deal.
	/// </summary>
	public static class Brokerage
	{
		/// <summary>How many deals a tip report names.</summary>
		public const int TipCount = 3;

		public const string TipEvent = "deal-tip";
		public const string ProposeEvent = "deal-offer";
		public const string BoughtEvent = "bought";
		public const string SoldEvent = "sold";
		public const string ContractTakenEvent = "contract-taken";
		public const string ContractDoneEvent = "contract-done";
		public const string ArrangedEvent = "deal-arranged";
		public const string NoFundsEvent = "no-funds";
		public const string DeclinedEvent = "deal-declined";

		/// <summary>What a broker's own account may hold: the game's "MillionaireClub" check runs when an account
		/// reaches a million, and for a bot's identity it throws on a dedicated server, cutting a contract's payout short.</summary>
		public const long OwnAccountLimit = 1000000;

		private static readonly char[] Space = { ' ' };

		/// <summary>A "deal-offer" event's detail: the proposal's number (the plugin's, never 0), then its text. An
		/// answer names the number, so a late answer never settles a newer deal from the same crew member.</summary>
		public static string ProposalDetail(long number, string text)
		{
			return number + "|" + (text ?? string.Empty);
		}

		/// <summary>Reads <see cref="ProposalDetail"/>; a detail without a number is all text, number 0.</summary>
		public static void ReadProposal(string detail, out long number, out string text)
		{
			string d = detail ?? string.Empty;
			int bar = d.IndexOf('|');
			if (bar > 0 && long.TryParse(d.Substring(0, bar), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out number))
			{
				text = d.Substring(bar + 1);
				return;
			}

			number = 0;
			text = d;
		}

		/// <summary>What a broker pays after haggling <paramref name="percent"/> off (buying) or gets after haggling it on
		/// (selling).</summary>
		public static long Haggled(int price, int percent, bool buying)
		{
			long p = Math.Max(0, price);
			int h = Math.Max(0, Math.Min(90, percent));
			return buying ? p * (100 - h) / 100 : p * (100 + h) / 100;
		}

		/// <summary>The share under cost of an offer, or over cost of an order (negative: a poor price).</summary>
		public static double Margin(StorePrice p)
		{
			if (p == null || p.Cost <= 0 || p.Price <= 0)
				return double.MinValue;
			return p.Offer ? (p.Cost - p.Price) / (double)p.Cost : (p.Price - p.Cost) / (double)p.Cost;
		}

		/// <summary>
		/// The best deals for the leader, most worth first, one per item: offers under cost and orders over cost here,
		/// and price gaps between here and <paramref name="elsewhere"/> (the stations the tier compares): buy here and
		/// sell there, or the reverse.
		/// </summary>
		public static List<Tip> Tips(IList<StorePrice> here, IList<StorePrice> elsewhere, int count)
		{
			var all = new List<Tip>();
			if (here == null)
				return all;
			foreach (var p in here)
			{
				if (p.Amount <= 0 || p.Price <= 0)
					continue;
				double m = Margin(p);
				if (m > 0)
					all.Add(new Tip { Here = p, Margin = m });
				if (elsewhere == null)
					continue;
				foreach (var o in elsewhere)
				{
					if (o.Item != p.Item || o.Offer == p.Offer || o.Amount <= 0 || o.Price <= 0)
						continue;
					double gap = p.Offer ? (o.Price - p.Price) / (double)p.Price : (p.Price - o.Price) / (double)o.Price;
					if (gap > 0)
						all.Add(new Tip { Here = p, There = o, Margin = gap });
				}
			}

			all.Sort((a, b) => b.Margin.CompareTo(a.Margin) != 0 ? b.Margin.CompareTo(a.Margin) : string.CompareOrdinal(a.Here.Item, b.Here.Item));
			var tips = new List<Tip>();
			var seen = new HashSet<string>();
			foreach (var t in all)
			{
				if (tips.Count >= count)
					break;
				if (seen.Add(t.Here.Item + (t.Here.Offer ? "+" : "-")))
					tips.Add(t);
			}

			return tips;
		}

		/// <summary>The tip in words, for the radio.</summary>
		public static string TipText(Tip t)
		{
			var p = t.Here;
			string pct = Percent(t.Margin);
			if (t.There == null)
			{
				return p.Offer
					? p.Name + " for sale here " + pct + " under cost: " + Credits(p.Price) + " each, " + Count(p.Amount) + " in stock"
					: p.Name + " wanted here " + pct + " over cost: " + Credits(p.Price) + " each, for " + Count(p.Amount);
			}

			return p.Offer
				? p.Name + " for sale here at " + Credits(p.Price) + "; " + t.There.Station + " pays " + Credits(t.There.Price) + " (" + pct + " more)"
				: p.Name + " wanted here at " + Credits(p.Price) + "; " + t.There.Station + " sells it for " + Credits(t.There.Price) + " (" + pct + " less)";
		}

		/// <summary>How many of an item to buy: what is wanted, what the store has, what fits, and what the cap and the
		/// balance pay for at the haggled price.</summary>
		public static int BuyAmount(int wanted, int inStore, int fits, long unitPrice, long cap, long balance)
		{
			if (unitPrice <= 0)
				return 0;
			long n = Math.Min(Math.Min(wanted, inStore), fits);
			n = Math.Min(n, Math.Min(cap, balance) / unitPrice);
			return (int)Math.Max(0, n);
		}

		/// <summary>How many of an item to sell: what is held above the reserve, what the order takes, and what the cap
		/// and the station's balance cover.</summary>
		public static int SellAmount(int held, int keep, int ordered, long unitPrice, long cap, long stationBalance)
		{
			if (unitPrice <= 0)
				return 0;
			long n = Math.Min(held - Math.Max(0, keep), ordered);
			n = Math.Min(n, Math.Min(cap, stationBalance) / unitPrice);
			return (int)Math.Max(0, n);
		}

		/// <summary>Whether a broker may buy at this haggled price: at or under cost.</summary>
		public static bool BuysAt(long haggledPrice, int cost)
		{
			return cost > 0 && haggledPrice > 0 && haggledPrice <= cost;
		}

		/// <summary>Whether a broker may sell at this haggled price: at or over cost.</summary>
		public static bool SellsAt(long haggledPrice, int cost)
		{
			return cost > 0 && haggledPrice >= cost;
		}

		/// <summary>What the crew lack of a kit item: each member's kit, less what the stores hold.</summary>
		public static int Need(int perMember, int members, int stocked)
		{
			return Math.Max(0, (Math.Max(0, perMember) * Math.Max(0, members)) - Math.Max(0, stocked));
		}

		/// <summary><c>/hh broker|want|sell</c> aimed at a grid when the sender has no broker in their squad: the faction's
		/// brokers posted on that grid group (<paramref name="gridIds"/>), on duty or on standby, not out with a squad.</summary>
		public static List<CrewRecord> PostedBrokers(IEnumerable<CrewRecord> roster, long factionId, ICollection<long> gridIds)
		{
			var list = new List<CrewRecord>();
			if (roster == null || gridIds == null || gridIds.Count == 0)
				return list;
			foreach (var r in roster)
			{
				if (r.FactionId == factionId && r.Role == CrewRole.Broker && r.State != CrewState.Reserve && !r.InGroup && r.GridId != 0 && gridIds.Contains(r.GridId))
					list.Add(r);
			}

			return list;
		}

		/// <summary>A contract's category from its type's subtype (vanilla's; a mod's by the same words), or null for
		/// one a broker doesn't take.</summary>
		public static TradeCategory? ContractCategory(string subtype)
		{
			string s = (subtype ?? string.Empty).ToLowerInvariant();
			if (s.StartsWith("gridhauling", StringComparison.Ordinal))
				return TradeCategory.ShipHauling;
			if (s.StartsWith("deliver", StringComparison.Ordinal) || s.Contains("hauling"))
				return TradeCategory.Deliveries;
			if (s.Contains("obtainanddeliver") || s.Contains("acquisition"))
				return TradeCategory.Acquisitions;
			if (s.StartsWith("hunt", StringComparison.Ordinal) || s.Contains("bounty"))
				return TradeCategory.Combat;
			if (s.StartsWith("escort", StringComparison.Ordinal))
				return TradeCategory.Escort;
			if (s.StartsWith("find", StringComparison.Ordinal) || s.StartsWith("search", StringComparison.Ordinal))
				return TradeCategory.Find;
			if (s.StartsWith("repair", StringComparison.Ordinal))
				return TradeCategory.Repair;
			if (s.StartsWith("salvage", StringComparison.Ordinal))
				return TradeCategory.Salvage;
			return null;
		}

		/// <summary>Whether the broker holds a contract of the category itself (it can finish it alone), rather than
		/// taking it in the leader's name (user, 2026-12-06).</summary>
		public static bool BrokerHolds(TradeCategory c)
		{
			return c == TradeCategory.Deliveries || c == TradeCategory.Acquisitions;
		}

		/// <summary>Whether the broker holds this contract itself: one of its own categories, while the reward and the
		/// deposit stay under <see cref="OwnAccountLimit"/>; a bigger one is taken in the leader's name.</summary>
		public static bool BrokerHolds(TradeCategory c, long reward, long deposit)
		{
			return BrokerHolds(c) && Math.Max(0, reward) + Math.Max(0, deposit) < OwnAccountLimit;
		}

		/// <summary>A contract's reward after the broker's haggling.</summary>
		public static long Reward(long reward, int bonusPercent)
		{
			return Math.Max(0, reward) * (100 + Math.Max(0, bonusPercent)) / 100;
		}

		/// <summary>Whether an acquisition is worth filling from the cargo: its reward (with the bonus) at least what the
		/// items would fetch from the best order, or their cost.</summary>
		public static bool WorthFilling(long reward, int amount, int cost, int bestOrder)
		{
			return amount > 0 && reward >= (long)amount * Math.Max(Math.Max(0, cost), Math.Max(0, bestOrder));
		}

		/// <summary>What an Arbitrageur's arranged deal pays: the station's order price for the amount, plus its bonus.</summary>
		public static long ArrangedReward(int orderPrice, int amount, int bonusPercent)
		{
			return Reward((long)Math.Max(0, orderPrice) * Math.Max(0, amount), bonusPercent);
		}

		/// <summary>The stations a tier compares with: the most recent <paramref name="compared"/> of those visited
		/// (-1: all), this one aside.</summary>
		public static List<long> Compared(IList<long> visitedNewestFirst, long here, int compared)
		{
			var list = new List<long>();
			if (visitedNewestFirst == null || compared == 0)
				return list;
			foreach (long id in visitedNewestFirst)
			{
				if (compared > 0 && list.Count >= compared)
					break;
				if (id != here && !list.Contains(id))
					list.Add(id);
			}

			return list;
		}

		public static string CategoryName(TradeCategory c)
		{
			switch (c)
			{
				case TradeCategory.ShipHauling:
					return "ship hauling";
				default:
					return c.ToString().ToLowerInvariant();
			}
		}

		/// <summary>A category named in chat: its name (case aside, "ship hauling" or "shiphauling"), or "buy", "sell",
		/// "hauling", "bounty"... False when unknown.</summary>
		public static bool TryParseCategory(string text, out TradeCategory c)
		{
			string t = (text ?? string.Empty).Trim().ToLowerInvariant().Replace(" ", string.Empty);
			switch (t)
			{
				case "buy":
				case "buying":
					c = TradeCategory.Buying;
					return true;
				case "sell":
				case "selling":
					c = TradeCategory.Selling;
					return true;
				case "delivery":
				case "deliveries":
					c = TradeCategory.Deliveries;
					return true;
				case "acquisition":
				case "acquisitions":
					c = TradeCategory.Acquisitions;
					return true;
				case "shiphauling":
				case "hauling":
				case "gridhauling":
					c = TradeCategory.ShipHauling;
					return true;
				case "combat":
				case "bounty":
				case "bounties":
				case "hunt":
					c = TradeCategory.Combat;
					return true;
				case "escort":
				case "escorts":
					c = TradeCategory.Escort;
					return true;
				case "find":
				case "search":
					c = TradeCategory.Find;
					return true;
				case "repair":
				case "repairs":
					c = TradeCategory.Repair;
					return true;
				case "salvage":
					c = TradeCategory.Salvage;
					return true;
				default:
					c = TradeCategory.Buying;
					return false;
			}
		}

		public static bool TryParseAuthority(string text, out AuthorityLevel a)
		{
			switch ((text ?? string.Empty).Trim().ToLowerInvariant())
			{
				case "off":
				case "no":
					a = AuthorityLevel.Off;
					return true;
				case "ask":
					a = AuthorityLevel.Ask;
					return true;
				case "auto":
				case "on":
					a = AuthorityLevel.Auto;
					return true;
				default:
					a = AuthorityLevel.Off;
					return false;
			}
		}

		/// <summary>
		/// <c>/hh broker ...</c>: changes <paramref name="a"/> as asked and returns the reply, or null when the words make
		/// no sense (the help is shown). Forms: nothing (show), "off" (everything off), "&lt;category&gt; &lt;level&gt;",
		/// "contracts &lt;level&gt;" (every contract category), "trade &lt;level&gt;" (buying and selling), "cap &lt;credits&gt;".
		/// </summary>
		public static string Apply(BrokerAuthority a, string args)
		{
			var words = (args ?? string.Empty).Trim().Split(Space, StringSplitOptions.RemoveEmptyEntries);
			if (words.Length == 0)
				return a.Describe();
			if (words.Length == 1 && string.Equals(words[0], "off", StringComparison.OrdinalIgnoreCase))
			{
				for (int i = 0; i < BrokerAuthority.Categories; i++)
					a.Set((TradeCategory)i, AuthorityLevel.Off);
				return a.Describe();
			}

			if (words.Length == 2 && string.Equals(words[0], "cap", StringComparison.OrdinalIgnoreCase))
			{
				long cap;
				if (!long.TryParse(words[1].Replace(",", string.Empty), NumberStyles.Integer, CultureInfo.InvariantCulture, out cap) || cap < 0)
					return null;
				a.Cap = Math.Min(cap, BrokerAuthority.MaxCap);
				return a.Describe();
			}

			AuthorityLevel level;
			if (words.Length < 2 || !TryParseAuthority(words[words.Length - 1], out level))
				return null;
			string what = string.Join(" ", words, 0, words.Length - 1);
			string w = what.ToLowerInvariant().Replace(" ", string.Empty);
			if (w == "contracts" || w == "contract")
			{
				for (int i = (int)TradeCategory.Deliveries; i < BrokerAuthority.Categories; i++)
					a.Set((TradeCategory)i, level);
				return a.Describe();
			}

			if (w == "trade" || w == "trading")
			{
				a.Set(TradeCategory.Buying, level);
				a.Set(TradeCategory.Selling, level);
				return a.Describe();
			}

			TradeCategory c;
			if (!TryParseCategory(what, out c))
				return null;
			a.Set(c, level);
			return a.Describe();
		}

		/// <summary>
		/// An item named in chat, matched against <paramref name="known"/> pairs of (definition id text, display name):
		/// the display name, or the subtype with its type word in either order ("iron ingot", "ingot iron"), or a
		/// subtype only one item has. Null when nothing or more than one matches.
		/// </summary>
		public static string MatchItem(string text, IEnumerable<KeyValuePair<string, string>> known)
		{
			string t = Squash(text);
			if (t.Length == 0 || known == null)
				return null;
			string bySubtype = null;
			int subtypeHits = 0;
			foreach (var kv in known)
			{
				string id = kv.Key ?? string.Empty;
				int slash = id.IndexOf('/');
				string type = slash > 0 ? id.Substring(0, slash).Replace("MyObjectBuilder_", string.Empty) : string.Empty;
				string sub = slash > 0 ? id.Substring(slash + 1) : id;
				if (Squash(kv.Value) == t || Squash(sub + type) == t || Squash(type + sub) == t)
					return id;
				if (Squash(sub) == t)
				{
					bySubtype = id;
					subtypeHits++;
				}
			}

			return subtypeHits == 1 ? bySubtype : null;
		}

		/// <summary>
		/// <c>/hh want ...</c>: changes the wish list as asked and returns the reply. Forms: nothing (show), "clear",
		/// "remove &lt;item&gt;", "&lt;item&gt; [N]" or "&lt;item&gt; keep N" (add, keeping N in stock: the base's stores at
		/// home, the vehicle away; without N an away team buys what one deal allows and a home broker none).
		/// </summary>
		public static string ApplyWants(Dictionary<string, int> wants, string args, IList<KeyValuePair<string, string>> known)
		{
			string a = (args ?? string.Empty).Trim();
			if (a.Length == 0)
				return DescribeWants(wants, known);
			if (string.Equals(a, "clear", StringComparison.OrdinalIgnoreCase))
			{
				wants.Clear();
				return DescribeWants(wants, known);
			}

			bool remove = StartsWithWord(a, "remove");
			string itemText = remove ? a.Substring(6).Trim() : a;
			int keep = 0;
			string id = null;
			if (!remove)
			{
				int at = itemText.LastIndexOf(" keep ", StringComparison.OrdinalIgnoreCase);
				int space = itemText.LastIndexOf(' ');
				int cut = at >= 0 ? at : space;
				int skip = at >= 0 ? 6 : 1;
				int n;
				if (cut > 0 && int.TryParse(itemText.Substring(cut + skip).Trim().Replace(",", string.Empty), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 0)
				{
					// A trailing number is the stock, unless the whole text names an item ("... 2").
					id = at >= 0 ? null : MatchItem(itemText, known);
					if (id == null)
					{
						keep = n;
						itemText = itemText.Substring(0, cut).Trim();
					}
				}
				else if (at >= 0)
				{
					return "Keep how many? For example: /hh want steel plate 500.";
				}
			}

			id = id ?? MatchItem(itemText, known);
			if (id == null)
				return NoSuchItem(itemText);
			if (remove)
				wants.Remove(id);
			else
				wants[id] = keep;
			return DescribeWants(wants, known);
		}

		/// <summary>
		/// <c>/hh sell ...</c>: changes the sell list as asked and returns the reply. Forms: nothing (show), "clear",
		/// "remove &lt;item&gt;", "&lt;item&gt; [keep N]" (add, keeping N in the cargo; 0 when left out).
		/// </summary>
		public static string ApplySells(Dictionary<string, int> sells, string args, IList<KeyValuePair<string, string>> known)
		{
			string a = (args ?? string.Empty).Trim();
			if (a.Length == 0)
				return DescribeSells(sells, known);
			if (string.Equals(a, "clear", StringComparison.OrdinalIgnoreCase))
			{
				sells.Clear();
				return DescribeSells(sells, known);
			}

			bool remove = StartsWithWord(a, "remove");
			string itemText = remove ? a.Substring(6).Trim() : a;
			int keep = 0;
			if (!remove)
			{
				int at = itemText.LastIndexOf(" keep ", StringComparison.OrdinalIgnoreCase);
				if (at >= 0)
				{
					if (!int.TryParse(itemText.Substring(at + 6).Trim().Replace(",", string.Empty), NumberStyles.Integer, CultureInfo.InvariantCulture, out keep) || keep < 0)
						return "Keep how many? For example: /hh sell ice keep 100.";
					itemText = itemText.Substring(0, at).Trim();
				}
			}

			string id = MatchItem(itemText, known);
			if (id == null)
				return NoSuchItem(itemText);
			if (remove)
				sells.Remove(id);
			else
				sells[id] = keep;
			return DescribeSells(sells, known);
		}

		public static string DescribeWants(Dictionary<string, int> wants, IList<KeyValuePair<string, string>> known)
		{
			if (wants == null || wants.Count == 0)
				return "Wish list: empty (the broker buys only the crew's needs).";
			var names = new List<string>();
			foreach (var kv in wants)
				names.Add(NameOf(kv.Key, known) + (kv.Value > 0 ? " (keep " + Count(kv.Value) + ")" : string.Empty));
			names.Sort(StringComparer.Ordinal);
			return "Wish list: " + string.Join(", ", names) + ".";
		}

		public static string DescribeSells(Dictionary<string, int> sells, IList<KeyValuePair<string, string>> known)
		{
			if (sells == null || sells.Count == 0)
				return "Sell list: empty.";
			var names = new List<string>();
			foreach (var kv in sells)
				names.Add(NameOf(kv.Key, known) + (kv.Value > 0 ? " (keep " + Count(kv.Value) + ")" : string.Empty));
			names.Sort(StringComparer.Ordinal);
			return "Sell list: " + string.Join(", ", names) + ".";
		}

		/// <summary>An item's display name from <paramref name="known"/>, else its subtype.</summary>
		public static string NameOf(string id, IList<KeyValuePair<string, string>> known)
		{
			if (known != null)
			{
				foreach (var kv in known)
				{
					if (kv.Key == id)
						return kv.Value;
				}
			}

			int slash = (id ?? string.Empty).IndexOf('/');
			return slash >= 0 ? id.Substring(slash + 1) : id ?? string.Empty;
		}

		/// <summary>A proposed deal (Ask authority), for the radio: what, how many, at what, and how to answer.</summary>
		public static string ProposalText(bool buying, string name, int amount, long unitPrice, string station)
		{
			return (buying ? "Buy " : "Sell ") + Count(amount) + " " + name + (buying ? " from " : " to ") + station + " at " + Credits(unitPrice)
				+ " each (" + Credits(unitPrice * amount) + ")? /hh deal yes or no.";
		}

		/// <summary>A proposed contract (Ask authority), for the radio.</summary>
		public static string ContractProposalText(string name, long reward, bool forLeader)
		{
			return "Take the contract \"" + name + "\" for " + Credits(reward) + (forLeader ? " in your name" : string.Empty) + "? /hh deal yes or no.";
		}

		public static string Credits(long amount)
		{
			return amount.ToString("N0", CultureInfo.InvariantCulture) + " SC";
		}

		private static string Count(int n)
		{
			return n.ToString("N0", CultureInfo.InvariantCulture);
		}

		private static string Percent(double share)
		{
			return Math.Round(share * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
		}

		private static bool StartsWithWord(string text, string word)
		{
			return text.Length > word.Length && text.StartsWith(word, StringComparison.OrdinalIgnoreCase) && text[word.Length] == ' ';
		}

		private static string NoSuchItem(string text)
		{
			return "No item is called \"" + text + "\": use its name as the game shows it, for example \"Iron Ingot\".";
		}

		private static string Squash(string s)
		{
			var sb = new StringBuilder();
			foreach (char ch in (s ?? string.Empty).ToLowerInvariant())
			{
				if (char.IsLetterOrDigit(ch))
					sb.Append(ch);
			}

			return sb.ToString();
		}
	}
}
