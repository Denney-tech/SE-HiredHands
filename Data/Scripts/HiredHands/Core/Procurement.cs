using System;
using System.Collections.Generic;
using System.Globalization;

namespace HiredHands.Core
{
	/// <summary>
	/// Ordering for a base (Phase 14 home duties; user, 2026-12-06). A posted broker on duty orders its base's needs and
	/// its wish list from the nearest station, of any NPC faction not hostile to its own, that has the item in stock.
	/// The goods appear in the post grid's cargo after a delay set by distance; the stock is held when the order is
	/// placed, and the goods and the delivery fee are paid on arrival. When no broker is on duty in the faction, the chef
	/// orders meals, the Agronomist seeds and the quartermaster kit supplies, without haggling and at double the fee.
	/// Buying stays at or under cost (<see cref="Brokerage.BuysAt"/>), as on away teams.
	/// </summary>
	public static class Procurement
	{
		public const string OrderedEvent = "ordered";
		public const string DeliveredEvent = "delivered";
		public const string NoStationEvent = "no-station";
		public const string NoRoomEvent = "no-room";

		/// <summary>The default delivery fee: this share of the goods (user: 5%) ...</summary>
		public const int FeePercent = 5;

		/// <summary>... plus this many credits a kilometre (user: 1 SC).</summary>
		public const int FeePerKm = 1;

		/// <summary>The default delay: this many seconds (user: 1 minute) ...</summary>
		public const int BaseSeconds = 60;

		/// <summary>... plus a minute for each this many kilometres (user: 50 km; no cap).</summary>
		public const int KmPerMinute = 50;

		/// <summary>How many times a broker's fee others pay.</summary>
		public const int OthersFeeFactor = 2;

		/// <summary>How long before an item proposed on Ask is proposed again (user: at most every 10 minutes).</summary>
		public const double AskAgainSeconds = 600;

		/// <summary>How long a delivery that finds no room in the cargo waits before it goes back to the station.</summary>
		public const double RoomWaitSeconds = 600;

		/// <summary>Whether a crew member of the role orders anything for its base: brokers, chefs, quartermasters and
		/// the farmer tier that plans (the Agronomist).</summary>
		public static bool Orders(CrewRole role, bool plans)
		{
			return role == CrewRole.Broker || role == CrewRole.Chef || role == CrewRole.Quartermaster || (role == CrewRole.Farmer && plans);
		}

		/// <summary>Whether the role orders that kind of thing: a broker everything, the others their own supplies.</summary>
		public static bool Orders(CrewRole role, bool plans, OrderKind kind)
		{
			switch (role)
			{
				case CrewRole.Broker: return true;
				case CrewRole.Chef: return kind == OrderKind.Meals;
				case CrewRole.Quartermaster: return kind == OrderKind.Kit;
				case CrewRole.Farmer: return plans && kind == OrderKind.Seeds;
				default: return false;
			}
		}

		/// <summary>Whether a crew member orders now: a broker always, another only when no broker is on duty in the
		/// faction (it leaves ordering to the broker).</summary>
		public static bool OrdersNow(CrewRole role, bool brokerOnDuty)
		{
			return role == CrewRole.Broker || !brokerOnDuty;
		}

		/// <summary>What the orderer haggles off: a broker its tier's share, others nothing.</summary>
		public static int HagglePercent(CrewRole role, int tierPercent)
		{
			return role == CrewRole.Broker ? Math.Max(0, tierPercent) : 0;
		}

		/// <summary>The delivery fee: <paramref name="feePercent"/> of the goods plus <paramref name="perKm"/> a
		/// kilometre, each rounded up; double for anyone but a broker.</summary>
		public static long Fee(long goods, double km, int feePercent, int perKm, bool other)
		{
			long fee = (long)Math.Ceiling(Math.Max(0, goods) * Math.Max(0, feePercent) / 100.0) + (long)Math.Ceiling(Math.Max(0, km) * Math.Max(0, perKm));
			return other ? fee * OthersFeeFactor : fee;
		}

		/// <summary>What an order costs on delivery: the goods and the fee.</summary>
		public static long Total(long amount, long unitPrice, double km, int feePercent, int perKm, bool other)
		{
			long goods = Math.Max(0, amount) * Math.Max(0, unitPrice);
			return goods + Fee(goods, km, feePercent, perKm, other);
		}

		/// <summary>How long a delivery takes: <paramref name="baseSeconds"/> plus a minute per
		/// <paramref name="kmPerMinute"/> kilometres.</summary>
		public static double DeliverySeconds(double km, int baseSeconds, int kmPerMinute)
		{
			return Math.Max(0, baseSeconds) + (60.0 * Math.Max(0, km) / Math.Max(1, kmPerMinute));
		}

		/// <summary>How many to order: what is wanted, in stock and fits, with the goods and the fee within the cap and
		/// the balance.</summary>
		public static int OrderAmount(int wanted, int inStore, int fits, long unitPrice, double km, int feePercent, int perKm, bool other, long cap, long balance)
		{
			if (unitPrice <= 0)
				return 0;
			long n = Math.Min(Math.Min(wanted, inStore), fits);
			long budget = Math.Min(cap, balance);
			if (n <= 0 || budget <= 0)
				return 0;
			int factor = other ? OthersFeeFactor : 1;
			double perUnit = unitPrice * (1 + (factor * Math.Max(0, feePercent) / 100.0));
			long guess = (long)Math.Floor((budget - Fee(0, km, 0, perKm, other)) / perUnit);
			n = Math.Min(n, Math.Max(0, guess));

			// The estimate ignores rounding, so step down until it fits.
			while (n > 0 && Total(n, unitPrice, km, feePercent, perKm, other) > budget)
				n--;
			return (int)n;
		}

		/// <summary>What a stock lacks: the target, less what is stored and what is on its way.</summary>
		public static int Lacking(int target, int stored, int coming)
		{
			return Math.Max(0, target - Math.Max(0, stored) - Math.Max(0, coming));
		}

		/// <summary>How many of a wish-list item to buy: up to its stock (<paramref name="target"/>) when it has one;
		/// without one, on an away team as much as one deal allows (<see cref="int.MaxValue"/>), at home nothing.</summary>
		public static int WishWanted(int target, int held, bool home)
		{
			if (target <= 0)
				return home ? 0 : int.MaxValue;
			return Lacking(target, held, 0);
		}

		/// <summary>The meals worth buying, best first: meals crew eat whole at the food threshold, then the most value
		/// for the credits (by each item's cost in <paramref name="costs"/>), then the id. Meals without a cost or value
		/// are left out.</summary>
		public static List<string> RankMeals(IList<ItemEffect> meals, IDictionary<string, int> costs, double foodThreshold)
		{
			var list = new List<ItemEffect>();
			if (meals != null)
			{
				foreach (var m in meals)
				{
					if (m != null && Cooking.Value(m) > 0 && CostOf(costs, m.Id) > 0)
						list.Add(m);
				}
			}

			list.Sort((a, b) =>
			{
				bool wa = Cooking.EatenWhole(a, foodThreshold);
				bool wb = Cooking.EatenWhole(b, foodThreshold);
				if (wa != wb)
					return wa ? -1 : 1;
				int c = (Cooking.Value(b) / CostOf(costs, b.Id)).CompareTo(Cooking.Value(a) / CostOf(costs, a.Id));
				return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
			});
			var ids = new List<string>();
			foreach (var m in list)
				ids.Add(m.Id);
			return ids;
		}

		/// <summary>
		/// The ingredient to order so a chef can cook (stations sell no produce, but raw meat): of the meal recipes by run
		/// value, the first whose other ingredients the stores hold for a run while one lacks, when a station offers that
		/// one as it is, or as the only input of the recipe that makes it (raw meat for cooked meat). How many: what
		/// the runs for <paramref name="meals"/> meals lack, as far as the other ingredients go. Null when none.
		/// </summary>
		public static KeyValuePair<string, int>? MissingIngredient(IList<Recipe> recipes, Dictionary<string, int> stores, ICollection<string> offered, int meals, double foodThreshold)
		{
			if (recipes == null || offered == null || meals <= 0)
				return null;
			var sorted = new List<Recipe>(recipes);
			sorted.Sort((a, b) =>
			{
				int c = Cooking.RunValue(b, foodThreshold).CompareTo(Cooking.RunValue(a, foodThreshold));
				return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
			});
			foreach (var r in sorted)
			{
				if (Cooking.RunValue(r, foodThreshold) <= 0 || r.Inputs.Count == 0)
					continue;
				int want = Cooking.RunsFor(meals, r);
				foreach (var lacking in r.Inputs)
				{
					int runs = want;
					foreach (var other in r.Inputs)
					{
						if (other.Key != lacking.Key)
							runs = Math.Min(runs, CountOf(stores, other.Key) / Math.Max(1, other.Value));
					}

					int lack = (lacking.Value * runs) - CountOf(stores, lacking.Key);
					if (runs < 1 || lack <= 0)
						continue;
					if (offered.Contains(lacking.Key))
						return new KeyValuePair<string, int>(lacking.Key, lack);
					var raw = MadeFrom(recipes, lacking.Key, lack, offered);
					if (raw != null)
						return raw;
				}
			}

			return null;
		}

		/// <summary>"Order 10 Medkit from Trader Base (52 km) at 95 SC each and 120 SC delivery, 1,070 SC on arrival in
		/// about 3 min? /hh deal yes or no."</summary>
		public static string ProposalText(string name, int amount, long unitPrice, long fee, string station, double km, double seconds)
		{
			return "Order " + Count(amount) + " " + name + " from " + station + " (" + Km(km) + ") at " + Brokerage.Credits(unitPrice) + " each and "
				+ Brokerage.Credits(fee) + " delivery, " + Brokerage.Credits((unitPrice * amount) + fee) + " on arrival " + Eta(seconds) + "? /hh deal yes or no.";
		}

		/// <summary>"10 Medkit from Trader Base, 1,070 SC on arrival in about 3 min".</summary>
		public static string OrderedText(string name, int amount, long total, string station, double seconds)
		{
			return Count(amount) + " " + name + " from " + station + ", " + Brokerage.Credits(total) + " on arrival " + Eta(seconds);
		}

		/// <summary>"10 Medkit from Trader Base for 1,070 SC".</summary>
		public static string DeliveredText(string name, int amount, long total, string station)
		{
			return Count(amount) + " " + name + " from " + station + " for " + Brokerage.Credits(total);
		}

		/// <summary>"in about 3 min", or "within a minute".</summary>
		public static string Eta(double seconds)
		{
			if (seconds < 60)
				return "within a minute";
			return "in about " + ((int)Math.Ceiling(seconds / 60)).ToString(CultureInfo.InvariantCulture) + " min";
		}

		private static KeyValuePair<string, int>? MadeFrom(IList<Recipe> recipes, string item, int lack, ICollection<string> offered)
		{
			foreach (var maker in recipes)
			{
				if (maker.Meal == null || maker.Meal.Id != item || maker.Inputs.Count != 1)
					continue;
				foreach (var input in maker.Inputs)
				{
					if (!offered.Contains(input.Key))
						continue;
					int runs = (lack + Math.Max(1, maker.Amount) - 1) / Math.Max(1, maker.Amount);
					return new KeyValuePair<string, int>(input.Key, runs * Math.Max(1, input.Value));
				}
			}

			return null;
		}

		private static int CountOf(Dictionary<string, int> stores, string id)
		{
			int n;
			return stores != null && stores.TryGetValue(id, out n) ? Math.Max(0, n) : 0;
		}

		private static double CostOf(IDictionary<string, int> costs, string id)
		{
			int n;
			return costs != null && id != null && costs.TryGetValue(id, out n) ? n : 0;
		}

		private static string Count(int n)
		{
			return n.ToString("N0", CultureInfo.InvariantCulture);
		}

		private static string Km(double km)
		{
			return km < 1 ? "under 1 km" : ((long)Math.Round(km)).ToString("N0", CultureInfo.InvariantCulture) + " km";
		}
	}
}
