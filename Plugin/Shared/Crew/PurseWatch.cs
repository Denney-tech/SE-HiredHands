using System;
using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.GameSystems.BankingAndCurrency;
using Sandbox.Game.World;
using Shared.Plugin;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// Crew spend their own pay (Phase 15; user, 2026-12-07). With wages on, a crew member, at its post or out with a squad,
/// orders, from the nearest station of an NPC faction not hostile to its own, what its personal kit lacks
/// that its base's stores can't top up, the next tier's gear it saves for (<see cref="Assignment.Upgrade"/>), and drinks
/// and snacks for its breaks. One order at a time, within its balance and its pack's room, with a delivery fee as when
/// crew other than brokers order. On arrival the goods go into its own inventory, the station is paid, and the mod takes
/// the cost from its balance ("bought-own"). Undelivered goods go back to the station unpaid.
/// </summary>
public static class PurseWatch
{
    private const double ActEvery = 30;

    /// <summary>Treats bought at a time.</summary>
    private const int TreatsAtOnce = 2;

    private const string BoughtOwnEvent = "bought-own";

    private static readonly Dictionary<string, double> NextAct = new();

    private static readonly List<Purchase> InTransit = new();

    /// <summary>Charges delivered but not yet taken off the published balance: the balance they were charged against,
    /// and their sum. Spending waits on them so a stale balance is never spent twice.</summary>
    private static readonly Dictionary<string, (long Before, long Charged)> Unsettled = new();

    private static readonly (KitItem Kind, string Type, string Subtype)[] KitItems =
    {
        (KitItem.Meal, null, null),
        (KitItem.Medkit, "ConsumableItem", "Medkit"),
        (KitItem.Powerkit, "ConsumableItem", "Powerkit"),
        (KitItem.OxygenBottle, "OxygenContainerObject", "OxygenBottle"),
        (KitItem.HydrogenBottle, "GasContainerObject", "HydrogenBottle"),
        (KitItem.RadiationKit, "ConsumableItem", "RadiationKit"),
    };

    public static void Clear()
    {
        NextAct.Clear();
        InTransit.Clear();
        Unsettled.Clear();
    }

    public static void Update(double now)
    {
        foreach (var p in InTransit.Where(p => now >= p.ArriveAt).ToList())
        {
            try
            {
                if (Deliver(p, now))
                    InTransit.Remove(p);
            }
            catch (Exception e)
            {
                InTransit.Remove(p);
                Common.Logger.Error(e, "Own delivery failed");
            }
        }

        foreach (var a in CrewRegistry.All.ToList())
        {
            // Squad crew shop too: a Mercenary is never posted, and buys its next tier's rifle while out with its squad.
            if (!a.Wages || string.IsNullOrEmpty(a.CrewId))
                continue;
            if (NextAct.TryGetValue(a.CrewId, out var at) && now < at)
                continue;
            NextAct[a.CrewId] = now + ActEvery;
            try
            {
                Work(a, now);
            }
            catch (Exception e)
            {
                Common.Logger.Error(e, "Own ordering failed");
            }
        }
    }

    private static void Work(Assignment a, double now)
    {
        if (InTransit.Any(p => p.CrewId == a.CrewId))
            return;
        var body = MySession.Static.Players.TryGetIdentity(a.IdentityId)?.Character;
        var faction = MySession.Static.Factions.GetPlayerFaction(a.IdentityId);
        if (body == null || body.IsDead || faction == null || body.GetInventory() is not MyInventory pack)
            return;
        var home = OrderWatch.HomeOf(a);
        long purse = Purse(a);

        // Gear it already carries is ticked off at no cost.
        foreach (string gear in Promotion.Split(a.Upgrade))
        {
            if (MyDefinitionId.TryParse(gear, out var id) && CrewInventory.Count(pack, id) > 0)
            {
                ModLink.SendEvent(a.IdentityId, BoughtOwnEvent, "0|" + gear + "|" + BrokerWatch.NameOf(id) + "|" + a.CrewId);
                return;
            }
        }

        var offers = OrderWatch.Offers(faction);
        var from = home?.PositionComp.GetPosition() ?? body.PositionComp.GetPosition();
        foreach (var (ids, amount, budget) in Wants(a, body, home, pack, purse))
        {
            foreach (var id in ids)
            {
                if (OrderWatch.Nearest(offers, id, 0, from) is not { } best)
                    continue;
                long unit = best.Offer.PricePerUnit;
                double km = Vector3D.Distance(best.Station.Position, from) / 1000;
                int n = Math.Min(amount, Math.Min(best.Offer.Amount, CrewInventory.Fits(pack, id)));
                while (n > 0 && Procurement.Total(n, unit, km, a.DeliveryFeePercent, a.DeliveryFeePerKm, true) > budget)
                    n--;
                if (n <= 0)
                    continue;
                best.Offer.Amount -= n;
                InTransit.Add(new Purchase
                {
                    CrewId = a.CrewId, StationId = best.Station.Id, StationFactionId = best.Station.FactionId, Item = id, Amount = n, Unit = unit,
                    Fee = Procurement.Fee(unit * n, km, a.DeliveryFeePercent, a.DeliveryFeePerKm, true),
                    ArriveAt = now + Procurement.DeliverySeconds(km, a.DeliveryBaseSeconds, a.DeliveryKmPerMinute),
                });
                return;
            }
        }
    }

    /// <summary>What it would buy, most pressing first: its kit's shortfall the base's stores can't top up, the next
    /// tier's gear, then treats for its breaks when it carries none and isn't saving for gear, with at most a quarter of
    /// its balance (each: the items that would do, best first, how many, and the most it may spend). Without a home grid
    /// (a squad member whose leader is on foot) there are no stores to top up from.</summary>
    private static List<(List<MyDefinitionId> Ids, int Amount, long Budget)> Wants(Assignment a, MyCharacter body, MyCubeGrid home, MyInventory pack, long purse)
    {
        var wants = new List<(List<MyDefinitionId>, int, long)>();
        var world = HiredHandsCrewActions.World();
        var traits = HiredHandsCrewActions.Traits(body);
        var stores = home == null ? new List<MyInventory>() : CrewInventory.Sources(home, a.IdentityId).Select(CrewInventory.InventoryOf).Where(i => i != null).ToList();
        foreach (var (kind, type, subtype) in KitItems)
        {
            int wanted = Provisions.Wanted(kind, a.Kit, a.Role, SurvivalRules.Applies(Provisions.For(kind), world, traits));
            int lacking = wanted - HiredHandsCrewActions.KitCount(pack, kind);
            if (lacking <= 0 || stores.Any(i => HiredHandsCrewActions.KitCount(i, kind) > 0))
                continue;
            var ids = kind == KitItem.Meal ? Meals(SurvivalRules.Threshold(Need.Food, a.Survival, a.InjuredPercent)) : new List<MyDefinitionId> { BrokerWatch.Item(type, subtype) };
            wants.Add((ids, lacking, purse));
        }

        foreach (string gear in Promotion.Split(a.Upgrade))
        {
            if (MyDefinitionId.TryParse(gear, out var id))
                wants.Add((new List<MyDefinitionId> { id }, 1, purse));
        }

        var treats = Morale.TreatSubtypes().Select(s => BrokerWatch.Item("ConsumableItem", s)).ToList();
        if (string.IsNullOrEmpty(a.Upgrade) && treats.All(t => CrewInventory.Count(pack, t) <= 0))
            wants.Add((treats, TreatsAtOnce, purse / 4));
        return wants;
    }

    /// <summary>Meals for its kit: food that doesn't hurt. Those it can eat whole when hungry (at the food threshold,
    /// the routine's rule) come first, the ones that feed most first among them; bigger meals follow, for when no
    /// station has one that fits.</summary>
    private static List<MyDefinitionId> Meals(double foodThreshold)
    {
        return Sandbox.Definitions.MyDefinitionManager.Static.GetAllDefinitions()
            .OfType<Sandbox.Definitions.MyConsumableItemDefinition>()
            .Select(d => (d.Id, Effect: HiredHandsCrewActions.EffectOf(d.Id)))
            .Where(x => x.Effect != null && x.Effect.IsFood && !x.Effect.Hurts && !Morale.IsTreat(x.Id.SubtypeName))
            .OrderByDescending(x => Cooking.EatenWhole(x.Effect, foodThreshold))
            .ThenByDescending(x => Cooking.EatenWhole(x.Effect, foodThreshold) ? x.Effect.Food : -x.Effect.Food)
            .Select(x => x.Id)
            .ToList();
    }

    /// <summary>What it may spend: its published balance, less what it was charged since that the mod hasn't taken off
    /// yet. A new balance (the debit arrived, or a payday) settles the charges.</summary>
    private static long Purse(Assignment a)
    {
        if (!Unsettled.TryGetValue(a.CrewId, out var u))
            return a.Balance;
        if (a.Balance != u.Before)
        {
            Unsettled.Remove(a.CrewId);
            return a.Balance;
        }

        return Math.Max(0, a.Balance - u.Charged);
    }

    /// <summary>Puts the goods into its pack and has it pay; true when done with, false to try again (no room yet).</summary>
    private static bool Deliver(Purchase p, double now)
    {
        var a = CrewRegistry.All.FirstOrDefault(x => x.CrewId == p.CrewId && x.Wages);
        var body = a == null ? null : MySession.Static.Players.TryGetIdentity(a.IdentityId)?.Character;
        var pack = body == null || body.IsDead ? null : body.GetInventory() as MyInventory;
        int put = pack == null ? 0 : Math.Min(p.Amount, CrewInventory.Fits(pack, p.Item));

        // It pays on delivery, from what it holds now: what it can't pay for goes back.
        long purse = a == null ? 0 : Purse(a);
        while (put > 0 && (p.Unit * put) + p.Fee > purse)
            put--;
        if (put > 0 && !pack.AddItems(put, (MyObjectBuilder_PhysicalObject)MyObjectBuilderSerializer.CreateNewObject(p.Item)))
            put = 0;
        if (put <= 0)
        {
            if (a != null && pack != null && (p.Unit * Math.Max(1, put)) + p.Fee <= purse && now - p.ArriveAt < Procurement.RoomWaitSeconds)
                return false;
            Return(p, p.Amount);
            return true;
        }

        long charge = (p.Unit * put) + p.Fee;
        MyBankingSystem.ChangeBalance(p.StationFactionId, charge);
        if (put < p.Amount)
            Return(p, p.Amount - put);
        Unsettled[p.CrewId] = Unsettled.TryGetValue(p.CrewId, out var u) && u.Before == a.Balance ? (u.Before, u.Charged + charge) : (a.Balance, charge);
        string name = put > 1 ? put + " " + BrokerWatch.NameOf(p.Item) : BrokerWatch.NameOf(p.Item);

        // The receipt names the crew member: its identity may change (a recall) before the mod reads it.
        ModLink.SendEvent(a.IdentityId, BoughtOwnEvent, charge + "|" + p.Item + "|" + name + "|" + p.CrewId);
        return true;
    }

    private static void Return(Purchase p, int amount)
    {
        if (BrokerWatch.StationById(p.StationId) is { } station && OrderWatch.OfferOf(station, p.Item) is { } offer)
            offer.Amount += amount;
    }

    private sealed class Purchase
    {
        public string CrewId;
        public long StationId;
        public long StationFactionId;
        public MyDefinitionId Item;
        public int Amount;
        public long Unit;
        public long Fee;
        public double ArriveAt;
    }
}
