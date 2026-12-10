using System;
using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Blocks;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.GameSystems.BankingAndCurrency;
using Sandbox.Game.SessionComponents;
using Sandbox.Game.World;
using Shared.Plugin;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Game.ObjectBuilders.Definitions;
using VRage.ObjectBuilders;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// Ordering for a base (Phase 14 home duties; user, 2026-12-06). A posted broker on duty, or, when no broker is on duty
/// in the faction, a chef, quartermaster or Agronomist for its own supplies, orders what its base lacks
/// (<see cref="Needs"/>) from the nearest station of an NPC faction not hostile to its own that has the item in stock
/// at or under cost. The stock is held at once; the goods appear in the post grid group's cargo after the delay, and the
/// faction pays the goods and the delivery fee on arrival (<see cref="Procurement"/>). A broker whose post grid is
/// docked to a station trades there in person instead (<see cref="BrokerWatch"/>). Orders on their way are kept in
/// memory: a restart loses the time, never the credits.
/// </summary>
public static class OrderWatch
{
    /// <summary>How often each orderer looks at its base's needs.</summary>
    private const double ActEvery = 10;

    private const double AnswerWithin = 120;

    private static readonly Dictionary<long, State> States = new();

    private static readonly List<Delivery> InTransit = new();

    public static void Clear()
    {
        States.Clear();
        InTransit.Clear();
    }

    /// <summary>A faction manager's answer to the order this crew member proposed (<c>/hh deal yes|no</c>); an answer
    /// naming another proposal (<paramref name="proposal"/> not 0) is late, and ignored.</summary>
    public static void Answer(long identityId, bool yes, long proposal)
    {
        if (!States.TryGetValue(identityId, out var s) || s.Pending == null || (proposal != 0 && proposal != s.Pending.Number))
            return;
        var order = s.Pending;
        s.Pending = null;
        if (!yes)
        {
            ModLink.SendEvent(identityId, Brokerage.DeclinedEvent, string.Empty);
            return;
        }

        if (CrewRegistry.Get(identityId) is Assignment a)
            Place(a, order, MySession.Static.ElapsedPlayTime.TotalSeconds);
    }

    public static void Update(double now)
    {
        foreach (var d in InTransit.Where(d => now >= d.ArriveAt).ToList())
        {
            try
            {
                if (Deliver(d, now))
                    InTransit.Remove(d);
            }
            catch (Exception e)
            {
                InTransit.Remove(d);
                Common.Logger.Error(e, "Delivery failed");
            }
        }

        var brokersOnDuty = new HashSet<long>();
        var orderers = new List<Assignment>();
        foreach (var a in CrewRegistry.All)
        {
            if (!Posted(a) || !Procurement.Orders(a.Role, a.Plans) || BrokerAuthority.Parse(a.Authority).Of(TradeCategory.Buying) == AuthorityLevel.Off)
                continue;
            orderers.Add(a);
            if (a.Role == CrewRole.Broker && MySession.Static.Factions.GetPlayerFaction(a.IdentityId) is IMyFaction f)
                brokersOnDuty.Add(f.FactionId);
        }

        foreach (var id in States.Keys.Where(id => orderers.All(a => a.IdentityId != id)).ToList())
            States.Remove(id);
        foreach (var a in orderers)
        {
            try
            {
                var faction = MySession.Static.Factions.GetPlayerFaction(a.IdentityId);
                if (faction != null && Procurement.OrdersNow(a.Role, brokersOnDuty.Contains(faction.FactionId)))
                    Work(a, faction, now);
            }
            catch (Exception e)
            {
                Common.Logger.Error(e, "Ordering failed");
            }
        }
    }

    /// <summary>
    /// What the base lacks that this crew member orders, most pressing first: kit supplies for the base crew's kits,
    /// meals for the stock (the one ingredient a chef's recipe lacks when a chef is posted there, else meals), seeds for
    /// empty plots, then a broker's wish list up to each item's stock. <paramref name="offered"/> holds what stations
    /// offer (ids), for picking ingredients and meals; what is on its way to the base counts as stored.
    /// </summary>
    internal static List<Need> Needs(Assignment a, MyCubeGrid home, ICollection<string> offered)
    {
        var needs = new List<Need>();
        var group = new HashSet<long>(MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home).Select(g => g.EntityId));
        var stores = new Dictionary<string, int>();
        foreach (var block in CrewInventory.Sources(home, a.IdentityId))
        {
            foreach (var item in CrewInventory.InventoryOf(block).GetItems())
                Add(stores, item.Content.GetId().ToString(), (int)item.Amount);
        }

        foreach (var d in InTransit.Where(d => group.Contains(d.HomeGridId)))
            Add(stores, d.Item.ToString(), d.Amount);
        var crew = CrewRegistry.All.Where(x => !x.InGroup && group.Contains(x.GridId)).ToList();

        // With wages on, crew order their own kit from their pay (PurseWatch; user, 2026-12-07).
        if (!a.Wages && Procurement.Orders(a.Role, a.Plans, OrderKind.Kit))
            KitNeeds(home, a, crew, needs);
        if (Procurement.Orders(a.Role, a.Plans, OrderKind.Meals))
            MealNeeds(home, a, crew, stores, offered, needs);
        if (Procurement.Orders(a.Role, a.Plans, OrderKind.Seeds))
            SeedNeeds(home, a, crew, stores, needs);
        if (Procurement.Orders(a.Role, a.Plans, OrderKind.Wish))
        {
            foreach (var kv in TradeLists.ParseWants(a.Wants))
            {
                int n = Procurement.WishWanted(kv.Value, Count(stores, kv.Key), true);
                if (n > 0 && MyDefinitionId.TryParse(kv.Key, out var id))
                    needs.Add(new Need { Kind = OrderKind.Wish, Ids = { id }, Amount = n });
            }
        }

        return needs;
    }

    /// <summary>Whether the crew member is at its post on duty (not out with a squad or an escort).</summary>
    internal static bool Posted(Assignment a)
    {
        return !a.InGroup && a.PostId != 0 && (string.IsNullOrEmpty(a.Activity) || a.Activity == Routine.Duty);
    }

    /// <summary>The grid of the crew member's post, else its assigned grid.</summary>
    internal static MyCubeGrid HomeOf(Assignment a)
    {
        if (MyEntities.GetEntityById(a.PostId) is MyCubeBlock post && !post.MarkedForClose)
            return post.CubeGrid;
        return MyEntities.GetEntityById(a.GridId) is MyCubeGrid g && !g.MarkedForClose ? g : null;
    }

    private static void Work(Assignment a, IMyFaction faction, double now)
    {
        var body = MySession.Static.Players.TryGetIdentity(a.IdentityId)?.Character;
        if (body == null || body.IsDead || HomeOf(a) is not MyCubeGrid home)
            return;
        if (!States.TryGetValue(a.IdentityId, out var s))
            States[a.IdentityId] = s = new State();
        if (s.Pending != null && now > s.Pending.Until)
            s.Pending = null;
        if (now < s.NextAct || s.Pending != null)
            return;
        s.NextAct = now + ActEvery;

        // A broker whose base is docked to a station trades there in person.
        if (a.Role == CrewRole.Broker && BrokerWatch.DockedStation(home) != null)
            return;

        var authority = BrokerAuthority.Parse(a.Authority);
        var level = authority.Of(TradeCategory.Buying);
        bool other = a.Role != CrewRole.Broker;
        int haggle = Procurement.HagglePercent(a.Role, a.HagglePercent);
        var from = home.PositionComp.GetPosition();
        var offers = Offers(faction);
        var offered = new HashSet<string>(offers.Select(o => o.Item.ToString()));
        foreach (var need in Needs(a, home, offered))
        {
            bool anyStation = false;
            foreach (var id in need.Ids)
            {
                var best = Nearest(offers, id, haggle, from);
                if (best == null)
                    continue;
                anyStation = true;
                if (level == AuthorityLevel.Ask && s.Asked.TryGetValue(id, out var asked) && now - asked < Procurement.AskAgainSeconds)
                    continue;
                var o = best.Value;
                long unit = Brokerage.Haggled(o.Offer.PricePerUnit, haggle, true);
                double km = Vector3D.Distance(o.Station.Position, from) / 1000;
                long balance = MyBankingSystem.GetBalance(faction.FactionId);
                int fits = (int)Math.Min(int.MaxValue, CrewInventory.Stores(home, a.IdentityId).Select(CrewInventory.InventoryOf).Where(i => i != null).Sum(i => (long)CrewInventory.Fits(i, id)));
                int n = Procurement.OrderAmount(need.Amount, o.Offer.Amount, fits, unit, km, a.DeliveryFeePercent, a.DeliveryFeePerKm, other, authority.Cap, balance);
                if (n <= 0)
                {
                    if (balance < Procurement.Total(1, unit, km, a.DeliveryFeePercent, a.DeliveryFeePerKm, other) && Tell(s, "funds:" + id, now))
                        ModLink.SendEvent(a.IdentityId, Brokerage.NoFundsEvent, BrokerWatch.NameOf(id));
                    continue;
                }

                long fee = Procurement.Fee(unit * n, km, a.DeliveryFeePercent, a.DeliveryFeePerKm, other);
                var order = new Order
                {
                    StationId = o.Station.Id, Item = id, Amount = n, Unit = unit, Fee = fee, HomeGridId = home.EntityId,
                    Seconds = Procurement.DeliverySeconds(km, a.DeliveryBaseSeconds, a.DeliveryKmPerMinute), Km = km, Until = now + AnswerWithin,
                };
                if (level == AuthorityLevel.Ask)
                {
                    s.Pending = order;
                    s.Asked[id] = now;
                    order.Number = ModLink.Propose(a.IdentityId, Procurement.ProposalText(BrokerWatch.NameOf(id), n, unit, fee, StationName(o.Station), km, order.Seconds));
                }
                else
                {
                    Place(a, order, now);
                }

                return;
            }

            // Said once for each item until a station has it (stations never sell some, radiation kits among them).
            string key = need.Kind + ":" + (need.Ids.Count > 0 ? need.Ids[0].ToString() : string.Empty);
            if (anyStation)
                s.NoStation.Remove(key);
            else if (need.Ids.Count > 0 && s.NoStation.Add(key))
                ModLink.SendEvent(a.IdentityId, Procurement.NoStationEvent, BrokerWatch.NameOf(need.Ids[0]));
        }
    }

    /// <summary>Places the order: re-checks the offer, holds the stock and starts the delivery ("ordered").</summary>
    private static void Place(Assignment a, Order order, double now)
    {
        var station = BrokerWatch.StationById(order.StationId);
        var offer = station == null ? null : OfferOf(station, order.Item);
        var faction = MySession.Static.Factions.GetPlayerFaction(a.IdentityId);
        if (offer == null || faction == null || station.FactionId == 0)
            return;
        int n = Math.Min(order.Amount, offer.Amount);
        if (n <= 0)
            return;
        if (n < order.Amount)
            order.Fee = Procurement.Fee(order.Unit * n, order.Km, a.DeliveryFeePercent, a.DeliveryFeePerKm, a.Role != CrewRole.Broker);
        offer.Amount -= n;
        InTransit.Add(new Delivery
        {
            OrdererId = a.IdentityId, FactionId = faction.FactionId, StationId = station.Id, StationFactionId = station.FactionId, Item = order.Item,
            Amount = n, Unit = order.Unit, Fee = order.Fee, HomeGridId = order.HomeGridId, StationName = StationName(station), ArriveAt = now + order.Seconds,
        });
        ModLink.SendEvent(a.IdentityId, Procurement.OrderedEvent, Procurement.OrderedText(BrokerWatch.NameOf(order.Item), n, (order.Unit * n) + order.Fee, StationName(station), order.Seconds));
    }

    /// <summary>Puts the goods into the base's cargo and takes the payment ("delivered"); what doesn't fit goes back to
    /// the station's stock. True when the delivery is done with, false to try again (no room yet).</summary>
    private static bool Deliver(Delivery d, double now)
    {
        string name = BrokerWatch.NameOf(d.Item);
        if (MyEntities.GetEntityById(d.HomeGridId) is not MyCubeGrid home || home.MarkedForClose)
        {
            Return(d, d.Amount);
            return true;
        }

        long total = (d.Unit * d.Amount) + d.Fee;
        if (MyBankingSystem.GetBalance(d.FactionId) < total)
        {
            Return(d, d.Amount);
            ModLink.SendEvent(d.OrdererId, Brokerage.NoFundsEvent, "the delivery of " + name);
            return true;
        }

        int left = d.Amount;
        foreach (var inv in CrewInventory.Stores(home, d.OrdererId).Select(CrewInventory.InventoryOf).Where(i => i != null))
        {
            int fit = Math.Min(left, CrewInventory.Fits(inv, d.Item));
            if (fit > 0 && inv.AddItems(fit, (MyObjectBuilder_PhysicalObject)MyObjectBuilderSerializer.CreateNewObject(d.Item)))
                left -= fit;
            if (left <= 0)
                break;
        }

        int put = d.Amount - left;
        if (put <= 0)
        {
            if (now - d.ArriveAt < Procurement.RoomWaitSeconds)
                return false;
            Return(d, d.Amount);
            ModLink.SendEvent(d.OrdererId, Procurement.NoRoomEvent, name);
            return true;
        }

        long charge = (d.Unit * put) + d.Fee;
        MyBankingSystem.ChangeBalance(d.FactionId, -charge);
        MyBankingSystem.ChangeBalance(d.StationFactionId, charge);
        ModLink.Book(d.OrdererId, d.FactionId, LedgerCategory.Orders, -charge);
        if (left > 0)
            Return(d, left);
        ModLink.SendEvent(d.OrdererId, Procurement.DeliveredEvent, Procurement.DeliveredText(name, put, charge, d.StationName));
        return true;
    }

    /// <summary>Gives held stock back to the station's offer.</summary>
    private static void Return(Delivery d, int amount)
    {
        if (BrokerWatch.StationById(d.StationId) is MyFactionStation station && OfferOf(station, d.Item) is MyStoreItem offer)
            offer.Amount += amount;
    }

    private static void KitNeeds(MyCubeGrid home, Assignment a, List<Assignment> crew, List<Need> needs)
    {
        var sources = CrewInventory.Sources(home, a.IdentityId).Select(CrewInventory.InventoryOf).Where(i => i != null).ToList();
        var group = new HashSet<long>(MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home).Select(g => g.EntityId));
        var bodies = new List<(Assignment A, SuitTraits Traits)>();
        foreach (var x in crew)
        {
            var body = MySession.Static.Players.TryGetIdentity(x.IdentityId)?.Character;
            if (body != null && !body.IsDead)
                bodies.Add((x, HiredHandsCrewActions.Traits(body)));
        }

        foreach (var kind in Provisions.All.Where(k => k != KitItem.Meal))
        {
            // Fuel bottles by each suit's own fuel gas, apart (a mod's suit may burn another gas than hydrogen).
            var gases = kind == KitItem.HydrogenBottle ? bodies.Select(b => b.Traits.FuelGas).Distinct().ToList() : new List<string> { null };
            foreach (var gas in gases)
            {
                var ids = KitItems.Ranked(kind, gas);
                if (ids.Count == 0)
                    continue;
                int target = bodies.Where(b => gas == null || b.Traits.FuelGas == gas)
                    .Sum(b => Provisions.Wanted(kind, b.A.Kit, b.A.Role, Provisions.Applies(kind, HiredHandsCrewActions.World(b.A), b.Traits)));
                int stored = sources.Sum(i => HiredHandsCrewActions.KitCount(i, kind, gas));
                int coming = InTransit.Where(d => group.Contains(d.HomeGridId) && HiredHandsCrewActions.IsKitItem(kind, d.Item, gas)).Sum(d => d.Amount);
                int n = Procurement.Lacking(target, stored, coming);
                if (n > 0)
                {
                    var need = new Need { Kind = OrderKind.Kit, Amount = n };
                    need.Ids.AddRange(ids);
                    needs.Add(need);
                }
            }
        }
    }

    private static void MealNeeds(MyCubeGrid home, Assignment a, List<Assignment> crew, Dictionary<string, int> stores, ICollection<string> offered, List<Need> needs)
    {
        var recipes = HiredHandsCrewActions.Recipes();
        var meals = new HashSet<string>(recipes.Select(r => r.Meal.Id));
        int stored = stores.Where(kv => meals.Contains(kv.Key)).Sum(kv => kv.Value);
        int queued = CrewInventory.Assemblers(home, a.IdentityId).Sum(q => q.Queue.Sum(x => HiredHandsCrewActions.QueuedMeals(x.Blueprint, (int)x.Amount)));
        int shortBy = Cooking.StockShort(a.MealsPerCrew, crew.Count, stored, queued);
        if (shortBy <= 0)
            return;
        double threshold = a.Survival.FoodPercent / 100.0;
        if (crew.FirstOrDefault(x => x.Role == CrewRole.Chef) is Assignment chef)
        {
            // The chef cooks what the stores allow; the order only completes a recipe.
            if (Cooking.Pick(recipes, stores, threshold, chef.Meal, chef.Plans) != null)
                return;
            var lacking = Procurement.MissingIngredient(recipes, stores, offered, shortBy, threshold);
            if (lacking != null && MyDefinitionId.TryParse(lacking.Value.Key, out var ingredient))
            {
                needs.Add(new Need { Kind = OrderKind.Meals, Ids = { ingredient }, Amount = lacking.Value.Value });
                return;
            }
        }

        var economy = MySession.Static.GetComponent<MySessionComponentEconomy>();
        var effects = new List<ItemEffect>();
        var costs = new Dictionary<string, int>();
        foreach (var id in meals.Where(offered.Contains))
        {
            if (!MyDefinitionId.TryParse(id, out var def))
                continue;
            effects.Add(HiredHandsCrewActions.EffectOf(def));
            costs[id] = economy?.GetMinimumItemPrice(def) ?? 0;
        }

        var ranked = Procurement.RankMeals(effects, costs, threshold);
        var need = new Need { Kind = OrderKind.Meals, Amount = shortBy };
        foreach (var id in ranked)
        {
            if (MyDefinitionId.TryParse(id, out var def))
                need.Ids.Add(def);
        }

        if (need.Ids.Count > 0)
            needs.Add(need);
    }

    private static void SeedNeeds(MyCubeGrid home, Assignment a, List<Assignment> crew, Dictionary<string, int> stores, List<Need> needs)
    {
        var farmers = crew.Where(x => x.Role == CrewRole.Farmer).ToList();
        if (farmers.Count == 0)
            return;
        var plots = MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home)
            .SelectMany(g => g.GetFatBlocks().OfType<MyTerminalBlock>())
            .Select(b => b.IsFunctional && b.HasPlayerAccess(a.IdentityId) ? HiredHandsCrewActions.PlotLogic(b) : null)
            .Where(p => p != null)
            .ToList();
        int empty = plots.Count(p => !p.IsPlantPlanted);
        if (empty == 0)
            return;
        int perPlot = Math.Max(1, plots.First(p => !p.IsPlantPlanted).AmountOfSeedsRequired);
        var crops = HiredHandsCrewActions.Crops();
        int seeds = crops.Sum(c => Count(stores, c.Seed));
        foreach (var assembler in CrewInventory.Assemblers(home, a.IdentityId))
        {
            foreach (var q in assembler.Queue)
            {
                if (q.Blueprint?.Results != null && q.Blueprint.Results.Length == 1 && crops.Any(c => c.Seed == q.Blueprint.Results[0].Id.ToString()))
                    seeds += (int)q.Amount;
            }
        }

        int n = Procurement.Lacking(empty * perPlot, seeds, 0);
        if (n <= 0)
            return;

        // The crops in the order the farmers would plant them, as if every one had seeds.
        string own = farmers.Select(f => f.Crop).FirstOrDefault(c => !string.IsNullOrEmpty(c)) ?? string.Empty;
        var demand = Farming.Demand(HiredHandsCrewActions.Recipes());
        var pretend = new Dictionary<string, int>(stores);
        var left = crops.ToList();
        var need = new Need { Kind = OrderKind.Seeds, Amount = n };
        while (left.Count > 0)
        {
            foreach (var c in left)
                pretend[c.Seed] = Math.Max(perPlot, Count(stores, c.Seed));
            var crop = Farming.PickCrop(left, demand, pretend, new Dictionary<string, int>(), own, perPlot);
            if (crop == null)
                break;
            left.Remove(crop);
            if (MyDefinitionId.TryParse(crop.Seed, out var seed))
                need.Ids.Add(seed);
        }

        if (need.Ids.Count > 0)
            needs.Add(need);
    }

    /// <summary>The active offers at stations of NPC factions not hostile to <paramref name="faction"/>.</summary>
    internal static List<StationOffer> Offers(IMyFaction faction)
    {
        var list = new List<StationOffer>();
        var factions = MySession.Static.Factions;
        foreach (var other in factions.Select(p => p.Value))
        {
            if (other == null || other.FactionId == faction.FactionId || factions.AreFactionsEnemies(faction.FactionId, other.FactionId))
                continue;
            foreach (var st in other.Stations)
            {
                if (st is not MyFactionStation station || station.StoreItems == null)
                    continue;
                foreach (var item in station.StoreItems)
                {
                    if (item.IsActive && item.Amount > 0 && item.StoreItemType == StoreItemTypes.Offer && item.ItemType == ItemTypes.PhysicalItem && item.Item.HasValue)
                        list.Add(new StationOffer { Station = station, Offer = item, Item = item.Item.Value });
                }
            }
        }

        return list;
    }

    /// <summary>The nearest offer of the item whose haggled price is at or under cost.</summary>
    internal static StationOffer? Nearest(List<StationOffer> offers, MyDefinitionId id, int haggle, Vector3D from)
    {
        int cost = MySession.Static.GetComponent<MySessionComponentEconomy>()?.GetMinimumItemPrice(id) ?? 0;
        StationOffer? best = null;
        double bestDistance = double.MaxValue;
        foreach (var o in offers)
        {
            if (o.Item != id || !Brokerage.BuysAt(Brokerage.Haggled(o.Offer.PricePerUnit, haggle, true), cost))
                continue;
            double d = Vector3D.DistanceSquared(o.Station.Position, from);
            if (d < bestDistance)
            {
                best = o;
                bestDistance = d;
            }
        }

        return best;
    }

    internal static MyStoreItem OfferOf(MyFactionStation station, MyDefinitionId id)
    {
        return station.StoreItems?.FirstOrDefault(i => i.StoreItemType == StoreItemTypes.Offer && i.ItemType == ItemTypes.PhysicalItem && i.Item.HasValue && (MyDefinitionId)i.Item.Value == id);
    }

    internal static string StationName(MyFactionStation station)
    {
        return MySession.Static.Factions.TryGetFactionById(station.FactionId)?.Name ?? "a station";
    }

    /// <summary>Whether to say a report now: at most once per <see cref="Procurement.AskAgainSeconds"/> per key.</summary>
    private static bool Tell(State s, string key, double now)
    {
        if (s.Told.TryGetValue(key, out var at) && now - at < Procurement.AskAgainSeconds)
            return false;
        s.Told[key] = now;
        return true;
    }

    private static void Add(Dictionary<string, int> counts, string id, int n)
    {
        counts.TryGetValue(id, out var have);
        counts[id] = have + n;
    }

    private static int Count(Dictionary<string, int> counts, string id) => counts.TryGetValue(id, out var n) ? n : 0;

    /// <summary>Something the base lacks: any one of <see cref="Ids"/> (best first), this many.</summary>
    internal sealed class Need
    {
        public OrderKind Kind;
        public readonly List<MyDefinitionId> Ids = new();
        public int Amount;
    }

    internal struct StationOffer
    {
        public MyFactionStation Station;
        public MyStoreItem Offer;
        public MyDefinitionId Item;
    }

    private sealed class Order
    {
        public long StationId;
        public MyDefinitionId Item;
        public int Amount;
        public long Unit;
        public long Fee;
        public long HomeGridId;
        public double Seconds;
        public double Km;
        public double Until;
        public long Number;
    }

    private sealed class Delivery
    {
        public long OrdererId;
        public long FactionId;
        public long StationId;
        public long StationFactionId;
        public MyDefinitionId Item;
        public int Amount;
        public long Unit;
        public long Fee;
        public long HomeGridId;
        public string StationName = string.Empty;
        public double ArriveAt;
    }

    private sealed class State
    {
        public double NextAct;
        public Order Pending;

        /// <summary>When each item was last proposed on Ask.</summary>
        public readonly Dictionary<MyDefinitionId, double> Asked = new();

        /// <summary>When each "no-funds" report was last said.</summary>
        public readonly Dictionary<string, double> Told = new();

        /// <summary>The needs it said no station has, until one has.</summary>
        public readonly HashSet<string> NoStation = new();
    }
}
