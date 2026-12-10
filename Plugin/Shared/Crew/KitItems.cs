using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Definitions;
using VRage.Game;
using VRage.ObjectBuilders;

namespace Shared.Crew;

/// <summary>
/// The kit items the game has loaded, known by what they do (mod compatibility, 2026-12-09): consumables by their main
/// benefit, bottles by the gas they store (<see cref="KitKinds"/>). One list replaces the medkit, powerkit, radiation
/// kit and bottle ids the broker, orders, purse, supply and needs once named, so a modded kit counts and is bought where
/// the vanilla one isn't loaded.
/// </summary>
internal static class KitItems
{
    private static readonly Dictionary<string, List<MyDefinitionId>> Picks = new();

    private static List<KitCandidate> loaded;

    private static Dictionary<MyDefinitionId, KitCandidate> byId;

    public static void Clear()
    {
        loaded = null;
        byId = null;
        Picks.Clear();
    }

    /// <summary>The item to stock, buy or order for a kit: the vanilla one when loaded, else the best per litre.
    /// Null: none loaded. Meals are picked by what is missing (<see cref="Consumables.Meal"/>), never here.</summary>
    public static MyDefinitionId? Id(KitItem kind, string fuelGas = null)
    {
        var all = Ranked(kind, fuelGas);
        return all.Count == 0 ? null : all[0];
    }

    /// <summary>Every loaded item of a kit's kind, best first (<see cref="KitKinds.Ranked"/>).</summary>
    public static List<MyDefinitionId> Ranked(KitItem kind, string fuelGas = null)
    {
        string key = kind + "|" + fuelGas;
        if (!Picks.TryGetValue(key, out var ids))
        {
            Load();
            ids = new List<MyDefinitionId>();
            foreach (var s in KitKinds.Ranked(kind, loaded, fuelGas))
            {
                if (MyDefinitionId.TryParse(s, out var id))
                    ids.Add(id);
            }

            Picks[key] = ids;
        }

        return ids;
    }

    /// <summary>Whether an item is of a kit's kind (a bottle by its gas; a meal must not hurt).</summary>
    public static bool Is(KitItem kind, MyDefinitionId id, string fuelGas = null)
    {
        Load();
        return byId.TryGetValue(id, out var c) && KitKinds.Is(kind, c, fuelGas);
    }

    private static void Load()
    {
        if (loaded != null)
            return;
        loaded = new List<KitCandidate>();
        byId = new Dictionary<MyDefinitionId, KitCandidate>();
        foreach (var d in MyDefinitionManager.Static.GetAllDefinitions().OfType<MyPhysicalItemDefinition>())
        {
            KitCandidate c = null;
            if (d is MyOxygenContainerDefinition bottle)
                c = new KitCandidate { Gas = bottle.StoredGasId.SubtypeName, Capacity = bottle.Capacity };
            else if (d is MyConsumableItemDefinition && d.Id.TypeId == typeof(MyObjectBuilder_ConsumableItem))
                c = new KitCandidate { Effect = HiredHandsCrewActions.EffectOf(d.Id) };
            if (c == null)
                continue;
            c.Id = d.Id.ToString();
            c.Vanilla = d.Context == null || d.Context.IsBaseGame;
            c.Volume = d.Volume * 1000;
            byId[d.Id] = c;
            if (d.Public && d.Enabled)
                loaded.Add(c);
        }
    }
}
