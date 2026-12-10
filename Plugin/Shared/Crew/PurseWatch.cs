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
/// the cost from its balance ("bought-own", a numbered receipt the mod acknowledges in <see cref="Assignment.Settled"/>).
/// Undelivered goods go back to the station unpaid.
/// </summary>
public static class PurseWatch
{
    private const double ActEvery = 30;

    /// <summary>Treats bought at a time.</summary>
    private const int TreatsAtOnce = 2;

    private const string BoughtOwnEvent = "bought-own";

    private static readonly Dictionary<string, double> NextAct = new();

    private static readonly List<Purchase> InTransit = new();

    /// <summary>Receipts delivered whose charge the mod hasn't yet taken off the published balance.</summary>
    private static readonly Receipts Unsettled = new();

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
        var world = HiredHandsCrewActions.World(a);
        var traits = HiredHandsCrewActions.Traits(body);
        var stores = home == null ? new List<MyInventory>() : CrewInventory.Sources(home, a.IdentityId).Select(CrewInventory.InventoryOf).Where(i => i != null).ToList();
        foreach (var kind in Provisions.All)
        {
            int wanted = Provisions.Wanted(kind, a.Kit, a.Role, Provisions.Applies(kind, world, traits));
            bool thirst = SurvivalRules.Applies(Need.Thirst, world, traits), diet = SurvivalRules.Applies(Need.Diet, world, traits);
            if (kind == KitItem.Meal && (thirst || diet))
            {
                if (wanted > 0)
                    ModMealWants(wants, a, body, pack, stores, wanted, thirst, diet, SurvivalRules.Applies(Need.Food, world, traits), purse);
                continue;
            }

            int lacking = wanted - HiredHandsCrewActions.KitCount(pack, kind, traits.FuelGas);
            if (lacking <= 0 || stores.Any(i => HiredHandsCrewActions.KitCount(i, kind, traits.FuelGas) > 0))
                continue;
            var ids = kind == KitItem.Meal ? Meals(SurvivalRules.Threshold(Need.Food, a.Survival, a.InjuredPercent), a.Treats) : KitItems.Ranked(kind, traits.FuelGas);
            if (ids.Count == 0)
                continue;
            wants.Add((ids, lacking, purse));
        }

        foreach (string gear in Promotion.Split(a.Upgrade))
        {
            if (MyDefinitionId.TryParse(gear, out var id))
                wants.Add((new List<MyDefinitionId> { id }, 1, purse));
        }

        var treats = Morale.TreatSubtypes(a.Treats).Select(s => BrokerWatch.Item("ConsumableItem", s)).ToList();
        if (string.IsNullOrEmpty(a.Upgrade) && treats.All(t => CrewInventory.Count(pack, t) <= 0))
            wants.Add((treats, TreatsAtOnce, purse / 4));
        return wants;
    }

    /// <summary>
    /// iSurvival's meals for the kit: drinks, and food for its lowest group (a body with Water but vanilla Food: vanilla
    /// meals), each against its own share of the kit (half each, the odd one a drink), so one kind can't fill it however
    /// the purchases fall. An item that does both (water and food groups) is on both lists, and one in the pack counts
    /// for the half that lacks more. A half the home stores can supply is fetched, not bought: for food, one that adds
    /// to its lowest group. iSurvival food (user, 2026-12-10): the lowest group first, then the next best
    /// (<see cref="Consumables.DietShopping"/>); with the half full, a food for the lowest group when nothing held adds to
    /// it, up to <see cref="Consumables.ExtraDietFood"/> over (<see cref="Consumables.DietFoodToBuy"/>).
    /// </summary>
    private static void ModMealWants(List<(List<MyDefinitionId>, int, long)> wants, Assignment a, MyCharacter body, MyInventory pack,
        List<MyInventory> stores, int wanted, bool thirst, bool diet, bool food, long purse)
    {
        var v = HiredHandsCrewActions.ReadVitals(body);
        var drinks = thirst ? ModMeals(true, v, a.Treats) : new List<MyDefinitionId>();
        var foods = diet ? ModMeals(false, v, a.Treats)
            : food ? Meals(SurvivalRules.Threshold(Need.Food, a.Survival, a.InjuredPercent), a.Treats)
            : new List<MyDefinitionId>();
        int forDrinks = drinks.Count == 0 ? 0 : foods.Count == 0 ? wanted : (wanted + 1) / 2;
        int forFoods = foods.Count == 0 ? 0 : wanted - forDrinks;
        var drinkSet = new HashSet<MyDefinitionId>(drinks);
        var foodSet = new HashSet<MyDefinitionId>(foods);
        int drinkLack = forDrinks;
        var heldFood = new List<ItemEffect>(); // one entry per food the kit holds
        var shared = new List<ItemEffect>();
        foreach (var item in pack.GetItems())
        {
            var id = item.Content.GetId();
            int n = Math.Max(0, item.Amount.ToIntSafe());
            bool d = drinkSet.Contains(id), f = foodSet.Contains(id);
            var effect = f ? HiredHandsCrewActions.EffectOf(id) : null;
            for (int k = 0; k < n; k++)
            {
                if (d && f)
                    shared.Add(effect);
                else if (d)
                    drinkLack--;
                else if (f)
                    heldFood.Add(effect);
            }
        }

        foreach (var e in shared)
        {
            // Counted for the half that lacks more; the rest as food, so the extra stays bounded.
            if (drinkLack > forFoods - heldFood.Count)
                drinkLack--;
            else
                heldFood.Add(e);
        }

        if (drinkLack > 0 && !stores.Any(s => Held(s, drinks, null) > 0))
            wants.Add((drinks, drinkLack, purse));
        Func<MyDefinitionId, bool> fills = id => !diet || v.Diet < 0 || Consumables.Lowest(HiredHandsCrewActions.EffectOf(id), v) > 0;
        if (foods.Count == 0 || stores.Any(s => Held(s, foods, fills) > 0))
            return;
        if (!diet)
        {
            if (forFoods > heldFood.Count)
                wants.Add((foods, forFoods - heldFood.Count, purse));
            return;
        }

        // Whether the lowest group is covered goes by all carried food, a mixed item counted as a drink included.
        int buy = Consumables.DietFoodToBuy(forFoods, heldFood.Count, heldFood.Concat(shared), foods.Select(HiredHandsCrewActions.EffectOf), v);
        if (buy <= 0)
            return;
        // Over the half: only what adds to the lowest group.
        var candidates = heldFood.Count >= forFoods ? foods.Where(fills).ToList() : foods;
        if (candidates.Count > 0)
            wants.Add((candidates, buy, purse));
    }

    /// <summary>How many items an inventory holds that are in <paramref name="ids"/> (and pass <paramref name="also"/>).</summary>
    private static int Held(MyInventory inventory, List<MyDefinitionId> ids, Func<MyDefinitionId, bool> also)
    {
        var set = new HashSet<MyDefinitionId>(ids);
        return inventory.GetItems().Where(i => set.Contains(i.Content.GetId()) && (also == null || also(i.Content.GetId())))
            .Sum(i => Math.Max(0, i.Amount.ToIntSafe()));
    }

    /// <summary>Meals for its kit: food that fills the Food stat and doesn't hurt. Those it can eat whole when hungry (at the food threshold,
    /// the routine's rule) come first, the ones that feed most first among them; bigger meals follow, for when no
    /// station has one that fits.</summary>
    private static List<MyDefinitionId> Meals(double foodThreshold, string treats)
    {
        return Sandbox.Definitions.MyDefinitionManager.Static.GetAllDefinitions()
            .OfType<Sandbox.Definitions.MyConsumableItemDefinition>()
            .Select(d => (d.Id, Effect: HiredHandsCrewActions.EffectOf(d.Id)))
            .Where(x => x.Effect != null && x.Effect.IsFood && x.Effect.Food > 0 && !x.Effect.Hurts && !Morale.IsTreat(x.Id.SubtypeName, treats))
            .OrderByDescending(x => Cooking.EatenWhole(x.Effect, foodThreshold))
            .ThenByDescending(x => Cooking.EatenWhole(x.Effect, foodThreshold) ? x.Effect.Feeds : -x.Effect.Feeds)
            .Select(x => x.Id)
            .ToList();
    }

    /// <summary>iSurvival's meals for its kit: food and drink by its definition (<see cref="ItemEffect.IsFood"/>, what
    /// crew fetch and eat as meals, so not a medkit with a sip of water), nothing that hurts and no treat. Drinks, the
    /// most water first, or food by <see cref="Consumables.DietShopping"/> (its lowest group first, then the next best).
    /// An item that does both is on both lists.</summary>
    private static List<MyDefinitionId> ModMeals(bool drinks, Vitals v, string treats)
    {
        var all = Sandbox.Definitions.MyDefinitionManager.Static.GetAllDefinitions()
            .OfType<Sandbox.Definitions.MyConsumableItemDefinition>()
            .Select(d => (d.Id, Effect: HiredHandsCrewActions.EffectOf(d.Id)))
            .Where(x => x.Effect != null && x.Effect.IsFood && !x.Effect.Hurts && !Morale.IsTreat(x.Id.SubtypeName, treats));
        if (drinks)
            return all.Where(x => x.Effect.Water > 0).OrderByDescending(x => x.Effect.Water).Select(x => x.Id).ToList();
        var ids = all.ToDictionary(x => x.Effect, x => x.Id);
        return Consumables.DietShopping(ids.Keys, v).Select(e => ids[e]).ToList();
    }

    /// <summary>What it may spend: its published balance, less the receipts the mod hasn't acknowledged yet
    /// (<see cref="Assignment.Settled"/>).</summary>
    private static long Purse(Assignment a) => Unsettled.Available(a.CrewId, a.Balance, a.Settled);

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
        long number = Unsettled.Add(p.CrewId, charge);
        string name = put > 1 ? put + " " + BrokerWatch.NameOf(p.Item) : BrokerWatch.NameOf(p.Item);

        // The receipt names the crew member (its identity may change, a recall, before the mod reads it) and is numbered
        // for the mod to acknowledge.
        ModLink.SendEvent(a.IdentityId, BoughtOwnEvent, charge + "|" + p.Item + "|" + name + "|" + p.CrewId + "|" + number);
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
