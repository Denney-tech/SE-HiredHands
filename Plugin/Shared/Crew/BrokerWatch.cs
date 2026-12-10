using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game;
using Sandbox.Game.Contracts;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.GameSystems.BankingAndCurrency;
using Sandbox.Game.SessionComponents;
using Sandbox.Game.World;
using Shared.Plugin;
using VRage;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.Game.ObjectBuilders.Components.Contracts;
using VRage.Game.ObjectBuilders.Definitions;
using VRage.ObjectBuilders;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// Brokers on away teams (Phase 14; user, 2026-12-06). A squad's broker near an NPC trade station tells its leader the
/// best deals there (on arrival, then after each economy tick), and within the authority the leader gave it buys the
/// crew's needs and its wish list, sells its sell list, and takes contracts: deliveries and acquisitions in its own
/// name, the rest in the leader's. The faction's account pays and is paid; goods go to and from the squad's vehicle
/// while it is docked to the station, else only what the broker carries. Prices and amounts are
/// <see cref="Brokerage"/>'s rules. A broker posted at a base whose grid is docked to a station trades there in person
/// the same way, for the base's needs (<see cref="OrderWatch.Needs"/>), without contracts; otherwise it orders remotely
/// (<see cref="OrderWatch"/>).
/// </summary>
public static class BrokerWatch
{
    /// <summary>How close to a station's grid a broker has to be to deal there.</summary>
    private const double StationReach = 150;

    private const double ActEvery = 5;

    private const double TipEvery = 4;

    private const double AnswerWithin = 120;

    private static readonly Dictionary<long, State> States = new();

    /// <summary>Contracts whose reward a broker already raised, so it is raised once.</summary>
    private static readonly HashSet<long> Raised = new();

    /// <summary>Hand-in failures already logged (contract and result), so a retry logs once.</summary>
    private static readonly HashSet<string> Logged = new();

    private static readonly PropertyInfo RewardMoney = typeof(MyContract).GetProperty("RewardMoney", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    private static readonly MethodInfo FinishCondition = typeof(MySessionComponentContractSystem).GetMethod("FinishContractCondition", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    private static readonly MethodInfo FinishContract = typeof(MySessionComponentContractSystem).GetMethod("FinishContract", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    public static void Clear()
    {
        States.Clear();
        Raised.Clear();
        Logged.Clear();
    }

    /// <summary>The leader's answer to the deal this broker proposed (<c>/hh deal yes|no</c>, through the mod). An
    /// answer naming another proposal (<paramref name="proposal"/> not 0) is late, and ignored.</summary>
    public static void Answer(long brokerIdentityId, bool yes, long proposal)
    {
        if (!States.TryGetValue(brokerIdentityId, out var s) || s.Pending == null || (proposal != 0 && proposal != s.Pending.Number))
            return;
        var p = s.Pending;
        s.Pending = null;
        var a = CrewRegistry.Get(brokerIdentityId);
        if (!yes || a == null)
        {
            ModLink.SendEvent(brokerIdentityId, Brokerage.DeclinedEvent, string.Empty);
            return;
        }

        p.Run(a, true);
    }

    public static void Update(double now)
    {
        foreach (var a in CrewRegistry.All.ToList())
        {
            if (a.Role != CrewRole.Broker || (a.LeaderIdentityId == 0 && !OrderWatch.Posted(a)))
            {
                States.Remove(a.IdentityId);
                continue;
            }

            try
            {
                Work(a, now);
            }
            catch (Exception e)
            {
                Common.Logger.Error(e, "Broker work failed");
            }
        }
    }

    private static void Work(Assignment a, double now)
    {
        var body = MySession.Static.Players.TryGetIdentity(a.IdentityId)?.Character;
        if (body == null || body.IsDead)
            return;
        if (!States.TryGetValue(a.IdentityId, out var s))
            States[a.IdentityId] = s = new State();

        var here = StationNear(body.PositionComp.GetPosition());
        if (here == null)
        {
            s.StationId = 0;
            s.Pending = null;
            return;
        }

        var station = here.Value.Station;
        var trade = new Trade(a, body, station, here.Value.Grid);
        if (trade.PlayerFaction == null || trade.StationFaction == null)
            return;

        // A posted broker deals in person only while its base is docked to the station.
        bool home = a.LeaderIdentityId == 0;
        if (home && trade.Vehicle == null)
        {
            s.StationId = 0;
            s.Pending = null;
            return;
        }

        int stamp = PriceStamp(station);
        if (station.Id != s.StationId)
        {
            s.Arrive(station.Id, stamp);
            if (!home)
                MySession.Static.Players.TryGetIdentity(a.LeaderIdentityId)?.AddVisitedStation(station.Id);
            FinishHeld(trade);
            QueueTips(trade, s);
        }
        else if (stamp != s.PriceStamp)
        {
            s.NewPrices(stamp);
            QueueTips(trade, s);
        }

        if (s.Tips.Count > 0 && now >= s.NextTip)
        {
            ModLink.SendEvent(a.IdentityId, Brokerage.TipEvent, s.Tips.Dequeue());
            s.NextTip = now + TipEvery;
        }

        if (s.Pending != null && now > s.Pending.Until)
            s.Pending = null;
        if (now < s.NextAct || s.Pending != null || s.Tips.Count > 0)
            return;
        s.NextAct = now + ActEvery;

        // Contracts it holds for this station that didn't finish at once (the game finds a contract block's
        // conveyor targets lazily) are handed in again.
        if (!home)
            FinishHeld(trade);
        var authority = BrokerAuthority.Parse(a.Authority);
        if (!authority.AnyOn)
            return;
        if (TryBuy(trade, authority, s, now) || TrySell(trade, authority, s, now) || home)
            return;
        TryContract(trade, authority, s, now);
    }

    /// <summary>The NPC trade station whose grid is within reach, if any.</summary>
    private static (MyFactionStation Station, MyCubeGrid Grid)? StationNear(Vector3D at)
    {
        foreach (var faction in MySession.Static.Factions.Select(p => p.Value))
        {
            if (faction == null)
                continue;
            foreach (var st in faction.Stations)
            {
                if (st is not MyFactionStation station || station.StoreItems == null)
                    continue;
                if (MyEntities.GetEntityById(station.StationEntityId) is not MyCubeGrid grid)
                    continue;
                var box = grid.PositionComp.WorldAABB;
                if (box.Distance(at) <= StationReach)
                    return (station, grid);
            }
        }

        return null;
    }

    /// <summary>The station a base grid is docked to (the same logical group as the station's grid), or null.</summary>
    internal static MyFactionStation DockedStation(MyCubeGrid home)
    {
        foreach (var faction in MySession.Static.Factions.Select(p => p.Value))
        {
            if (faction == null)
                continue;
            foreach (var st in faction.Stations)
            {
                if (st is MyFactionStation station && station.StoreItems != null && MyEntities.GetEntityById(station.StationEntityId) is MyCubeGrid grid
                    && grid != home && MyCubeGridGroups.Static.Logical.HasSameGroup(home, grid))
                    return station;
            }
        }

        return null;
    }

    internal static MyFactionStation StationById(long id)
    {
        foreach (var faction in MySession.Static.Factions.Select(p => p.Value))
        {
            if (faction == null)
                continue;
            foreach (var st in faction.Stations)
            {
                if (st.Id == id)
                    return st as MyFactionStation;
            }
        }

        return null;
    }

    /// <summary>Changes when the store's prices or stock change (each economy tick).</summary>
    private static int PriceStamp(MyFactionStation station)
    {
        unchecked
        {
            int h = 17;
            foreach (var item in station.StoreItems)
                h = (h * 31) + item.PricePerUnit;
            return h;
        }
    }

    private static void QueueTips(Trade t, State s)
    {
        var here = Prices(t.Station);
        var elsewhere = new List<StorePrice>();
        foreach (long id in Brokerage.Compared(Visited(t.PlayerFaction), t.Station.Id, t.A.StationsCompared))
        {
            if (StationById(id) is MyFactionStation other)
                elsewhere.AddRange(Prices(other));
        }

        foreach (var tip in Brokerage.Tips(here, elsewhere, Brokerage.TipCount))
        {
            string key = tip.Here.Item + (tip.Here.Offer ? "+" : "-") + tip.Here.Price;
            if (s.Told.Add(key))
                s.Tips.Enqueue(Brokerage.TipText(tip));
        }
    }

    /// <summary>The stations the faction's members visited, newest first.</summary>
    private static List<long> Visited(IMyFaction faction)
    {
        var list = new List<long>();
        foreach (var member in faction.Members.Keys)
        {
            var ids = MySession.Static.Players.TryGetIdentity(member)?.VisitedStationIds;
            if (ids == null)
                continue;
            for (int i = ids.Count - 1; i >= 0; i--)
            {
                if (!list.Contains(ids[i]))
                    list.Add(ids[i]);
            }
        }

        return list;
    }

    private static List<StorePrice> Prices(MyFactionStation station)
    {
        var economy = MySession.Static.GetComponent<MySessionComponentEconomy>();
        var name = MySession.Static.Factions.TryGetFactionById(station.FactionId)?.Name ?? "another station";
        var list = new List<StorePrice>();
        foreach (var item in station.StoreItems)
        {
            if (item.ItemType != ItemTypes.PhysicalItem || !item.Item.HasValue || !item.IsActive)
                continue;
            var id = (MyDefinitionId)item.Item.Value;
            list.Add(new StorePrice
            {
                Item = id.ToString(), Name = NameOf(id), Offer = item.StoreItemType == StoreItemTypes.Offer, Price = item.PricePerUnit,
                Cost = economy?.GetMinimumItemPrice(item.Item.Value) ?? 0, Amount = item.Amount, Station = station.Name ?? name,
            });
        }

        return list;
    }

    private static bool TryBuy(Trade t, BrokerAuthority authority, State s, double now)
    {
        var level = authority.Of(TradeCategory.Buying);
        if (level == AuthorityLevel.Off)
            return false;
        foreach (var (id, wanted) in BuyList(t))
        {
            string key = "b:" + id;
            if (s.Done.Contains(key))
                continue;
            var offer = t.Station.StoreItems.FirstOrDefault(i => i.StoreItemType == StoreItemTypes.Offer && i.IsActive && i.Amount > 0
                && i.ItemType == ItemTypes.PhysicalItem && i.Item.HasValue && (MyDefinitionId)i.Item.Value == id);
            if (offer == null)
                continue;
            s.Done.Add(key);
            long unit = Brokerage.Haggled(offer.PricePerUnit, t.A.HagglePercent, true);
            if (!Brokerage.BuysAt(unit, t.Cost(id)))
                continue;
            long balance = MyBankingSystem.GetBalance(t.PlayerFaction.FactionId);
            int n = Brokerage.BuyAmount(wanted, offer.Amount, t.Fits(id), unit, authority.Cap, balance);
            if (n <= 0)
            {
                if (balance >= 0 && balance < unit)
                    ModLink.SendEvent(t.A.IdentityId, Brokerage.NoFundsEvent, NameOf(id));
                continue;
            }

            var deal = new Deal { Kind = DealKind.Buy, Item = id, Amount = n, Unit = unit, Until = now + AnswerWithin };
            return Propose(t, s, deal, level == AuthorityLevel.Ask, Brokerage.ProposalText(true, NameOf(id), n, unit, t.Station.Name));
        }

        return false;
    }

    /// <summary>What a broker buys: on an away team the squad's kit items the vehicle and the broker lack, then the wish
    /// list (up to each item's stock, else as much as the cap allows); at a docked base what the base lacks.</summary>
    private static IEnumerable<(MyDefinitionId Id, int Wanted)> BuyList(Trade t)
    {
        if (t.A.LeaderIdentityId == 0)
        {
            var offered = new HashSet<string>(t.Station.StoreItems.Where(i => i.StoreItemType == StoreItemTypes.Offer && i.Item.HasValue).Select(i => ((MyDefinitionId)i.Item.Value).ToString()));
            foreach (var need in OrderWatch.Needs(t.A, t.Vehicle, offered))
            {
                foreach (var id in need.Ids)
                    yield return (id, need.Amount);
            }

            yield break;
        }

        int members = CrewRegistry.All.Count(x => x.LeaderIdentityId == t.A.LeaderIdentityId) + 1;
        var kit = t.A.Kit ?? new KitSettings();
        // Only what the station has on sale now (TryBuy's own test), so an empty offer of the best kind gives way.
        var offers = new HashSet<MyDefinitionId>(t.Station.StoreItems.Where(i => i.StoreItemType == StoreItemTypes.Offer && i.IsActive && i.Amount > 0
            && i.ItemType == ItemTypes.PhysicalItem && i.Item.HasValue).Select(i => (MyDefinitionId)i.Item.Value));
        foreach (var (kind, per) in new[]
        {
            (KitItem.Medkit, kit.Medkits),
            (KitItem.Powerkit, kit.Powerkits),
            (KitItem.RadiationKit, kit.RadiationKits),
            (KitItem.OxygenBottle, kit.OxygenBottles),
            (KitItem.HydrogenBottle, kit.HydrogenBottles),
        })
        {
            // Any item of the kind counts as held; the best the station sells is bought (KitItems).
            var ids = KitItems.Ranked(kind);
            if (ids.Count == 0)
                continue;
            int need = Brokerage.Need(per, members, ids.Sum(t.Held));
            if (need > 0)
                yield return (ids.Where(offers.Contains).DefaultIfEmpty(ids[0]).First(), need);
        }

        foreach (var kv in TradeLists.ParseWants(t.A.Wants))
        {
            if (!MyDefinitionId.TryParse(kv.Key, out var id))
                continue;
            int n = Procurement.WishWanted(kv.Value, t.Held(id), false);
            if (n > 0)
                yield return (id, n);
        }
    }

    private static bool TrySell(Trade t, BrokerAuthority authority, State s, double now)
    {
        // The Arbitrageur arranges a private deal for the sell list instead, at the order's price plus its bonus, under
        // its acquisitions authority (user, 2026-12-06).
        bool arranges = t.A.Plans && authority.Of(TradeCategory.Acquisitions) != AuthorityLevel.Off;
        var level = arranges ? authority.Of(TradeCategory.Acquisitions) : authority.Of(TradeCategory.Selling);
        if (level == AuthorityLevel.Off)
            return false;
        foreach (var kv in TradeLists.ParseSells(t.A.Sells))
        {
            if (!MyDefinitionId.TryParse(kv.Key, out var id))
                continue;
            string key = "s:" + id;
            if (s.Done.Contains(key))
                continue;
            var order = t.Station.StoreItems.FirstOrDefault(i => i.StoreItemType == StoreItemTypes.Order && i.IsActive && i.Amount > 0
                && i.ItemType == ItemTypes.PhysicalItem && i.Item.HasValue && (MyDefinitionId)i.Item.Value == id);
            if (order == null)
                continue;
            s.Done.Add(key);
            long unit = arranges ? Brokerage.ArrangedReward(order.PricePerUnit, 1, t.A.ContractBonusPercent) : Brokerage.Haggled(order.PricePerUnit, t.A.HagglePercent, false);
            if (!Brokerage.SellsAt(unit, t.Cost(id)))
                continue;
            int n = Brokerage.SellAmount(t.Held(id), kv.Value, order.Amount, unit, authority.Cap, MyBankingSystem.GetBalance(t.StationFaction.FactionId));
            if (n <= 0)
                continue;
            var deal = new Deal { Kind = arranges ? DealKind.Arrange : DealKind.Sell, Item = id, Amount = n, Unit = unit, Until = now + AnswerWithin };
            return Propose(t, s, deal, level == AuthorityLevel.Ask, Brokerage.ProposalText(false, NameOf(id), n, unit, t.Station.Name));
        }

        return false;
    }

    private static bool TryContract(Trade t, BrokerAuthority authority, State s, double now)
    {
        var contracts = MySession.Static.GetComponent<MySessionComponentContractSystem>();
        var available = contracts?.GetAvailableContractsForFactionStation(t.Station.Id);
        if (available == null)
            return false;
        var list = new List<IMyContract>();
        foreach (var c in available)
            list.Add(c);
        foreach (var c in list)
        {
            if (c is not MyContract mc || !s.Done.Add("c:" + mc.Id))
                continue;
            var category = Brokerage.ContractCategory(mc.GetDefinitionId()?.SubtypeName);
            if (category == null)
                continue;
            var level = authority.Of(category.Value);
            if (level == AuthorityLevel.Off)
                continue;
            long reward = Brokerage.Reward(mc.RewardMoney, t.A.ContractBonusPercent);
            bool own = Brokerage.BrokerHolds(category.Value, reward, mc.StartingDeposit);
            if (own && category == TradeCategory.Acquisitions && !CanFill(t, mc))
                continue;
            if (mc.StartingDeposit > authority.Cap)
                continue;
            var deal = new Deal { Kind = DealKind.Contract, ContractId = mc.Id, ForLeader = !own, Until = now + AnswerWithin, Name = ContractName(mc, category.Value) };
            return Propose(t, s, deal, level == AuthorityLevel.Ask, Brokerage.ContractProposalText(deal.Name, reward, !own));
        }

        return false;
    }

    /// <summary>Whether the vehicle (docked) or the broker holds what an acquisition asks for, and it pays at least what
    /// the items would fetch.</summary>
    private static bool CanFill(Trade t, MyContract mc)
    {
        if (mc.ContractCondition is not MyContractConditionDeliverItems items || items.MatchUniqueId != Guid.Empty || FillFrom(t, items) == null)
            return false;
        var id = items.ItemType;
        int bestOrder = t.Station.StoreItems.Where(i => i.StoreItemType == StoreItemTypes.Order && i.Item.HasValue && (MyDefinitionId)i.Item.Value == id)
            .Select(i => i.PricePerUnit).DefaultIfEmpty(0).Max();
        return Brokerage.WorthFilling(Brokerage.Reward(mc.RewardMoney, t.A.ContractBonusPercent), items.ItemAmount, t.Cost(id), bestOrder);
    }

    /// <summary>What an acquisition is filled from: the docked vehicle when it holds all of it, else the broker when it
    /// carries all of it (the game takes the items from either), else null.</summary>
    private static MyEntity FillFrom(Trade t, MyContractConditionDeliverItems items)
    {
        if (t.Vehicle != null && t.VehicleCount(items.ItemType) >= items.ItemAmount)
            return t.Vehicle;
        return t.PackCount(items.ItemType) >= items.ItemAmount ? t.Body : null;
    }

    private static bool Propose(Trade t, State s, Deal deal, bool ask, string text)
    {
        if (!ask)
        {
            deal.Run(t.A, false);
            return true;
        }

        s.Pending = deal;
        deal.Number = ModLink.Propose(t.A.IdentityId, text);
        return true;
    }

    /// <summary>Hands in what the broker holds for this station: the packages it carries, and acquisitions from the
    /// docked vehicle or its pack; the rewards go on to the faction.</summary>
    private static void FinishHeld(Trade t)
    {
        var contracts = MySession.Static.GetComponent<MySessionComponentContractSystem>();
        var identity = MySession.Static.Players.TryGetIdentity(t.A.IdentityId);
        if (contracts == null || identity == null || FinishCondition == null || FinishContract == null)
            return;
        foreach (long id in identity.ActiveContracts.ToList())
        {
            if (contracts.GetContractById(id) is not MyContract mc || mc.ContractCondition is not MyContractCondition condition)
                continue;
            bool forHere = condition.StationEndId == t.Station.Id || (MyEntities.GetEntityById(condition.BlockEndId) is MyCubeBlock block && block.CubeGrid == t.StationGrid);
            if (!forHere)
                continue;

            long reward = mc.RewardMoney;
            if (condition.GetType().Name == "MyContractConditionDeliverPackage")
            {
                if (Finish(contracts, t.A.IdentityId, mc, condition, condition.BlockEndId))
                    ModLink.SendEvent(t.A.IdentityId, Brokerage.ContractDoneEvent, "a delivery, " + Brokerage.Credits(reward));
            }
            else if (condition is MyContractConditionDeliverItems items && items.MatchUniqueId == Guid.Empty && FillFrom(t, items) is MyEntity from
                && Finish(contracts, t.A.IdentityId, mc, items, from.EntityId))
            {
                ModLink.SendEvent(t.A.IdentityId, Brokerage.ContractDoneEvent, ContractName(mc, TradeCategory.Acquisitions) + ", " + Brokerage.Credits(reward));
            }
        }

        SweepToFaction(t);
    }

    private static bool Finish(MySessionComponentContractSystem contracts, long identityId, MyContract mc, MyContractCondition condition, long targetEntityId)
    {
        var result = FinishCondition.Invoke(contracts, new object[] { identityId, mc, condition, targetEntityId });
        if (!Equals(result?.ToString(), "Success"))
        {
            if (Logged.Add(mc.Id + ":" + result))
                Common.Logger.Info("Broker " + identityId + " could not hand in contract " + mc.Id + " yet: " + result);
            return false;
        }

        if (mc.CanBeFinished)
            FinishContract.Invoke(contracts, new object[] { identityId, mc });
        return true;
    }

    /// <summary>A broker's own account holds only what passes through it: rewards go on to the faction.</summary>
    private static void SweepToFaction(Trade t)
    {
        long balance = MyBankingSystem.GetBalance(t.A.IdentityId);
        if (balance > 0 && MyBankingSystem.ChangeBalance(t.A.IdentityId, -balance))
        {
            MyBankingSystem.ChangeBalance(t.PlayerFaction.FactionId, balance);
            ModLink.Book(t.A.IdentityId, t.PlayerFaction.FactionId, LedgerCategory.Contracts, balance);
        }
    }

    private static string ContractName(MyContract mc, TradeCategory c)
    {
        if (mc.ContractCondition is MyContractConditionDeliverItems items)
            return "acquisition: " + items.ItemAmount + " " + NameOf(items.ItemType);
        return Brokerage.CategoryName(c);
    }

    internal static MyDefinitionId Item(string type, string subtype)
    {
        return new MyDefinitionId(MyObjectBuilderType.Parse("MyObjectBuilder_" + type), subtype);
    }

    internal static string NameOf(MyDefinitionId id)
    {
        return MyDefinitionManager.Static.TryGetPhysicalItemDefinition(id, out var d) && d != null ? d.DisplayNameText : id.SubtypeName;
    }

    private enum DealKind
    {
        Buy,
        Sell,
        Arrange,
        Contract,
    }

    /// <summary>One deal, run at once (Auto) or when the leader says yes (Ask); everything is checked again then.</summary>
    private sealed class Deal
    {
        public DealKind Kind;
        public MyDefinitionId Item;
        public int Amount;
        public long Unit;
        public long ContractId;
        public bool ForLeader;
        public string Name = string.Empty;
        public double Until;
        public long Number;

        public void Run(Assignment a, bool answered)
        {
            var body = MySession.Static.Players.TryGetIdentity(a.IdentityId)?.Character;
            var here = body == null ? null : StationNear(body.PositionComp.GetPosition());
            if (here == null)
                return;
            var t = new Trade(a, body, here.Value.Station, here.Value.Grid);
            if (t.PlayerFaction == null || t.StationFaction == null)
                return;
            switch (Kind)
            {
                case DealKind.Buy:
                    Buy(t);
                    break;
                case DealKind.Sell:
                case DealKind.Arrange:
                    Sell(t);
                    break;
                case DealKind.Contract:
                    Take(t);
                    break;
            }
        }

        private void Buy(Trade t)
        {
            var offer = t.Station.StoreItems.FirstOrDefault(i => i.StoreItemType == StoreItemTypes.Offer && i.Item.HasValue && (MyDefinitionId)i.Item.Value == Item);
            long balance = MyBankingSystem.GetBalance(t.PlayerFaction.FactionId);
            int n = offer == null ? 0 : Math.Min(Amount, Math.Min(offer.Amount, Math.Min(t.Fits(Item), (int)Math.Min(int.MaxValue, balance / Math.Max(1, Unit)))));
            if (n <= 0)
            {
                ModLink.SendEvent(t.A.IdentityId, Brokerage.NoFundsEvent, NameOf(Item));
                return;
            }

            n = t.Put(Item, n);
            if (n <= 0)
                return;
            long total = Unit * n;
            offer.Amount -= n;
            MyBankingSystem.ChangeBalance(t.PlayerFaction.FactionId, -total);
            MyBankingSystem.ChangeBalance(t.StationFaction.FactionId, total);
            ModLink.Book(t.A.IdentityId, t.PlayerFaction.FactionId, LedgerCategory.Bought, -total);
            ModLink.SendEvent(t.A.IdentityId, Brokerage.BoughtEvent, n + " " + NameOf(Item) + " for " + Brokerage.Credits(total));
        }

        private void Sell(Trade t)
        {
            var order = t.Station.StoreItems.FirstOrDefault(i => i.StoreItemType == StoreItemTypes.Order && i.Item.HasValue && (MyDefinitionId)i.Item.Value == Item);
            int n = order == null ? 0 : Math.Min(Amount, Math.Min(order.Amount, t.Held(Item)));
            if (n <= 0 || MyBankingSystem.GetBalance(t.StationFaction.FactionId) < Unit * n)
                return;
            n = t.Take(Item, n);
            if (n <= 0)
                return;
            long total = Unit * n;
            order.Amount -= n;
            MyBankingSystem.ChangeBalance(t.StationFaction.FactionId, -total);
            MyBankingSystem.ChangeBalance(t.PlayerFaction.FactionId, total);
            ModLink.Book(t.A.IdentityId, t.PlayerFaction.FactionId, LedgerCategory.Sold, total);
            ModLink.SendEvent(t.A.IdentityId, Kind == DealKind.Arrange ? Brokerage.ArrangedEvent : Brokerage.SoldEvent, n + " " + NameOf(Item) + " for " + Brokerage.Credits(total));
        }

        private void Take(Trade t)
        {
            var contracts = MySession.Static.GetComponent<MySessionComponentContractSystem>();
            if (contracts?.GetContractById(ContractId) is not MyContract mc || mc.State != MyContractStateEnum.Inactive)
                return;
            long holder = ForLeader ? t.A.LeaderIdentityId : t.A.IdentityId;

            // A bot's identity may have no bank account (the game opens them for players): the deposit and the reward
            // pass through one.
            if (!ForLeader && MyBankingSystem.GetBalance(holder) < 0)
                MyBankingSystem.Static?.CreateAccount(holder, 0);
            if (!ForLeader && mc.StartingDeposit > 0)
            {
                // The broker's deposit comes from the faction, and goes back to it with the reward.
                if (MyBankingSystem.GetBalance(t.PlayerFaction.FactionId) < mc.StartingDeposit || !MyBankingSystem.ChangeBalance(t.PlayerFaction.FactionId, -mc.StartingDeposit))
                {
                    ModLink.SendEvent(t.A.IdentityId, Brokerage.NoFundsEvent, "the contract's deposit");
                    return;
                }

                if (!MyBankingSystem.ChangeBalance(holder, mc.StartingDeposit))
                {
                    MyBankingSystem.ChangeBalance(t.PlayerFaction.FactionId, mc.StartingDeposit);
                    Common.Logger.Info("Broker " + t.A.IdentityId + " has no account for contract " + mc.Id + "'s deposit");
                    return;
                }

                ModLink.Book(t.A.IdentityId, t.PlayerFaction.FactionId, LedgerCategory.Contracts, -mc.StartingDeposit);
            }

            var accepted = contracts.AcceptContract(holder, mc.Id);
            if (accepted != MyActivationResults.Success)
            {
                Common.Logger.Info("Broker " + t.A.IdentityId + " could not take contract " + mc.Id + ": " + accepted);
                SweepToFaction(t);
                return;
            }

            // Raised once accepted, so a contract left on the board keeps the station's reward.
            if (Raised.Add(mc.Id) && RewardMoney != null)
                RewardMoney.SetValue(mc, Brokerage.Reward(mc.RewardMoney, t.A.ContractBonusPercent));

            ModLink.SendEvent(t.A.IdentityId, Brokerage.ContractTakenEvent, Name + ", " + Brokerage.Credits(mc.RewardMoney) + (ForLeader ? " (in your name)" : string.Empty));
            if (!ForLeader && mc.ContractCondition is MyContractConditionDeliverItems items && FillFrom(t, items) is MyEntity from
                && Finish(contracts, holder, mc, items, from.EntityId))
                ModLink.SendEvent(t.A.IdentityId, Brokerage.ContractDoneEvent, Name + ", " + Brokerage.Credits(mc.RewardMoney));
            SweepToFaction(t);
        }
    }

    /// <summary>A broker at a station: who pays, who is paid, and where goods go.</summary>
    private sealed class Trade
    {
        public readonly Assignment A;
        public readonly MyCharacter Body;
        public readonly MyFactionStation Station;
        public readonly MyCubeGrid StationGrid;
        public readonly IMyFaction PlayerFaction;
        public readonly IMyFaction StationFaction;

        /// <summary>The squad's vehicle while it is docked to the station (connectors join their grids' logical group).</summary>
        public readonly MyCubeGrid Vehicle;

        public Trade(Assignment a, MyCharacter body, MyFactionStation station, MyCubeGrid stationGrid)
        {
            A = a;
            Body = body;
            Station = station;
            StationGrid = stationGrid;
            PlayerFaction = MySession.Static.Factions.GetPlayerFaction(a.IdentityId);
            StationFaction = MySession.Static.Factions.TryGetFactionById(station.FactionId);
            long vehicleId = a.HaulGridId != 0 ? a.HaulGridId : a.GridId;
            if (MyEntities.GetEntityById(vehicleId) is MyCubeGrid v && v != stationGrid && MyCubeGridGroups.Static.Logical.HasSameGroup(v, stationGrid))
                Vehicle = v;
        }

        private IEnumerable<MyInventory> Cargo => Vehicle == null
            ? Enumerable.Empty<MyInventory>()
            : CrewInventory.Stores(Vehicle, A.IdentityId).Select(CrewInventory.InventoryOf).Where(i => i != null);

        private MyInventory Pack => Body.GetInventory(0);

        public int Cost(MyDefinitionId id) => MySession.Static.GetComponent<MySessionComponentEconomy>()?.GetMinimumItemPrice(id) ?? 0;

        public int VehicleCount(MyDefinitionId id) => Cargo.Sum(i => CrewInventory.Count(i, id));

        public int PackCount(MyDefinitionId id) => CrewInventory.Count(Pack, id);

        public int Held(MyDefinitionId id) => VehicleCount(id) + PackCount(id);

        public int Fits(MyDefinitionId id)
        {
            long n = Cargo.Sum(i => (long)CrewInventory.Fits(i, id)) + CrewInventory.Fits(Pack, id);
            return (int)Math.Min(int.MaxValue, n);
        }

        /// <summary>Puts up to <paramref name="n"/> into the vehicle's cargo, then the pack; how many went in.</summary>
        public int Put(MyDefinitionId id, int n)
        {
            int left = n;
            foreach (var inv in Cargo.Append(Pack))
            {
                int fit = Math.Min(left, CrewInventory.Fits(inv, id));
                if (fit <= 0)
                    continue;
                var content = (MyObjectBuilder_PhysicalObject)MyObjectBuilderSerializer.CreateNewObject(id);
                if (inv.AddItems(fit, content))
                    left -= fit;
                if (left <= 0)
                    break;
            }

            return n - left;
        }

        /// <summary>Takes up to <paramref name="n"/> from the vehicle's cargo, then the pack; how many came out.</summary>
        public int Take(MyDefinitionId id, int n)
        {
            int left = n;
            foreach (var inv in Cargo.Append(Pack))
            {
                int have = Math.Min(left, CrewInventory.Count(inv, id));
                if (have <= 0)
                    continue;
                inv.RemoveItemsOfType(have, id);
                left -= have;
                if (left <= 0)
                    break;
            }

            return n - left;
        }
    }

    private sealed class State
    {
        public long StationId;
        public int PriceStamp;
        public double NextAct;
        public double NextTip;
        public Deal Pending;
        public readonly Queue<string> Tips = new();

        /// <summary>Tips told at this station (item, side and price), so a price is told once.</summary>
        public readonly HashSet<string> Told = new();

        /// <summary>Deals looked at since the last price change (items by side, contracts by id).</summary>
        public readonly HashSet<string> Done = new();

        public void Arrive(long stationId, int stamp)
        {
            StationId = stationId;
            PriceStamp = stamp;
            Pending = null;
            Told.Clear();
            Done.Clear();
            Tips.Clear();
        }

        public void NewPrices(int stamp)
        {
            PriceStamp = stamp;
            Done.Clear();
        }
    }
}
