using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>The Broker (Phase 14): authority and its codec, lists, haggling, deals and tips, amounts, contract
    /// categories, chat commands and the role's tiers.</summary>
    public static class BrokerChecks
    {
        private static readonly List<KeyValuePair<string, string>> Known = new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("MyObjectBuilder_Ingot/Iron", "Iron Ingot"),
            new KeyValuePair<string, string>("MyObjectBuilder_Ore/Iron", "Iron Ore"),
            new KeyValuePair<string, string>("MyObjectBuilder_Ore/Ice", "Ice"),
            new KeyValuePair<string, string>("MyObjectBuilder_Component/SteelPlate", "Steel Plate"),
        };

        public static void Run()
        {
            Check.Section("broker");
            Authority();
            Lists();
            Prices();
            TipsAndAmounts();
            Contracts();
            Role();
            HomeOrders();
            Ordering();
            Screen();
        }

        private static void Authority()
        {
            var a = new BrokerAuthority();
            Check.That(!a.AnyOn && a.Cap == BrokerAuthority.DefaultCap, "a new broker has everything off and the default cap");
            Check.Equal("0000000000|50000", a.Encode(), "its text form");
            Check.Equal("everything off; cap 50,000 SC", a.Describe(), "described");
            Check.Equal("buying auto; cap 50,000 SC", Brokerage.Apply(a, "buying auto"), "/hh broker buying auto");
            Check.Equal(AuthorityLevel.Auto, a.Of(TradeCategory.Buying), "sets buying");
            Brokerage.Apply(a, "ship hauling ask");
            Check.Equal(AuthorityLevel.Ask, a.Of(TradeCategory.ShipHauling), "a two-word category");
            Brokerage.Apply(a, "bounty auto");
            Check.Equal(AuthorityLevel.Auto, a.Of(TradeCategory.Combat), "an alias (bounty: combat)");
            Brokerage.Apply(a, "cap 12,500");
            Check.Equal(12500L, a.Cap, "a cap with a thousands comma");
            var back = BrokerAuthority.Parse(a.Encode());
            Check.Equal(a.Encode(), back.Encode(), "the text form reads back");
            Brokerage.Apply(a, "contracts ask");
            Check.That(Enumerable.Range((int)TradeCategory.Deliveries, 8).All(i => a.Of((TradeCategory)i) == AuthorityLevel.Ask) && a.Of(TradeCategory.Buying) == AuthorityLevel.Auto,
                "contracts sets every contract category, not trading");
            Brokerage.Apply(a, "trade off");
            Check.That(a.Of(TradeCategory.Buying) == AuthorityLevel.Off && a.Of(TradeCategory.Selling) == AuthorityLevel.Off, "trade sets buying and selling");
            Brokerage.Apply(a, "off");
            Check.That(!a.AnyOn && a.Cap == 12500, "off turns everything off and keeps the cap");
            Check.That(Brokerage.Apply(a, "piracy auto") == null && Brokerage.Apply(a, "buying maybe") == null && Brokerage.Apply(a, "cap -5") == null,
                "unknown words get null (the help)");
            Check.That(Brokerage.Apply(a, string.Empty).StartsWith("everything off"), "no words show the authority");
            var bad = BrokerAuthority.Parse("29x|abc");
            Check.That(bad.Of(TradeCategory.Buying) == AuthorityLevel.Auto && bad.Of(TradeCategory.Selling) == AuthorityLevel.Off && bad.Cap == BrokerAuthority.DefaultCap,
                "a damaged text form reads what it can");
            Check.Equal(BrokerAuthority.DefaultCap, BrokerAuthority.Parse(string.Empty).Cap, "an empty one is the default");
            Check.Equal(BrokerAuthority.MaxCap, BrokerAuthority.Parse("0|99999999999999").Cap, "a cap is limited");
        }

        private static void Lists()
        {
            Check.Equal("MyObjectBuilder_Ingot/Iron", Brokerage.MatchItem("iron ingot", Known), "an item by its display name");
            Check.Equal("MyObjectBuilder_Ingot/Iron", Brokerage.MatchItem("Ingot Iron", Known), "by type and subtype");
            Check.Equal("MyObjectBuilder_Ore/Ice", Brokerage.MatchItem("ice", Known), "by a name");
            Check.Equal("MyObjectBuilder_Component/SteelPlate", Brokerage.MatchItem("steelplate", Known), "by a subtype only one item has");
            Check.That(Brokerage.MatchItem("iron", Known) == null, "an ambiguous subtype matches nothing");
            Check.That(Brokerage.MatchItem("unobtainium", Known) == null && Brokerage.MatchItem(string.Empty, Known) == null, "unknown or empty matches nothing");

            var wants = new Dictionary<string, int>();
            Check.Equal("Wish list: Iron Ingot.", Brokerage.ApplyWants(wants, "iron ingot", Known), "/hh want adds");
            Brokerage.ApplyWants(wants, "iron ingot", Known);
            Check.Equal(1, wants.Count, "only once");
            Check.Equal("Wish list: Iron Ingot, Steel Plate (keep 500).", Brokerage.ApplyWants(wants, "steel plate 500", Known), "/hh want <item> N sets the stock to keep (user, 2026-12-06)");
            Brokerage.ApplyWants(wants, "ice keep 1,000", Known);
            Check.Equal(1000, wants["MyObjectBuilder_Ore/Ice"], "or with keep and a thousands comma");
            Check.That(Brokerage.ApplyWants(wants, "ice keep lots", Known).StartsWith("Keep how many"), "a bad stock is refused");
            Check.Equal("MyObjectBuilder_Component/SteelPlate=500;MyObjectBuilder_Ingot/Iron=0;MyObjectBuilder_Ore/Ice=1000", TradeLists.EncodeWants(wants), "the wish list's text form");
            var wb = TradeLists.ParseWants(TradeLists.EncodeWants(wants));
            Check.That(wb.Count == 3 && wb["MyObjectBuilder_Component/SteelPlate"] == 500, "reads back");
            var old = TradeLists.ParseWants("MyObjectBuilder_Ore/Ice;MyObjectBuilder_Ingot/Iron");
            Check.That(old.Count == 2 && old.Values.All(v => v == 0), "an older list of bare ids reads as items without a stock");
            Brokerage.ApplyWants(wants, "remove iron ingot", Known);
            Brokerage.ApplyWants(wants, "remove ice", Known);
            Check.That(wants.Count == 1 && wants.Keys.Single().EndsWith("SteelPlate"), "remove takes one off");
            Check.That(Brokerage.ApplyWants(wants, "gold dust", Known).StartsWith("No item"), "an unknown item is refused");
            Brokerage.ApplyWants(wants, "clear", Known);
            Check.That(wants.Count == 0 && Brokerage.ApplyWants(wants, string.Empty, Known).StartsWith("Wish list: empty"), "clear empties it");

            var sells = new Dictionary<string, int>();
            Check.Equal("Sell list: Ice (keep 100).", Brokerage.ApplySells(sells, "ice keep 100", Known), "/hh sell with a reserve");
            Brokerage.ApplySells(sells, "iron ore", Known);
            Check.Equal(0, sells["MyObjectBuilder_Ore/Iron"], "no reserve when left out");
            Check.Equal("MyObjectBuilder_Ore/Ice=100;MyObjectBuilder_Ore/Iron=0", TradeLists.EncodeSells(sells), "the sell list's text form");
            var sb = TradeLists.ParseSells(TradeLists.EncodeSells(sells));
            Check.That(sb.Count == 2 && sb["MyObjectBuilder_Ore/Ice"] == 100, "reads back");
            Check.That(Brokerage.ApplySells(sells, "ice keep lots", Known).StartsWith("Keep how many"), "a bad reserve is refused");
            Brokerage.ApplySells(sells, "remove ice", Known);
            Check.That(!sells.ContainsKey("MyObjectBuilder_Ore/Ice"), "remove takes one off");
            Check.That(TradeLists.ParseSells("a=-5;;b").Count == 2 && TradeLists.ParseSells("a=-5")["a"] == 0, "a damaged sell list reads what it can");
        }

        private static void Prices()
        {
            Check.Equal(950L, Brokerage.Haggled(1000, 5, true), "a Middleman buys 5% under");
            Check.Equal(1150L, Brokerage.Haggled(1000, 15, false), "an Arbitrageur sells 15% over");
            Check.Equal(1000L, Brokerage.Haggled(1000, 0, true), "no haggling, the store's price");
            Check.That(Brokerage.BuysAt(90, 100) && Brokerage.BuysAt(100, 100) && !Brokerage.BuysAt(101, 100) && !Brokerage.BuysAt(50, 0), "buys only at or under cost");
            Check.That(Brokerage.SellsAt(100, 100) && Brokerage.SellsAt(130, 100) && !Brokerage.SellsAt(99, 100), "sells only at or over cost");
            Check.Near(0.15f, (float)Brokerage.Margin(Offer("Ice", 85, 100, 10)), 1e-6f, "an offer at 0.85x cost is 15% under");
            Check.Near(0.10f, (float)Brokerage.Margin(Order("Ice", 110, 100, 10)), 1e-6f, "an order at 1.1x cost is 10% over");
            Check.That(Brokerage.Margin(Offer("Ice", 135, 100, 10)) < 0, "an offer over cost is no deal");
        }

        private static void TipsAndAmounts()
        {
            var here = new List<StorePrice>
            {
                Offer("Ice", 85, 100, 500),
                Offer("Iron Ingot", 95, 100, 50),
                Offer("Steel Plate", 130, 100, 50),
                Order("Gold Ingot", 108, 100, 20),
                Order("Silver Ingot", 105, 100, 0),
            };
            var tips = Brokerage.Tips(here, null, 3);
            Check.That(tips.Count == 3 && tips[0].Here.Name == "Ice" && tips[1].Here.Name == "Gold Ingot" && tips[2].Here.Name == "Iron Ingot",
                "tips: the best three deals against cost, best first");
            Check.That(tips.All(t => t.Here.Name != "Steel Plate" && t.Here.Name != "Silver Ingot"), "no tip for a poor price or an empty order");
            Check.Equal("Ice for sale here 15% under cost: 85 SC each, 500 in stock", Brokerage.TipText(tips[0]), "a tip in words");
            Check.Equal("Gold Ingot wanted here 8% over cost: 108 SC each, for 20", Brokerage.TipText(tips[1]), "an order tip in words");

            var there = new List<StorePrice> { Order("Steel Plate", 160, 100, 30), Offer("Gold Ingot", 90, 100, 5) };
            there[0].Station = "Tradepost A";
            there[1].Station = "Tradepost A";
            var cross = Brokerage.Tips(here, there, 5);
            var plate = cross.First(t => t.Here.Name == "Steel Plate");
            Check.That(plate.There != null && plate.Margin > 0.2, "an offer here under an order elsewhere is a deal");
            Check.Equal("Steel Plate for sale here at 130 SC; Tradepost A pays 160 SC (23% more)", Brokerage.TipText(plate), "a cross-station tip in words");
            var gold = cross.Where(t => t.Here.Name == "Gold Ingot").ToList();
            Check.That(gold.Count == 1 && gold[0].There != null, "one tip per item: the better of the two");

            Check.Equal(10, Brokerage.BuyAmount(10, 500, 100, 95, 50000, 1000000), "buy what is wanted");
            Check.Equal(5, Brokerage.BuyAmount(10, 5, 100, 95, 50000, 1000000), "no more than the store has");
            Check.Equal(3, Brokerage.BuyAmount(10, 500, 3, 95, 50000, 1000000), "no more than fits");
            Check.Equal(5, Brokerage.BuyAmount(10, 500, 100, 100, 500, 1000000), "no more than the cap pays for");
            Check.Equal(2, Brokerage.BuyAmount(10, 500, 100, 100, 50000, 250), "no more than the balance pays for");
            Check.Equal(0, Brokerage.BuyAmount(10, 500, 100, 0, 50000, 250), "nothing at no price");
            Check.Equal(40, Brokerage.SellAmount(140, 100, 500, 50, 50000, 1000000), "sell above the reserve");
            Check.Equal(20, Brokerage.SellAmount(140, 100, 20, 50, 50000, 1000000), "no more than the order takes");
            Check.Equal(10, Brokerage.SellAmount(140, 100, 500, 50, 500, 1000000), "no more than the cap");
            Check.Equal(0, Brokerage.SellAmount(90, 100, 500, 50, 50000, 1000000), "nothing under the reserve");
            Check.Equal(6, Brokerage.Need(2, 4, 2), "the crew's kits less the stores");
            Check.Equal(0, Brokerage.Need(2, 4, 20), "nothing when stocked");

            var visited = new List<long> { 5, 7, 9, 11, 13 };
            Check.That(Brokerage.Compared(visited, 7, 0).Count == 0, "a Middleman compares with no other station");
            Check.That(Brokerage.Compared(visited, 7, 3).SequenceEqual(new long[] { 5, 9, 11 }), "a Broker with the 3 most recent, this one aside");
            Check.Equal(4, Brokerage.Compared(visited, 7, -1).Count, "an Arbitrageur with all");
        }

        private static void Contracts()
        {
            Check.Equal(TradeCategory.Deliveries, Brokerage.ContractCategory("Deliver_Small"), "Deliver_* is a delivery");
            Check.Equal(TradeCategory.Acquisitions, Brokerage.ContractCategory("ObtainAndDeliver_Ore"), "ObtainAndDeliver is an acquisition");
            Check.Equal(TradeCategory.Acquisitions, Brokerage.ContractCategory("BulkAcquisition_Ingots"), "so is BulkAcquisition");
            Check.Equal(TradeCategory.ShipHauling, Brokerage.ContractCategory("GridHauling_Medium"), "GridHauling is ship hauling");
            Check.Equal(TradeCategory.Combat, Brokerage.ContractCategory("PvEBounty_Pirates"), "a bounty is combat");
            Check.Equal(TradeCategory.Combat, Brokerage.ContractCategory("Hunt"), "a hunt too");
            Check.Equal(TradeCategory.Escort, Brokerage.ContractCategory("Escort"), "escort");
            Check.Equal(TradeCategory.Find, Brokerage.ContractCategory("Find"), "find");
            Check.Equal(TradeCategory.Repair, Brokerage.ContractCategory("Repair"), "repair");
            Check.Equal(TradeCategory.Salvage, Brokerage.ContractCategory("SalvageWreck"), "salvage");
            Check.That(Brokerage.ContractCategory("Mystery") == null, "an unknown type isn't taken");
            Check.That(Brokerage.BrokerHolds(TradeCategory.Deliveries) && Brokerage.BrokerHolds(TradeCategory.Acquisitions) && !Brokerage.BrokerHolds(TradeCategory.Combat)
                && !Brokerage.BrokerHolds(TradeCategory.ShipHauling), "the broker holds deliveries and acquisitions; the rest are the leader's");
            Check.Equal(12000L, Brokerage.Reward(10000, 20), "a Broker's reward bonus");
            Check.That(Brokerage.WorthFilling(1200, 10, 100, 110) && !Brokerage.WorthFilling(1000, 10, 100, 110), "an acquisition is filled only when it beats the best order");
            Check.Equal(14300L, Brokerage.ArrangedReward(110, 100, 30), "an arranged deal: the order price plus 30%");
            Check.Equal("Buy 10 Ice from Tradepost A at 95 SC each (950 SC)? /hh deal yes or no.", Brokerage.ProposalText(true, "Ice", 10, 95, "Tradepost A"), "a proposed purchase");
            Check.That(Brokerage.ContractProposalText("Bounty: pirates", 24000, true).Contains("in your name"), "a contract taken in the leader's name says so");
        }

        private static void Role()
        {
            Check.That(Brokerage.BrokerHolds(TradeCategory.Acquisitions, 900000, 50000) && !Brokerage.BrokerHolds(TradeCategory.Acquisitions, 990000, 10000)
                && !Brokerage.BrokerHolds(TradeCategory.Combat, 10, 0),
                "a broker holds its own contracts only under a million with the deposit (the game's achievement check throws for a bot's account)");
            var s = Settings.Defaults();
            var tiers = s.Role(CrewRole.Broker).Tiers;
            Check.That(tiers.Select(t => t.Name).SequenceEqual(new[] { "Middleman", "Broker", "Arbitrageur" }), "the Broker's tiers (user, 2026-12-06)");
            Check.That(tiers.Select(t => t.Price).SequenceEqual(new[] { 20000, 40000, 80000 }), "priced 20k / 40k / 80k");
            Check.That(tiers.Select(t => t.HagglePercent).SequenceEqual(new[] { 5, 10, 15 }), "haggling 5 / 10 / 15%");
            Check.That(tiers.Select(t => t.ContractBonusPercent).SequenceEqual(new[] { 10, 20, 30 }), "contract bonus 10 / 20 / 30%");
            Check.That(tiers.Select(t => t.StationsCompared).SequenceEqual(new[] { 0, 3, -1 }), "comparing 0 / 3 / all stations");
            Check.That(!tiers[0].Plans && !tiers[1].Plans && tiers[2].Plans, "only the Arbitrageur arranges deals");
            Check.That(PostRules.MayPost(CrewRole.Broker, PostKind.Trade) && !PostRules.MayPost(CrewRole.Broker, PostKind.Cargo) && PostRules.MayPost(CrewRole.Security, PostKind.Trade),
                "a broker posts at a trade block; a guard may too");

            var r = new CrewRecord { Id = "b1", Name = "B", FactionId = 5, Role = CrewRole.Broker, Tier = 2, Authority = "2100000000|9000", Wants = "MyObjectBuilder_Ore/Ice", Sells = "MyObjectBuilder_Ore/Iron=5" };
            var back = RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { r })).Single();
            Check.That(back.Authority == r.Authority && back.Wants == r.Wants && back.Sells == r.Sells, "the record keeps authority and lists");
            var a = CrewAssignment.From(back, s, Routine.Duty);
            Check.That(a.Authority == r.Authority && a.Wants == r.Wants && a.Sells == r.Sells && a.HagglePercent == 15 && a.ContractBonusPercent == 30 && a.StationsCompared == -1 && a.Plans,
                "the assignment carries them and the tier's numbers");
            a.IdentityId = 42;
            var p = PluginProtocol.Parse(PluginProtocol.Assign(a)).Assignment;
            Check.That(p.Authority == a.Authority && p.Sells == a.Sells && p.HagglePercent == 15 && p.StationsCompared == -1, "and the protocol");
            var notBroker = CrewAssignment.From(new CrewRecord { Id = "f", Name = "F", FactionId = 1, Role = CrewRole.Farmer, Authority = "2222222222|1" }, s, Routine.Duty);
            Check.Equal(string.Empty, notBroker.Authority, "a farmer below the planning tier carries no authority");
            var chef = CrewAssignment.From(new CrewRecord { Id = "c", Name = "C", FactionId = 1, Role = CrewRole.Chef, Authority = "2000000000|1", Wants = "x" }, s, Routine.Duty);
            Check.That(chef.Authority == "2000000000|1" && chef.Wants == string.Empty, "a chef's carries its ordering authority, not lists");
            Check.That(a.DeliveryFeePercent == 5 && a.DeliveryFeePerKm == 1 && a.DeliveryBaseSeconds == 60 && a.DeliveryKmPerMinute == 50, "the assignment carries the delivery settings");
            Check.That(p.DeliveryFeePercent == 5 && p.DeliveryFeePerKm == 1 && p.DeliveryBaseSeconds == 60 && p.DeliveryKmPerMinute == 50, "and the protocol");
            var d = PluginProtocol.Parse(PluginProtocol.DealAnswer(42, true));
            Check.That(d.Kind == PluginMessageKind.DealAnswer && d.IdentityId == 42 && d.Ordered, "a deal answer reaches the plugin");
            Check.That(Rules.BrokerProblem(r, 5, true) == null && Rules.BrokerProblem(new CrewRecord { FactionId = 5, Role = CrewRole.Chef }, 5, true) != null,
                "only a broker's authority can be set");
            string rest;
            Check.That(ChatCommands.TryParseWord("broker cap 500", ChatCommands.Broker, out rest) && rest == "cap 500", "/hh broker words");
            Check.That(ChatCommands.TryParseWord("sell", ChatCommands.Sell, out rest) && rest == string.Empty, "/hh sell alone");
            Check.That(!ChatCommands.TryParseWord("seller", ChatCommands.Sell, out rest), "not a longer word");
            var req = MessageCodec.Decode(MessageCodec.EncodeRequest(new Request { Kind = RequestKind.DealAnswer, Flag = true })) as Request;
            Check.That(req != null && req.Kind == RequestKind.DealAnswer && req.Flag, "the deal answer request round-trips");
        }

        /// <summary>Remote orders for a base (Phase 14 home duties; user, 2026-12-06).</summary>
        private static void HomeOrders()
        {
            Check.That(Procurement.Orders(CrewRole.Broker, false) && Procurement.Orders(CrewRole.Chef, false) && Procurement.Orders(CrewRole.Quartermaster, false)
                && Procurement.Orders(CrewRole.Farmer, true) && !Procurement.Orders(CrewRole.Farmer, false) && !Procurement.Orders(CrewRole.Engineer, true),
                "brokers, chefs, quartermasters and Agronomists order");
            Check.That(Procurement.Orders(CrewRole.Chef, false, OrderKind.Meals) && !Procurement.Orders(CrewRole.Chef, false, OrderKind.Kit)
                && Procurement.Orders(CrewRole.Quartermaster, false, OrderKind.Kit) && !Procurement.Orders(CrewRole.Quartermaster, false, OrderKind.Wish)
                && Procurement.Orders(CrewRole.Farmer, true, OrderKind.Seeds) && Procurement.Orders(CrewRole.Broker, false, OrderKind.Wish),
                "each orders its own supplies; the broker everything");
            Check.That(Procurement.OrdersNow(CrewRole.Broker, true) && !Procurement.OrdersNow(CrewRole.Chef, true) && Procurement.OrdersNow(CrewRole.Chef, false),
                "the others leave ordering to a broker on duty");
            Check.That(Procurement.HagglePercent(CrewRole.Broker, 10) == 10 && Procurement.HagglePercent(CrewRole.Chef, 10) == 0, "only a broker haggles");

            Check.Equal(150L, Procurement.Fee(1000, 100, 5, 1, false), "the fee: 5% of the goods and 1 SC a km");
            Check.Equal(300L, Procurement.Fee(1000, 100, 5, 1, true), "double for the others");
            Check.Equal(2L, Procurement.Fee(10, 0.2, 5, 1, false), "rounded up");
            Check.Equal(1150L, Procurement.Total(10, 100, 100, 5, 1, false), "the total paid on arrival");
            Check.Near(180f, (float)Procurement.DeliverySeconds(100, 60, 50), 0.001f, "the delay: a minute and a minute per 50 km");
            Check.Near(6060f, (float)Procurement.DeliverySeconds(5000, 60, 50), 0.001f, "with no cap");

            Check.Equal(9, Procurement.OrderAmount(20, 100, 100, 100, 100, 5, 1, false, 1100, 1000000), "an order stays within the cap with its fee (9 x 100 + 145)");
            Check.Equal(5, Procurement.OrderAmount(5, 100, 100, 100, 100, 5, 1, false, 100000, 1000000), "no more than wanted");
            Check.Equal(3, Procurement.OrderAmount(20, 3, 100, 100, 0, 5, 1, false, 100000, 1000000), "or in stock");
            Check.Equal(2, Procurement.OrderAmount(20, 100, 2, 100, 0, 5, 1, false, 100000, 1000000), "or fits");
            Check.Equal(0, Procurement.OrderAmount(20, 100, 100, 100, 100, 5, 1, false, 100000, 150), "nothing when the balance can't pay even one with the fee");
            int n = Procurement.OrderAmount(100000, 100000, 100000, 37, 123.4, 7, 3, true, 54321, 1000000);
            Check.That(Procurement.Total(n, 37, 123.4, 7, 3, true) <= 54321 && Procurement.Total(n + 1, 37, 123.4, 7, 3, true) > 54321, "the most that fits the budget (" + n + ")");

            Check.Equal(0, Procurement.Lacking(10, 6, 4), "what is on its way counts");
            Check.Equal(3, Procurement.Lacking(10, 6, 1), "short by the rest");
            Check.Equal(int.MaxValue, Procurement.WishWanted(0, 50, false), "a wish without a stock: as much as a deal allows away");
            Check.Equal(0, Procurement.WishWanted(0, 50, true), "and nothing at home");
            Check.Equal(450, Procurement.WishWanted(500, 50, true), "with a stock, up to it");

            Check.Equal("Order 10 Medkit from Traders (52 km) at 95 SC each and 147 SC delivery, 1,097 SC on arrival in about 3 min? /hh deal yes or no.",
                Procurement.ProposalText("Medkit", 10, 95, 147, "Traders", 52.4, 122), "the proposal for the radio");
            Check.Equal("10 Medkit from Traders, 1,097 SC on arrival within a minute", Procurement.OrderedText("Medkit", 10, 1097, "Traders", 30), "the order");
            Check.Equal("10 Medkit from Traders for 1,097 SC", Procurement.DeliveredText("Medkit", 10, 1097, "Traders"), "the delivery");
        }

        /// <summary>What a base orders to eat: meals by value for credits, and the one ingredient a chef lacks.</summary>
        private static void Ordering()
        {
            var big = new ItemEffect { Id = "Meal/Big", Food = 0.9, Health = 0.1 };
            var small = new ItemEffect { Id = "Meal/Small", Food = 0.2, Health = 0.05 };
            var bad = new ItemEffect { Id = "Meal/Raw", Food = 0.3, Health = -0.4 };
            var costs = new Dictionary<string, int> { { "Meal/Big", 100 }, { "Meal/Small", 10 }, { "Meal/Raw", 1 } };
            var ranked = Procurement.RankMeals(new[] { big, small, bad }, costs, 0.3);
            Check.That(ranked.SequenceEqual(new[] { "Meal/Small", "Meal/Big" }), "meals eaten whole first, by value for credits; harmful ones never (" + string.Join(",", ranked) + ")");

            var cookMeat = new Recipe { Id = "BP/CookMeat", Meal = new ItemEffect { Id = "Food/MeatCooked", Food = 0.1, Health = 0.05 }, Amount = 1 };
            cookMeat.Inputs["Food/MeatRaw"] = 1;
            var burrito = new Recipe { Id = "BP/Burrito", Meal = new ItemEffect { Id = "Food/Burrito", Food = 0.25, Health = 0.1 }, Amount = 1 };
            burrito.Inputs["Food/Grain"] = 2;
            burrito.Inputs["Food/MeatCooked"] = 1;
            var recipes = new List<Recipe> { cookMeat, burrito };
            var stores = new Dictionary<string, int> { { "Food/Grain", 6 } };
            var offered = new HashSet<string> { "Food/MeatRaw" };
            var lack = Procurement.MissingIngredient(recipes, stores, offered, 4, 0.3);
            Check.That(lack != null && lack.Value.Key == "Food/MeatRaw" && lack.Value.Value == 3,
                "raw meat for the cooked meat a burrito lacks, for the runs the grain allows (" + lack + ")");
            stores["Food/MeatCooked"] = 1;
            lack = Procurement.MissingIngredient(recipes, stores, offered, 4, 0.3);
            Check.That(lack != null && lack.Value.Value == 2, "less what the stores hold (" + lack + ")");
            Check.That(Procurement.MissingIngredient(recipes, new Dictionary<string, int>(), offered, 4, 0.3)?.Key == "Food/MeatRaw",
                "with nothing else stored, the meat recipe itself");
            Check.That(Procurement.MissingIngredient(new List<Recipe> { burrito }, new Dictionary<string, int>(), offered, 4, 0.3) == null,
                "nothing when two ingredients lack");
            Check.That(Procurement.MissingIngredient(recipes, stores, new HashSet<string>(), 4, 0.3) == null, "or no station sells it");
        }

        /// <summary>The Ordering button of a chef the server marks as ordering; the view carries the mark.</summary>
        private static void Screen()
        {
            var chef = new CrewRecord { Id = "c", Name = "C", FactionId = 1, Role = CrewRole.Chef, Tier = 0, State = CrewState.Deployed };
            var v = new RosterView { FactionId = 1, BlockId = 501, CanManage = true, FactionCap = 8, GridCap = 4, ViewerIdentityId = 50, MaxSquad = 4 };
            v.Records.Add(chef);
            v.Orderers.Add("c");
            var back = MessageCodec.Decode(MessageCodec.EncodeView(v)) as RosterView;
            Check.That(back != null && back.Orderers.Contains("c") && back.Orderers.Count == 1, "the roster view says who orders");
            var m = new HiredHands.Core.Ui.CrewScreenModel(new HiredHands.Core.Ui.Rect(0.1f, 0.08f, 0.8f, 0.84f), new[] { "Default_Astronaut" });
            m.SetView(back, 10);
            m.HandleInput(m.RowRect(0).CenterX, m.RowRect(0).CenterY, true, false, false, 0, 10);
            m.HandleInput(m.RowRect(0).CenterX, m.RowRect(0).CenterY, true, true, true, 0, 10);
            Check.That(m.SelectedOrders() && m.OrderProblem() == null && m.OrderHint().StartsWith("Orders meals and raw meat"), "a chef has the Ordering button");
            Check.That(m.OrderButton.X > m.OreButton.X, "beside its Meal button");
            m.HandleInput(m.OrderButton.CenterX, m.OrderButton.CenterY, true, false, false, 0, 11);
            var q = m.HandleInput(m.OrderButton.CenterX, m.OrderButton.CenterY, true, true, true, 0, 11);
            Check.That(q != null && q.Kind == RequestKind.Broker && q.CrewId == "c" && q.Name == "broker buying ask", "a click sets its buying to the next level");
            Check.That(Rules.OrderProblem(chef, 1, true, true) == null && Rules.OrderProblem(chef, 1, true, false) != null && Rules.OrderProblem(chef, 2, true, true) != null,
                "only crew who order, of the requester's faction");
        }

        private static StorePrice Offer(string name, int price, int cost, int amount)
        {
            return new StorePrice { Item = name, Name = name, Offer = true, Price = price, Cost = cost, Amount = amount };
        }

        private static StorePrice Order(string name, int price, int cost, int amount)
        {
            return new StorePrice { Item = name, Name = name, Offer = false, Price = price, Cost = cost, Amount = amount };
        }
    }
}
