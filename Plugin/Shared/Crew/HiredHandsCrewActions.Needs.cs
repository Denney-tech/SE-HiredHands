using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HiredHands.Core;
using Sandbox;
using Sandbox.Common.ObjectBuilders.Definitions;
using Sandbox.Definitions;
using Sandbox.Engine.Physics;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Blocks;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Character.Components;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.Definitions.Components;
using Sandbox.Game.EntityComponents;
using Sandbox.Game.GameSystems;
using Sandbox.Game.GameSystems.Conveyors;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using Shared.Plugin;
using SpaceEngineers.Game.AI;
using SpaceEngineers.Game.EntityComponents.GameLogic;
using VRage;
using VRage.Game;
using VRage.Game.AI;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.Network;
using VRage.ObjectBuilders;
using VRage.Utils;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// Crew survive as players do (Phase 11, <see cref="SurvivalRules"/>; user decisions 2026-11-28). Twice a second the
/// watch reads the body's levels, gives the next body the levels the record kept, reports them to the mod every
/// 30 s, says "hungry", "low-oxygen" and the like once when a need turns low, and sees to what it can on the spot:
/// eating something carried or using a kit, the player's way (the inventory's own consume call). What needs a walk,
/// a refill block, a seat, a shelter or the stores, the tree's Needs branch does (HH_SeeToNeeds and the actions after
/// it). Out of a fight and short of critical, supplies are spared: free recovery, then food that helps, then a block
/// or shelter, then a kit. A squad member goes off alone only at critical ("sheltering", "recovered",
/// "nowhere-to-recover").
/// </summary>
public partial class HiredHandsCrewActions
{
    private const double CareSearchSeconds = 5;

    private const double FightSeconds = 10;

    /// <summary>How close the aim must be to fire on the move: the path keeps turning the body, so the game's 3 degrees
    /// for a bot standing still left a walk 3-10 degrees off most of the time and holding fire (scenario, 2026-12-03).</summary>
    private const float ReturnFireAimDegrees = 6f;

    private static readonly MyStringHash RadiationStat = MyStringHash.GetOrCompute("Radiation");

    private static readonly MyStringHash ImmunityStat = MyStringHash.GetOrCompute("RadiationImmunity");

    // iSurvival's stats (mod compatibility, 2026-12-09): its body stats, and the stats its food adds to the groups through.
    private static readonly MyStringHash WaterStat = MyStringHash.GetOrCompute("Water");

    private static readonly MyStringHash FatigueStat = MyStringHash.GetOrCompute("Fatigue");

    private static readonly MyStringHash StomachStat = MyStringHash.GetOrCompute("Stomach");

    private static readonly MyStringHash[] GroupStats =
        { MyStringHash.GetOrCompute("Carbs"), MyStringHash.GetOrCompute("Protein"), MyStringHash.GetOrCompute("Vitamins"), MyStringHash.GetOrCompute("Fats") };

    private static readonly MyStringHash[] EatStats =
        { MyStringHash.GetOrCompute("EatCarbs"), MyStringHash.GetOrCompute("EatProtein"), MyStringHash.GetOrCompute("EatVitamins"), MyStringHash.GetOrCompute("EatFats") };

    private static readonly FieldInfo TargetLastSeenField =
        typeof(MyCombatAstronautActions).GetField("m_targetLastSeenMs", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly MethodInfo ConsumeImplementation =
        typeof(MyInventory).GetMethod("InventoryConsumeItem_Implementation", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>The body the record's levels were given to.</summary>
    private long m_vitalsBody;

    private double m_nextVitalsReport;

    private double m_lastRadiation = -1;

    private bool m_radiationFalling;

    /// <summary>Needs said low on the radio, until they are fine again.</summary>
    private readonly HashSet<Need> m_saidLow = new();

    /// <summary>What the Needs branch is doing: the need, the step and its block (a refill block, a seat, a shelter's
    /// block or a store).</summary>
    private Need m_careNeed;

    private CareStep m_careStep;

    private MyTerminalBlock m_careBlock;

    private bool m_careAlone;

    private bool m_saidNowhere;

    /// <summary>When this crew member last asked the mod to stand it down for want of air (it repeats after 30 s if the
    /// mod hasn't).</summary>
    private double m_askedAirStandby = double.MinValue;

    private double m_nextCareSearch;

    private int m_lastCareFrame = -1;

    /// <summary>Walks that found nowhere to go, until when they are tried again.</summary>
    private readonly Dictionary<(Need, CareStep), double> m_noCareUntil = new();

    /// <summary>Blocks that turned out no shelter (the bot was still exposed there).</summary>
    private readonly HashSet<long> m_noShelter = new();

    /// <summary>A need that sends a fighter back is low (<see cref="SurvivalRules.Defensive"/>): no chasing.</summary>
    private bool m_defensive;

    /// <summary>The walk to care is firing at the target (the game's ShootTarget, begun and not yet ended).</summary>
    private bool m_returningFire;

    /// <summary>Why the walk to care last held its fire, or "firing" (read by the scenarios).</summary>
    private string m_returnFireState = string.Empty;

    /// <summary>The character it was fighting when it fell back: the walk takes the game's one target slot
    /// (AiTargetBase) for its destination, so the enemy is kept here.</summary>
    private MyCharacter m_enemy;

    /// <summary>When the walk last saw <see cref="m_enemy"/> (it counts as fighting for 10 s after).</summary>
    private int m_enemySeenMs;

    private readonly List<MyPhysics.HitInfo> m_fireHits = new();

    /// <summary>When a starving bot resting in bed next looks for food in the stores.</summary>
    private double m_nextRestCheck;

    /// <summary>The bot's body, for the hazard pass.</summary>
    internal MyCharacter Body => Bot?.HumanoidEntity;

    // ---- The watch ----

    /// <summary>Levels, the record's carried-over levels, reports, radio, and what can be seen to on the spot.</summary>
    internal void WatchNeeds(double now)
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || character.IsDead || character.MarkedForClose || character.StatComp == null)
        {
            m_defensive = false;
            return;
        }

        if (m_vitalsBody != character.EntityId)
        {
            m_vitalsBody = character.EntityId;
            ApplyVitals(character, Vitals.Decode(a.Vitals));
            m_nextVitalsReport = now + SurvivalRules.ReportSeconds;
            m_saidLow.Clear();
        }

        var v = ReadVitals(character);
        if (now >= m_nextVitalsReport)
        {
            m_nextVitalsReport = now + SurvivalRules.ReportSeconds;
            ModLink.SendVitals(a.IdentityId, v);
        }

        m_radiationFalling = v.Radiation >= 0 && m_lastRadiation >= 0 && v.Radiation < m_lastRadiation - 0.0005;
        m_lastRadiation = v.Radiation;

        var levels = Levels(a, character, v);
        m_defensive = SurvivalRules.Defensive(levels);
        foreach (var n in SurvivalRules.All)
        {
            levels.TryGetValue(n, out var level);
            if (level == NeedLevel.Ok)
            {
                m_saidLow.Remove(n);
                continue;
            }

            string said = SurvivalRules.LowEvent(n);
            if (!string.IsNullOrEmpty(said) && m_saidLow.Add(n))
                ModLink.SendEvent(a.IdentityId, said, Percent(v.Get(n)));
        }

        // The tree is seeing to a need. Staying aboard for air can last as long as the leader is out in vacuum: what
        // it carries (a meal, a kit) still goes, without leaving the seat.
        if (m_careBlock != null && !m_aboard)
            return;
        bool fighting = Fighting();
        foreach (var n in Urgent(levels))
        {
            if ((m_careBlock == null || n != Need.Air) && SeeToOnTheSpot(a, character, v, n, levels[n], fighting, m_careBlock != null))
                break;
        }
    }

    /// <summary>
    /// Goes down the need's steps: free recovery means nothing to do; eating or a kit happens here and now (when no
    /// item's effect is still working: the game's own rule); a walk is left to the tree's Needs branch. True when the
    /// need is seen to (or will be). <paramref name="inPlace"/>: only what it carries, no walk.
    /// </summary>
    private bool SeeToOnTheSpot(Assignment a, MyCharacter character, Vitals v, Need need, NeedLevel level, bool fighting, bool inPlace = false)
    {
        foreach (var step in SurvivalRules.Steps(need, level, fighting, FreeRecovery(character, need, a)))
        {
            switch (step)
            {
                case CareStep.Recovering:
                    return true;
                case CareStep.Eat:
                {
                    var item = MealFor(character, v, need, a, level);
                    if (item != null)
                        return Use(a, character, item);
                    break;
                }

                case CareStep.Kit:
                {
                    var item = Consumables.Kit(Carried(character), need);
                    if (item != null)
                        return Use(a, character, item);
                    break;
                }

                default:
                    // A walk: the tree finds its block (HH_SeeToNeeds); a squad member goes only at critical or falling
                    // back from a fight, and a walk with nowhere to go lately gives way to the next step.
                    if (inPlace || !SurvivalRules.GoesAlone(a.InGroup, need, level, fighting) || (m_noCareUntil.TryGetValue((need, step), out var until) && Now < until))
                        continue;
                    return true;
            }
        }

        return false;
    }

    /// <summary>What to eat for a need: food when hungry (harmful food only when starving), a meal that heals or lowers
    /// radiation while food has room for it.</summary>
    private ItemEffect MealFor(MyCharacter character, Vitals v, Need need, Assignment a, NeedLevel level)
    {
        var carried = Carried(character);
        double food = v.Food < 0 ? 0 : v.Food;
        switch (need)
        {
            case Need.Thirst:
                return Consumables.Drink(carried, v.Water < 0 ? 0 : v.Water);
            case Need.Diet:
                return Consumables.DietMeal(carried, v);
            case Need.Food:
                return Consumables.Meal(carried, food, v.Health, SurvivalRules.Threshold(Need.Health, a.Survival, a.InjuredPercent), level == NeedLevel.Critical, false);
            case Need.Health:
                return v.Food < 0 ? null : Consumables.HealingMeal(carried, food);
            case Need.Radiation:
                return v.Food < 0 ? null : Consumables.RadiationMeal(carried, food);
            default:
                return null;
        }
    }

    /// <summary>Uses one of an item the player's way: the inventory's server call, which applies the item's effects
    /// and refuses while another works.</summary>
    private bool Use(Assignment a, MyCharacter character, ItemEffect item)
    {
        if (!MyDefinitionId.TryParse(item.Id, out var id) || EffectWorking(character) || ConsumeImplementation == null)
            return false;
        var inventory = character.GetInventory();
        if (inventory == null || CrewInventory.Count(inventory, id) <= 0)
            return false;
        using (MyEventContext.Set(default, null, true))
            ConsumeImplementation.Invoke(inventory, new object[] { (MyFixedPoint)1, (SerializableDefinitionId)id, character.EntityId });
        var name = MyDefinitionManager.Static.GetPhysicalItemDefinition(id)?.DisplayNameText ?? id.SubtypeName;
        ModLink.SendEvent(a.IdentityId, item.IsFood ? "ate" : "used", name);
        // A configured treat counts for morale whatever it does most (a snack that is mostly energy); other items only
        // as food.
        bool treat = Morale.IsTreat(id.SubtypeName, a.Treats);
        if (item.IsFood || treat)
            ModLink.SendEvent(a.IdentityId, "meal", treat ? "treat" : IsCooked(id) ? "cooked" : "ration");
        return true;
    }

    /// <summary>Items a loaded recipe makes (a chef's or a Food Processor's meals): eating one is a cooked meal for
    /// morale, anything else a ration (Phase 15).</summary>
    private static HashSet<MyDefinitionId> s_cooked;

    private static bool IsCooked(MyDefinitionId id)
    {
        if (s_cooked == null)
        {
            s_cooked = new HashSet<MyDefinitionId>();
            foreach (var b in MyDefinitionManager.Static.GetBlueprintDefinitions())
            {
                if (b?.Results != null && b.Results.Length == 1 && b.Prerequisites != null && b.Prerequisites.Length > 0)
                    s_cooked.Add(b.Results[0].Id);
            }
        }

        return s_cooked.Contains(id);
    }

    /// <summary>An item id's subtype ("MyObjectBuilder_ConsumableItem/CosmicCoffee": "CosmicCoffee").</summary>
    internal static string Subtype(string id)
    {
        int slash = (id ?? string.Empty).IndexOf('/');
        return slash < 0 ? id ?? string.Empty : id.Substring(slash + 1);
    }

    /// <summary>Whether a consumable's effect still works on the body (the regeneration of breathable air aside), as
    /// the consume call checks.</summary>
    private static bool EffectWorking(MyCharacter character)
    {
        List<MyEntityStatRegenEffect> ignored = null;
        if (character.StatComp.TryGetScript<MySpaceStatEffect>(out var script) && script.GetAutoHealingEffect() is { } regen)
            ignored = new List<MyEntityStatRegenEffect> { regen };
        return character.StatComp.HasAnyComsumableEffect(ignored) || character.SuitBattery?.HasAnyComsumableEffect() == true;
    }

    /// <summary>The needs that want seeing to, most urgent first; health is left out while a medic treats or comes.</summary>
    private IEnumerable<Need> Urgent(Dictionary<Need, NeedLevel> levels)
    {
        var a = Assignment;
        var left = new Dictionary<Need, NeedLevel>(levels);
        if (a != null && (CrewRegistry.Treatments.IsUnderTreatment(a.IdentityId, Now) || Reservations.IsHeldByOther(a.IdentityId, PatientKey(a.IdentityId), Now)))
            left.Remove(Need.Health);
        while (SurvivalRules.Worst(left) is Need n)
        {
            yield return n;
            left.Remove(n);
        }
    }

    private static Dictionary<Need, NeedLevel> Levels(Assignment a, MyCharacter character, Vitals v)
    {
        var world = World(a);
        var suit = Traits(character);
        double radiationCritical = 0;
        if (character.StatComp.TryGetStat(RadiationStat, out var radiation) && radiation.StatDefinition is MyRadiationStatDefinition rd)
            radiationCritical = rd.CriticalLevel;
        double airDamage = character.Definition?.PressureLevelForLowDamage ?? 0;
        var levels = new Dictionary<Need, NeedLevel>();
        foreach (var n in SurvivalRules.All)
        {
            levels[n] = SurvivalRules.Applies(n, world, suit)
                ? SurvivalRules.Level(n, v.Get(n), SurvivalRules.Threshold(n, a.Survival, a.InjuredPercent), n == Need.Air ? airDamage : radiationCritical)
                : NeedLevel.Ok;
        }

        return levels;
    }

    /// <summary>Free recovery: health regenerating in breathable air past the threshold (the game's regeneration effect
    /// is on and reaches it), radiation falling where the bot is.</summary>
    private bool FreeRecovery(MyCharacter character, Need need, Assignment a)
    {
        if (need == Need.Radiation)
            return m_radiationFalling;
        if (need != Need.Health || !character.StatComp.TryGetScript<MySpaceStatEffect>(out var script) || script.GetAutoHealingEffect() == null)
            return false;
        var health = character.StatComp.Health;
        return health != null && health.MaxValue > 0
            && MySpaceStatEffect.MAX_REGEN_HEALTH_RATIO * 100f / health.MaxValue >= SurvivalRules.Threshold(Need.Health, a.Survival, a.InjuredPercent);
    }

    /// <summary>Whether the bot saw its combat target in the last 10 s.</summary>
    private bool Fighting()
    {
        int now = MySandboxGame.TotalGamePlayTimeInMilliseconds;
        if (m_enemySeenMs > 0 && now - m_enemySeenMs < FightSeconds * 1000)
            return true; // the walk to care still sees the enemy it fell back from
        if (TargetLastSeenField?.GetValue(this) is not int seen || seen <= 0)
            return false;
        return now - seen < FightSeconds * 1000;
    }

    // ---- Levels ----

    internal static SurvivalWorld World()
    {
        var s = MySession.Static.Settings;
        return new SurvivalWorld { Oxygen = s.EnableOxygen, Jetpack = s.EnableJetpack, FoodRate = s.FoodConsumptionRate, Radiation = s.EnableRadiation };
    }

    /// <summary>The world's survival settings for a crew member: other mods' needs as its assignment's Survival/ModNeeds says.</summary>
    internal static SurvivalWorld World(Assignment a)
    {
        var w = World();
        w.ModNeeds = a?.Survival == null || a.Survival.ModNeeds;
        return w;
    }

    internal static SuitTraits Traits(MyCharacter c)
    {
        var d = c.Definition;
        var fuel = FuelOf(c);
        return new SuitTraits
        {
            UsesOxygen = d != null && d.OxygenConsumption > 0 && c.OxygenComponent?.ContainsGasStorage(MyCharacterOxygenComponent.OxygenId) == true,
            HydrogenJetpack = d?.Jetpack?.ThrustProperties?.FuelConverter != null && c.OxygenComponent?.ContainsGasStorage(fuel) == true,
            FuelGas = fuel.SubtypeName,
            HasFood = c.StatComp?.TryGetStat(FoodStat, out _) == true,
            HasRadiation = c.StatComp?.TryGetStat(RadiationStat, out _) == true,
            HasWater = c.StatComp?.TryGetStat(WaterStat, out _) == true,
            HasFatigue = c.StatComp?.TryGetStat(FatigueStat, out _) == true,
            HasDiet = c.StatComp != null && GroupStats.All(g => c.StatComp.TryGetStat(g, out _)),
            UnlimitedEnergy = d == null || d.UnlimitedSuitEnergy || c.SuitBattery == null,
            Breathes = c.OxygenComponent?.NeedsOxygenFromSuit == true,
        };
    }

    /// <summary>The gas a body's jetpack burns: hydrogen, unless another mod's suit names another gas
    /// (<see cref="Need.Hydrogen"/> is that fuel).</summary>
    internal static MyDefinitionId FuelOf(MyCharacter c)
    {
        var fuel = c?.Definition?.Jetpack?.ThrustProperties?.FuelConverter;
        return fuel != null && ((MyDefinitionId)fuel.FuelId).TypeId == typeof(VRage.Game.ObjectBuilders.Definitions.MyObjectBuilder_GasProperties) ? (MyDefinitionId)fuel.FuelId : MyCharacterOxygenComponent.HydrogenId;
    }

    /// <summary>The body's levels as shares; <see cref="Vitals.None"/> for what it lacks.</summary>
    internal static Vitals ReadVitals(MyCharacter c)
    {
        var suit = Traits(c);
        var v = new Vitals
        {
            Health = c.StatComp?.Health != null ? c.StatComp.HealthRatio : Vitals.None,
            Energy = suit.UnlimitedEnergy ? Vitals.None : c.SuitEnergyLevel,
            Oxygen = suit.UsesOxygen ? c.OxygenComponent.GetGasFillLevel(MyCharacterOxygenComponent.OxygenId) : Vitals.None,
            Hydrogen = suit.HydrogenJetpack ? c.OxygenComponent.GetGasFillLevel(FuelOf(c)) : Vitals.None,
            Food = Share(c, FoodStat),
            Radiation = Share(c, RadiationStat),
            Immunity = Share(c, ImmunityStat),
            Air = suit.Breathes && c.OxygenComponent != null ? c.OxygenComponent.EnvironmentOxygenLevel : Vitals.None,
            Water = Share(c, WaterStat),
            Fatigue = Share(c, FatigueStat),
            Carbs = Share(c, GroupStats[0]),
            Protein = Share(c, GroupStats[1]),
            Vitamins = Share(c, GroupStats[2]),
            Fats = Share(c, GroupStats[3]),
            Stomach = Share(c, StomachStat),
        };
        return v;
    }

    /// <summary>Gives a new body the levels its record kept (once per body).</summary>
    private static void ApplyVitals(MyCharacter c, Vitals v)
    {
        if (v.IsEmpty)
            return;
        var suit = Traits(c);
        SetShare(c, HealthStat, v.Health);
        SetShare(c, FoodStat, v.Food);
        SetShare(c, RadiationStat, v.Radiation);
        SetShare(c, ImmunityStat, v.Immunity);
        SetShare(c, WaterStat, v.Water);
        SetShare(c, FatigueStat, v.Fatigue);
        SetShare(c, GroupStats[0], v.Carbs);
        SetShare(c, GroupStats[1], v.Protein);
        SetShare(c, GroupStats[2], v.Vitamins);
        SetShare(c, GroupStats[3], v.Fats);
        if (v.Energy >= 0 && !suit.UnlimitedEnergy)
            c.SuitBattery.ResourceSource.SetRemainingCapacityByType(MyResourceDistributorComponent.ElectricityId, (float)v.Energy * 1E-05f);
        if (v.Oxygen >= 0 && suit.UsesOxygen)
        {
            var id = MyCharacterOxygenComponent.OxygenId;
            c.OxygenComponent.UpdateStoredGasLevel(ref id, (float)v.Oxygen);
        }

        if (v.Hydrogen >= 0 && suit.HydrogenJetpack)
        {
            var id = FuelOf(c);
            c.OxygenComponent.UpdateStoredGasLevel(ref id, (float)v.Hydrogen);
        }
    }

    private static double Share(MyCharacter c, MyStringHash stat)
    {
        return c.StatComp != null && c.StatComp.TryGetStat(stat, out var s) && s.MaxValue > 0 ? s.Value / s.MaxValue : Vitals.None;
    }

    private static void SetShare(MyCharacter c, MyStringHash stat, double share)
    {
        if (share >= 0 && c.StatComp != null && c.StatComp.TryGetStat(stat, out var s) && s.MaxValue > 0)
            s.Value = (float)(Math.Max(share, stat == HealthStat ? 0.01 : 0) * s.MaxValue);
    }

    private static string Percent(double share)
    {
        return share < 0 ? string.Empty : ((int)Math.Round(share * 100)) + "%";
    }

    // ---- Items ----

    /// <summary>What an item does in all, as shares (<see cref="ItemEffect"/>), from its definition.</summary>
    internal static ItemEffect EffectOf(MyDefinitionId id)
    {
        var e = new ItemEffect { Id = id.ToString() };
        // TryGet: for a missing id the game's GetPhysicalItemDefinition hands back some other item's definition.
        if (!MyDefinitionManager.Static.TryGetPhysicalItemDefinition(id, out var d) || d is not MyConsumableItemDefinition c || c.Stats == null)
            return e;
        foreach (var s in c.Stats)
        {
            double total = s.Value * Math.Max(1, s.Time);
            if (s.NameHash == HealthStat)
                e.Health += total;
            else if (s.NameHash == FoodStat)
                e.Food += total;
            else if (s.NameHash == RadiationStat)
                e.Radiation += total;
            else if (s.NameHash == ImmunityStat)
                e.Immunity += total;
            else if (s.NameHash == EnergyStat)
                e.Energy += total;
            else if (s.NameHash == WaterStat)
                e.Water += total;
            else if (s.NameHash == EatStats[0])
                e.Carbs += total;
            else if (s.NameHash == EatStats[1])
                e.Protein += total;
            else if (s.NameHash == EatStats[2])
                e.Vitamins += total;
            else if (s.NameHash == EatStats[3])
                e.Fats += total;
        }

        return e;
    }

    /// <summary>The consumables a character carries, one entry per kind.</summary>
    private static List<ItemEffect> Carried(MyCharacter character)
    {
        var inventory = character.GetInventory();
        return inventory == null
            ? new List<ItemEffect>()
            : inventory.GetItems().Select(i => i.Content.GetId()).Where(id => id.TypeId == typeof(MyObjectBuilder_ConsumableItem)).Distinct().Select(EffectOf).ToList();
    }

    /// <summary>Whether an item is one of a kit's kind (<see cref="KitItems"/>): a meal is food that doesn't hurt, the
    /// kits go by what they do most, bottles by their gas (the fuel bottle by <paramref name="fuelGas"/>).</summary>
    internal static bool IsKitItem(KitItem kind, MyDefinitionId id, string fuelGas = null)
    {
        return KitItems.Is(kind, id, fuelGas);
    }

    /// <summary>How many of a kit's kind an inventory holds.</summary>
    internal static int KitCount(MyInventory inventory, KitItem kind, string fuelGas = null)
    {
        return inventory.GetItems().Where(i => IsKitItem(kind, i.Content.GetId(), fuelGas)).Sum(i => (int)i.Amount);
    }

    /// <summary>How many of each kind this crew member should keep (none where the need doesn't apply).</summary>
    private static int KitWanted(Assignment a, MyCharacter character, KitItem kind)
    {
        return Provisions.Wanted(kind, a.Kit, a.Role, Provisions.Applies(kind, World(a), Traits(character)));
    }

    /// <summary>How a crew member's needs stand now (none apply without an assignment).</summary>
    internal static Dictionary<Need, NeedLevel> LevelsOf(Assignment a, MyCharacter c)
    {
        return a == null || c?.StatComp == null ? new Dictionary<Need, NeedLevel>() : Levels(a, c, ReadVitals(c));
    }

    /// <summary>What a supplier brings a crew member whose need is low and who carries nothing for it: a kit's worth of
    /// each such item on offer, from the stores or what the supplier carries (the meal it will eat whole when hungry,
    /// bottles, kits).</summary>
    internal static void AddCrewKit(Assignment crew, MyCharacter person, List<MyDefinitionId> offered, List<KeyValuePair<MyDefinitionId, int>> items)
    {
        var inventory = person.GetInventory();
        var levels = LevelsOf(crew, person);
        string fuel = FuelOf(person).SubtypeName;
        foreach (var kind in Provisions.All)
        {
            var low = Provisions.Serves(kind).Where(n => levels.TryGetValue(n, out var l) && l != NeedLevel.Ok).ToList();
            if (low.Count == 0 || items.Any(kv => IsKitItem(kind, kv.Key, fuel)) || (kind != KitItem.Meal && KitCount(inventory, kind, fuel) > 0))
                continue;
            int want = KitWanted(crew, person, kind);
            var ids = offered.Where(id => IsKitItem(kind, id, fuel)).ToList();
            if (want <= 0 || ids.Count == 0)
                continue;
            MyDefinitionId pick = ids[0];
            if (kind == KitItem.Meal)
            {
                var meal = MealToBring(crew, person, low, ids.Select(EffectOf).ToList());
                if (meal == null)
                    continue; // it carries what each low need wants, or nothing on offer helps
                pick = ids.First(id => id.ToString() == meal.Id);
            }
            else if (!KitKinds.IsBottle(kind))
            {
                pick = ids.OrderByDescending(id => Consumables.Gain(EffectOf(id), Provisions.For(kind))).First();
            }

            items.Add(new KeyValuePair<MyDefinitionId, int>(pick, want));
        }
    }

    /// <summary>The meal a supplier brings for the low needs, in turn: one each needs only when nothing carried serves
    /// it (a drink for iSurvival's thirst, food for its lowest group, vanilla food eaten whole at its threshold); the
    /// first such need something on offer helps. Null: none.</summary>
    private static ItemEffect MealToBring(Assignment crew, MyCharacter person, List<Need> low, List<ItemEffect> offered)
    {
        var carried = Carried(person);
        var v = ReadVitals(person);
        double foodThreshold = SurvivalRules.Threshold(Need.Food, crew.Survival, crew.InjuredPercent);
        foreach (var need in low)
        {
            ItemEffect meal;
            switch (need)
            {
                case Need.Thirst:
                    if (Consumables.Drink(carried, Math.Max(0, v.Water)) != null)
                        continue;
                    meal = Consumables.Drink(offered, Math.Max(0, v.Water));
                    break;
                case Need.Diet:
                    if (Consumables.DietMeal(carried, v) != null)
                        continue;
                    meal = Consumables.DietMeal(offered, v);
                    break;
                default:
                    if (carried.Any(i => i.Food > 0 && !i.Hurts))
                        continue;
                    meal = Consumables.Meal(offered, foodThreshold, 1, 0, false, true);
                    break;
            }

            if (meal != null)
                return meal;
        }

        return null;
    }

    // ---- The tree's Needs branch ----

    /// <summary>
    /// Whether a need wants a walk (the watch sees to the rest): to a refill block or seat, a shelter, or the stores.
    /// Keeps the block it walks to while still useful; looks for one every 5 s. A squad member goes only at critical,
    /// and says "sheltering" (or once "nowhere-to-recover" when nothing is in reach).
    /// </summary>
    [MyBehaviorTreeAction("HH_SeeToNeeds", ReturnsRunning = false)]
    protected MyBehaviorTreeState SeeToNeeds()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character?.StatComp == null || character.IsDead)
            return MyBehaviorTreeState.FAILURE;
        var v = ReadVitals(character);
        bool fighting = Fighting();
        if (m_careBlock != null && m_careNeed != Need.Air && Breathing(character) && v.Air >= 0 && v.Air < AirWanted(a, character))
            FinishCare(a, false); // the air ran low during other care (resting for food, say): air comes first

        if (m_careBlock != null)
        {
            if (fighting && (!SurvivalRules.Retreats(m_careNeed) || m_careStep == CareStep.Rest || m_aboard))
            {
                // Hydrogen, a starving rest and staying aboard wait out a fight; the combat branches take over.
                FinishCare(a, false);
                return MyBehaviorTreeState.FAILURE;
            }

            bool met = CareMet(a, character, v);
            if (met || !StillUseful(a, m_careBlock, m_careNeed, m_careStep))
            {
                FinishCare(a, met);
                return MyBehaviorTreeState.FAILURE;
            }

            return MyBehaviorTreeState.SUCCESS;
        }

        if (!fighting && StayAboard(a, character))
            return MyBehaviorTreeState.SUCCESS;
        var levels = Levels(a, character, v);
        bool shortOfAir = levels.TryGetValue(Need.Air, out var air) && air != NeedLevel.Ok;
        double sinceSearch = Now - (m_nextCareSearch - CareSearchSeconds);
        if (Now < m_nextCareSearch && !(shortOfAir && sinceSearch >= 1))
            return MyBehaviorTreeState.FAILURE; // short of air, it looks every second
        m_nextCareSearch = Now + CareSearchSeconds;
        foreach (var need in Urgent(levels))
        {
            var level = levels[need];
            if (!SurvivalRules.GoesAlone(a.InGroup, need, level, fighting))
                continue;
            foreach (var step in SurvivalRules.Steps(need, level, fighting, FreeRecovery(character, need, a)))
            {
                if (step == CareStep.Recovering)
                    break;
                if (step == CareStep.Eat || step == CareStep.Kit)
                {
                    bool can = step == CareStep.Eat ? MealFor(character, v, need, a, level) != null : Consumables.Kit(Carried(character), need) != null;
                    if (can)
                        break; // the watch uses it
                    continue;
                }

                var block = FindCare(a, character, need, step, level);
                if (block == null && step == CareStep.Air && !SealRoom(a, character) // nowhere with air to go: shut the doors that let this room's air out
                    && level == NeedLevel.Critical && Now - m_askedAirStandby >= 30)
                {
                    // Nothing to shut either (user, 2026-12-09): the mod takes the body away until a spawn point has air.
                    // Air gone at once can bring this before the watch says so, and the body goes with the answer.
                    m_askedAirStandby = Now;
                    if (m_saidLow.Add(Need.Air))
                        ModLink.SendEvent(a.IdentityId, SurvivalRules.ShortOfAirEvent, Percent(v.Get(Need.Air)));
                    Common.Logger.Info($"Crew {a.CrewId} has no air anywhere in reach and goes on standby");
                    ModLink.SendEvent(a.IdentityId, SurvivalRules.NoAirStandbyEvent, string.Empty);
                }

                if (block == null)
                {
                    m_noCareUntil[(need, step)] = Now + (need == Need.Air ? CareSearchSeconds : 30);
                    continue;
                }

                m_noCareUntil.Remove((need, step));
                if (step == CareStep.Air && block is MyCockpit)
                    CrewRegistry.Reservations.TryReserve(a.IdentityId, SeatKey(block.EntityId), Now);
                m_careNeed = need;
                m_careStep = step;
                m_careBlock = block;
                m_careAlone = a.InGroup;
                m_lastCareFrame = -1;
                m_nextRestCheck = Now + CareSearchSeconds;
                if (fighting)
                    ModLink.SendEvent(a.IdentityId, SurvivalRules.FallingBackEvent, block.DisplayNameText);
                else if (step == CareStep.Rest && need == Need.Food)
                    ModLink.SendEvent(a.IdentityId, SurvivalRules.StarvingEvent, block.DisplayNameText);
                else if (m_careAlone)
                    ModLink.SendEvent(a.IdentityId, SurvivalRules.ShelteringEvent, block.DisplayNameText);
                return MyBehaviorTreeState.SUCCESS;
            }

            // Nowhere to go: a squad member at critical, or anyone falling back, fights on (defensively) and says so once.
            if (((a.InGroup && level == NeedLevel.Critical) || (fighting && SurvivalRules.Retreats(need))) && !m_saidNowhere)
            {
                m_saidNowhere = true;
                ModLink.SendEvent(a.IdentityId, SurvivalRules.NowhereEvent, need.ToString());
            }
        }

        return MyBehaviorTreeState.FAILURE;
    }

    /// <summary>In a fight (the target seen in the last 10 s): the Needs branch's copy ahead of the combat branches
    /// runs, so a crew member falls back.</summary>
    [MyBehaviorTreeAction("HH_InFight", ReturnsRunning = false)]
    protected MyBehaviorTreeState InFight()
    {
        if (AiTargetBase.TargetType == MyAiTargetEnum.CHARACTER && AiTargetBase.TargetEntity is MyCharacter enemy && !enemy.IsDead)
            m_enemy = enemy;
        return Fighting() ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>The walk to care: the game's walk (HH_GotoUntilArrival), firing back at the target in range while it
    /// goes (<see cref="ReturnFire"/>). The game's route planner flies it when that is quicker and the jetpack can.</summary>
    [MyBehaviorTreeAction("HH_CareGoto", MyBehaviorTreeActionType.INIT)]
    protected void Init_CareGoto()
    {
        Init_DeckGoto();
    }

    [MyBehaviorTreeAction("HH_CareGoto")]
    protected MyBehaviorTreeState CareGoto([BTParam] float arrivalRadius)
    {
        ReturnFire();
        var state = DeckGoto(arrivalRadius);
        if (state != MyBehaviorTreeState.RUNNING)
            StopReturnFire();
        return state;
    }

    [MyBehaviorTreeAction("HH_CareGoto", MyBehaviorTreeActionType.POST)]
    protected void Post_CareGoto()
    {
        StopReturnFire();
        Post_DeckGoto();
    }

    /// <summary>
    /// Fights back on the way (user, 2026-12-03: defensive, not defenceless). The walk holds the game's target slot, so
    /// this keeps its own: the character it was fighting, seen with the game's head-to-head ray, inside the bot
    /// definition's small-arms fire range. It aims through the navigation's aiming, which turns the body apart from the
    /// walk, and fires as the game's ShootTarget does once the aim is within <see cref="ReturnFireAimDegrees"/>.
    /// </summary>
    private void ReturnFire()
    {
        var character = Bot?.HumanoidEntity;
        var enemy = m_enemy;
        m_returnFireState = character == null ? "no body" : enemy == null || enemy.IsDead || enemy.MarkedForClose ? "no enemy" : string.Empty;
        if (m_returnFireState.Length == 0)
        {
            var head = character.GetHeadMatrix(true).Translation;
            var at = enemy.GetHeadMatrix(true).Translation;
            float range = Bot.HumanoidDefinition?.SmallArmsFireRange ?? 0;
            m_returnFireState = Vector3D.DistanceSquared(head, at) > range * range ? "out of fire range" : !Sees(character, enemy, head, at) ? "no line of sight" : string.Empty;
        }

        if (m_returnFireState.Length > 0)
        {
            StopReturnFire();
            return;
        }

        m_enemySeenMs = MySandboxGame.TotalGamePlayTimeInMilliseconds;
        if (character.CurrentWeapon == null)
            SelectWeapon(true);
        if (character.CurrentWeapon == null)
        {
            m_returnFireState = "no weapon";
            StopReturnFire();
            return;
        }

        m_returningFire = true;
        Bot.Navigation.AimAt(enemy, enemy.PositionComp.WorldAABB.Center);
        character.CurrentWeapon.CanShoot(MyShootActionEnum.PrimaryAction, Bot.Player.Identity.IdentityId, out var status);
        bool aimed = !Bot.Navigation.HasRotation(MathHelper.ToRadians(ReturnFireAimDegrees));
        bool shooting = character.IsShooting(MyShootActionEnum.PrimaryAction);
        if (aimed && status == MyGunStatusEnum.BurstLimit)
        {
            character.EndShootSync(); // a burst ends and the next begins, as the game's ShootTarget does
            shooting = false;
        }

        bool fire = aimed && status != MyGunStatusEnum.Reloading;
        m_returnFireState = fire ? "firing" : aimed ? "gun " + status : "aiming";
        if (fire && !shooting)
            character.BeginShoot(MyShootActionEnum.PrimaryAction);
        else if (!fire && shooting)
            character.EndShootSync();
    }

    /// <summary>The game's line-of-sight test for a shot (MyCombatAstronautActions.HasLineOfSight): nothing but the two
    /// of them on the ray between their heads.</summary>
    private bool Sees(MyCharacter from, MyCharacter to, Vector3D head, Vector3D at)
    {
        m_fireHits.Clear();
        MyPhysics.CastRay(head, at, m_fireHits, 15);
        foreach (var hit in m_fireHits)
        {
            if (hit.HkHitInfo.GetHitEntity() is MyEntity e && e.GetTopMostParent() != from && e.GetTopMostParent() != to)
                return false;
        }

        return true;
    }

    private void StopReturnFire()
    {
        if (!m_returningFire)
            return;
        m_returningFire = false;
        var character = Bot?.HumanoidEntity;
        if (character != null && character.IsShooting(MyShootActionEnum.PrimaryAction))
            character.EndShootSync();
        Bot?.Navigation.AimWithMovement();
    }

    /// <summary>Whether a starving bot resting in bed gets up: food came to it (the watch eats it then), the stores in
    /// reach have a meal (checked every 5 s; the Needs branch fetches it), or a fight started.</summary>
    private bool RestOver(Assignment a, MyCharacter character)
    {
        if (Fighting())
            return true;
        if (m_careNeed == Need.Rest)
            return CareMet(a, character, ReadVitals(character)); // asleep until rested
        var v = ReadVitals(character);
        var level = Levels(a, character, v).TryGetValue(Need.Food, out var l) ? l : NeedLevel.Ok;
        if (level == NeedLevel.Ok || MealFor(character, v, Need.Food, a, NeedLevel.Critical) != null)
            return true;
        if (Now < m_nextRestCheck)
            return false;
        m_nextRestCheck = Now + CareSearchSeconds;
        return FindCare(a, character, Need.Food, CareStep.Stores, level) != null;
    }

    /// <summary>Whether the care block is a seat (the tree sits in it).</summary>
    [MyBehaviorTreeAction("HH_CareSeat", ReturnsRunning = false)]
    protected MyBehaviorTreeState CareSeat()
    {
        return m_careBlock is MyCockpit ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Gets out of any seat that isn't the care block. Always succeeds.</summary>
    [MyBehaviorTreeAction("HH_LeaveSeatUnlessCare", ReturnsRunning = false)]
    protected MyBehaviorTreeState LeaveSeatUnlessCare()
    {
        if (Bot?.HumanoidEntity?.Parent is MyCockpit seat && seat != m_careBlock)
            seat.RemovePilot();
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Aims the walk at the care block: a seat's seat goal, any other block's use spot.</summary>
    [MyBehaviorTreeAction("HH_TargetCare", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetCare()
    {
        var block = m_careBlock;
        if (block == null || block.MarkedForClose || AstronautTargets.Problem != null)
            return MyBehaviorTreeState.FAILURE;
        if (block is MyCockpit seat)
        {
            m_store = null;
            var goal = seat.GetDetectorPosition();
            SetCockpitNavTarget(seat, goal);
            RememberGoal(seat.CubeGrid, seat.Min, seat.Max, seat.Orientation.Up, goal);
            return MyBehaviorTreeState.SUCCESS;
        }

        return AimAtStore(block);
    }

    /// <summary>
    /// At the care block: a refill block is used as a player holding its use key does until the need is met; a shelter
    /// is waited in until radiation has fallen (a block that turned out exposed is given up); at a store the kit is
    /// topped up. Running while it lasts.
    /// </summary>
    [MyBehaviorTreeAction("HH_Care")]
    protected MyBehaviorTreeState Care()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var block = m_careBlock;
        if (a == null || character?.StatComp == null || block == null || m_store != block || AtStore() != MyBehaviorTreeState.SUCCESS)
            return MyBehaviorTreeState.FAILURE;
        ReturnFire(); // fighting from the block it fell back to (a medical room heals while it shoots)
        double level = ReadVitals(character).Get(m_careNeed);
        double threshold = SurvivalRules.Threshold(m_careNeed, a.Survival, a.InjuredPercent);
        switch (m_careStep)
        {
            case CareStep.Stores:
            {
                // Nothing left to take (someone was quicker): not recovered, and this store is passed over for a while.
                // Only what serves the need counts as care: a medkit topped up on the way doesn't quench thirst.
                TakeKit(a, character, block, out bool served, m_careNeed);
                if (!served)
                    m_noCareUntil[(m_careNeed, CareStep.Stores)] = Now + 30;
                FinishCare(a, served);
                return served ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
            }
            case CareStep.Shelter:
                if (((IMyHazardReceiver)character.StatComp).CanBeAffected())
                {
                    m_noShelter.Add(block.EntityId);
                    FinishCare(a, false);
                    return MyBehaviorTreeState.FAILURE;
                }

                break;
            case CareStep.Air:
                break; // breathing; done once the air is back (CareMet)
            default:
                int frame = MySession.Static.GameplayFrameCounter;
                int frames = m_lastCareFrame < 0 ? 1 : MathHelper.Clamp(frame - m_lastCareFrame, 1, 30);
                m_lastCareFrame = frame;
                var support = block.Components.Get<MyLifeSupportingComponent>();
                for (int i = 0; support != null && i < frames; i++)
                    support.ProvideSupport(character);
                break;
        }

        if (m_careNeed == Need.Air ? CareMet(a, character, ReadVitals(character)) : SurvivalRules.Done(m_careNeed, level, threshold, m_careStep))
        {
            FinishCare(a, true);
            return MyBehaviorTreeState.SUCCESS;
        }

        return MyBehaviorTreeState.RUNNING;
    }

    /// <summary>Whether the need being seen to is met (the walk to air: <see cref="AirDone"/>).</summary>
    private bool CareMet(Assignment a, MyCharacter character, Vitals v)
    {
        if (m_careNeed == Need.Air)
            return AirDone(a, character, v.Air);
        return SurvivalRules.Done(m_careNeed, v.Get(m_careNeed), SurvivalRules.Threshold(m_careNeed, a.Survival, a.InjuredPercent), m_careStep);
    }

    /// <summary>Sitting in the care seat: the grid recharges the suit and refills its gas (the seat connects it), and a
    /// pressurized cockpit shelters; a starving bot rests in a bed or cryopod until food comes (<see cref="RestOver"/>).
    /// Running until the need is met, then gets up; fails in another seat.</summary>
    [MyBehaviorTreeAction("HH_CareSeated")]
    protected MyBehaviorTreeState CareSeated()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_careBlock is not MyCockpit seat || character.Parent != seat)
            return MyBehaviorTreeState.FAILURE;
        if (m_careStep == CareStep.Rest)
        {
            if (!RestOver(a, character))
                return MyBehaviorTreeState.RUNNING;
            seat.RemovePilot();
            FinishCare(a, m_careNeed == Need.Rest && CareMet(a, character, ReadVitals(character)));
            return MyBehaviorTreeState.SUCCESS;
        }

        if (!CareMet(a, character, ReadVitals(character)))
            return MyBehaviorTreeState.RUNNING;
        seat.RemovePilot();
        FinishCare(a, true);
        return MyBehaviorTreeState.SUCCESS;
    }

    private void FinishCare(Assignment a, bool met)
    {
        StopReturnFire();
        if (met && m_careStep == CareStep.Block)
            ModLink.SendEvent(a.IdentityId, m_careNeed == Need.Health ? "healed" : m_careNeed == Need.Energy ? "recharged" : "refilled", m_careBlock?.DisplayNameText ?? string.Empty);
        if (m_careAlone && met)
            ModLink.SendEvent(a.IdentityId, SurvivalRules.RecoveredEvent, string.Empty);
        if (met)
            m_saidNowhere = false;
        if (m_careBlock is MyCockpit && m_careNeed == Need.Air)
            CrewRegistry.Reservations.Release(a.IdentityId, SeatKey(m_careBlock.EntityId));
        m_careBlock = null;
        m_careAlone = false;
        m_aboard = false;
        m_lastCareFrame = -1;
        if (m_store != null && !met)
            m_store = null;
    }

    // ---- Finding care ----

    /// <summary>The nearest block for a step: a refill block (when there is none, a seat on a powered grid for energy,
    /// a conveyored cockpit or cryopod reaching the gas for O2/H2: <see cref="SeatGivesGas"/>), a shelter, or a store
    /// with what the need wants, or a free bed or cryopod to rest in when starving.</summary>
    private MyTerminalBlock FindCare(Assignment a, MyCharacter character, Need need, CareStep step, NeedLevel level)
    {
        var from = character.PositionComp.GetPosition();
        var blocks = CareBlocks(a, character, SurvivalRules.CareRange(a.InGroup, level)).ToList();
        if (step == CareStep.Air)
            return FindAir(a, character, blocks);
        if (Breathing(character))
            blocks = blocks.Where(b => GivesAirAround(a, b)).ToList(); // no helmet: no care where there is no air
        switch (step)
        {
            case CareStep.Rest:
                // Its own bed first, else the nearest free bed or cryopod nobody else is walking to.
                return blocks.OfType<MyCockpit>().FirstOrDefault(b => b.EntityId == a.BedId && StillUseful(a, b, need, step))
                    ?? CrewInventory.Nearest(blocks.OfType<MyCockpit>(), from,
                        b => StillUseful(a, b, need, step) && !CrewRegistry.Reservations.IsHeldByOther(a.IdentityId, SeatKey(b.EntityId), Now));
            case CareStep.Block:
                return CrewInventory.Nearest(blocks, from, b => b is not MyCockpit && StillUseful(a, b, need, step))
                    ?? (need == Need.Health ? null : CrewInventory.Nearest(blocks.OfType<MyCockpit>(), from, s => StillUseful(a, s, need, step)));
            case CareStep.Shelter:
                return CrewInventory.Nearest(blocks.Where(b => b is MyCockpit), from, b => StillUseful(a, b, need, step))
                    ?? CrewInventory.Nearest(blocks.Where(b => b is not MyCockpit), from, b => StillUseful(a, b, need, step));
            case CareStep.Stores:
            {
                var inventory = character.GetInventory();
                var v = ReadVitals(character);
                string fuel = FuelOf(character).SubtypeName;
                return CrewInventory.Nearest(blocks.Where(b => CrewInventory.TakesDeposits(b) || b is MyCargoContainer), from,
                    b => b.GetUserRelationToOwner(a.IdentityId).IsFriendly() && StoreServes(need, CrewInventory.InventoryOf(b), inventory, fuel, v));
            }
            default:
                return null;
        }
    }

    /// <summary>Whether a store holds something, with room in the pack, that helps a need fetched from there: a meal for
    /// hunger, the drink <see cref="Consumables.Drink"/> or the food <see cref="Consumables.DietMeal"/> would choose for
    /// iSurvival's thirst and lowest group (as the fetch itself does), a bottle of the gas.</summary>
    private static bool StoreServes(Need need, MyInventory store, MyInventory pack, string fuel, Vitals v)
    {
        if (store == null || pack == null)
            return false;
        var ids = store.GetItems().Select(i => i.Content.GetId()).Distinct().Where(id => CrewInventory.Fits(pack, id) > 0);
        switch (need)
        {
            case Need.Thirst:
                return Consumables.Drink(ids.Where(id => IsKitItem(KitItem.Meal, id)).Select(EffectOf), Math.Max(0, v.Water)) != null;
            case Need.Diet:
                return Consumables.DietMeal(ids.Where(id => IsKitItem(KitItem.Meal, id)).Select(EffectOf), v) != null;
            case Need.Food:
                return ids.Any(id => ServesNeed(Need.Food, id, fuel));
            case Need.Oxygen:
                return ids.Any(id => IsKitItem(KitItem.OxygenBottle, id));
            default:
                return ids.Any(id => IsKitItem(KitItem.HydrogenBottle, id, fuel));
        }
    }

    /// <summary>The terminal blocks a crew member may go to for care within <paramref name="range"/>: its work grid's
    /// group (a squad member's leader's vehicle), and for a squad or escort member any friendly grid in range (1 km at
    /// critical, 150 m falling back: <see cref="SurvivalRules.CareRange"/>).</summary>
    private IEnumerable<MyTerminalBlock> CareBlocks(Assignment a, MyCharacter character, double range)
    {
        var from = character.PositionComp.GetPosition();
        var grids = new List<MyCubeGrid>();
        if (MyEntities.GetEntityById(a.GridId) is MyCubeGrid home)
            grids.AddRange(MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home));
        if (a.InGroup)
        {
            var sphere = new BoundingSphereD(from, range);
            grids.AddRange(MyEntities.GetEntitiesInSphere(ref sphere).OfType<MyCubeGrid>().Where(g => !grids.Contains(g)));
        }

        foreach (var grid in grids)
        {
            if (grid.MarkedForClose || grid.Projector != null)
                continue;
            foreach (var fat in grid.GetFatBlocks())
            {
                if (fat is MyTerminalBlock block && block.IsFunctional && Vector3D.Distance(block.PositionComp.GetPosition(), from) <= range
                    && block.GetUserRelationToOwner(a.IdentityId).IsFriendly())
                    yield return block;
            }
        }
    }

    /// <summary>Whether a block still serves a step for a need.</summary>
    private bool StillUseful(Assignment a, MyTerminalBlock block, Need need, CareStep step)
    {
        if (block == null || block.MarkedForClose || !block.IsFunctional || !block.GetUserRelationToOwner(a.IdentityId).IsFriendly())
            return false;
        var grid = block.CubeGrid;
        switch (step)
        {
            case CareStep.Stores:
                return true;
            case CareStep.Rest:
                // Starving, hunger stops only in a cryopod; iSurvival's fatigue mends in what it counts as a bed.
                return block is MyCockpit bed && (bed.Pilot == null || bed.Pilot == Bot?.HumanoidEntity)
                    && (need == Need.Rest ? CrewBlocks.IsBed(bed) && SurvivalRules.SleepsIn(bed.BlockDefinition.Id.SubtypeName, bed is MyCryoChamber) : bed is MyCryoChamber);
            case CareStep.Air:
                return GivesAir(a, block);
            case CareStep.Shelter:
                if (m_noShelter.Contains(block.EntityId))
                    return false;
                if (block is MyCockpit cockpit)
                    return cockpit.BlockDefinition.IsPressurized && (cockpit.Pilot == null || cockpit.Pilot == Bot?.HumanoidEntity);
                return Airtight(grid, block.PositionComp.GetPosition());
            default:
                if (block is MyCockpit seat)
                    return need != Need.Health && (seat.Pilot == null || seat.Pilot == Bot?.HumanoidEntity) && Has(grid, MyResourceDistributorComponent.ElectricityId)
                        && (need == Need.Energy || SeatGivesGas(seat, GasOf(need, Bot?.HumanoidEntity)));
                if (!block.IsWorking || block is not IMyLifeSupportingBlock life || block.Components.Get<MyLifeSupportingComponent>() == null)
                    return false;
                if (need == Need.Health)
                    return life.HealingAllowed;
                return life.RefuelAllowed && (need == Need.Energy || Has(grid, GasOf(need, Bot?.HumanoidEntity)));
        }
    }

    /// <summary>
    /// Whether sitting in a seat refills a suit's gas (user, 2026-12-03, checked in the game's code): the seat plugs the
    /// suit into the grid (MyShipController's recharge socket), and electricity needs no conveyor, but gas reaches a
    /// sink only through the conveyor endpoint of the block it is connected to (MyResourceDistributorComponent). So a
    /// conveyored cockpit or cryopod refills O2/H2 from a tank or generator it reaches; a chair, couch or passenger
    /// seat (no conveyor ports) recharges energy only.
    /// </summary>
    private static bool SeatGivesGas(MyCockpit seat, MyDefinitionId gas)
    {
        var found = new List<IMyConveyorEndpoint>();
        MyGridConveyorSystem.FindReachable(seat.ConveyorEndpoint, found, v => v.CubeBlock != null && v.CubeBlock != seat && GivesGas(v.CubeBlock, gas));
        return found.Count > 0;
    }

    /// <summary>A working tank or generator with that gas to give.</summary>
    private static bool GivesGas(MyCubeBlock block, MyDefinitionId gas)
    {
        var source = block.Components.Get<MyResourceSourceComponent>();
        if (!block.IsWorking || source == null)
            return false;
        foreach (var type in source.ResourceTypes)
        {
            if (type == gas)
                return source.ProductionEnabledByType(gas) && source.HasCapacityRemainingByType(gas);
        }

        return false;
    }

    private static MyDefinitionId GasOf(Need need, MyCharacter character)
    {
        return need == Need.Hydrogen ? FuelOf(character) : MyCharacterOxygenComponent.OxygenId;
    }

    /// <summary>Whether the grid's network offers a resource now (its distributor's state for it).</summary>
    private static bool Has(MyCubeGrid grid, MyDefinitionId resource)
    {
        var distributor = grid.GridSystems?.ResourceDistributor;
        return distributor != null && distributor.ResourceStateByType(resource, withRecompute: false) != MyResourceStateEnum.NoPower;
    }

    /// <summary>Whether a point is in an airtight room of the grid (the sheltering check of the game's hazards).</summary>
    private static bool Airtight(MyCubeGrid grid, Vector3D at)
    {
        var room = grid.GridSystems?.GasSystem?.GetSafeOxygenBlock(at)?.Room;
        return room != null && room.IsAirtight;
    }

    // ---- The personal kit ----

    /// <summary>
    /// On Duty with nothing else to do: whether the kit lacks something a store of its grid holds (checked every 10 s;
    /// <see cref="Provisions"/>). Aims the store walk at it.
    /// </summary>
    [MyBehaviorTreeAction("HH_TargetKitSource", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetKitSource()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        if (m_kitStore != null && !m_kitStore.MarkedForClose && Now < m_nextKitCheck)
            return AimAtStore(m_kitStore);
        if (Now < m_nextKitCheck)
            return MyBehaviorTreeState.FAILURE;
        m_nextKitCheck = Now + 10;
        var inventory = character.GetInventory();
        string fuel = FuelOf(character).SubtypeName;
        var missing = Provisions.All.Where(k => KitCount(inventory, k, fuel) < KitWanted(a, character, k)).ToList();
        m_kitStore = missing.Count == 0 ? null : CrewInventory.Nearest(CrewInventory.Sources(home, a.IdentityId), character.PositionComp.GetPosition(),
            s => CrewInventory.InventoryOf(s).GetItems().Any(i => missing.Any(k => IsKitItem(k, i.Content.GetId(), fuel)) && CrewInventory.Fits(inventory, i.Content.GetId()) > 0));
        return m_kitStore == null ? MyBehaviorTreeState.FAILURE : AimAtStore(m_kitStore);
    }

    /// <summary>Takes what the kit lacks from the store in reach ("resupplied").</summary>
    [MyBehaviorTreeAction("HH_TakeKit", ReturnsRunning = false)]
    protected MyBehaviorTreeState TakeKitAction()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_store == null || AtStore() != MyBehaviorTreeState.SUCCESS)
            return MyBehaviorTreeState.FAILURE;
        bool took = TakeKit(a, character, m_store, out _);
        m_kitStore = null;
        m_store = null;
        return took ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    private MyTerminalBlock m_kitStore;

    private double m_nextKitCheck;

    /// <summary>Moves what the kit lacks out of a store: meals that its crew member will eat whole at its threshold
    /// (<see cref="Consumables.Meal"/>; under iSurvival drinks and food by turns, <see cref="Consumables.KitMeals"/>),
    /// bottles with gas, and the kits that do most. Fetching for hunger, thirst or iSurvival's diet
    /// (<paramref name="need"/>), it takes one thing that serves it first, whatever the kit holds (drinks filling the
    /// kit's meals don't stop a hungry one fetching food). <paramref name="served"/>: something taken serves the need.</summary>
    private static bool TakeKit(Assignment a, MyCharacter character, MyTerminalBlock store, out bool served, Need need = Need.Health)
    {
        served = false;
        var from = CrewInventory.InventoryOf(store);
        var to = character.GetInventory();
        if (from == null || to == null)
            return false;
        var taken = new Dictionary<MyDefinitionId, int>();
        string fuel = FuelOf(character).SubtypeName;
        if (need == Need.Thirst || need == Need.Diet || need == Need.Food)
        {
            var effects = from.GetItems().Select(i => i.Content.GetId()).Where(id => IsKitItem(KitItem.Meal, id) && CrewInventory.Fits(to, id) > 0)
                .Distinct().Select(EffectOf).ToList();
            var v = ReadVitals(character);
            double foodThreshold = SurvivalRules.Threshold(Need.Food, a.Survival, a.InjuredPercent);
            var one = need == Need.Thirst ? Consumables.Drink(effects, Math.Max(0, v.Water))
                : need == Need.Diet ? Consumables.DietMeal(effects, v)
                : Consumables.Meal(effects, Math.Max(0, v.Food), v.Health, SurvivalRules.Threshold(Need.Health, a.Survival, a.InjuredPercent), v.Food < foodThreshold / 2, false);
            if (one != null && MyDefinitionId.TryParse(one.Id, out var oneId) && CrewInventory.Move(from, to, oneId, 1) > 0)
                taken[oneId] = 1;
        }

        var world = World(a);
        var suit = Traits(character);
        bool modMeals = SurvivalRules.Applies(Need.Thirst, world, suit) || SurvivalRules.Applies(Need.Diet, world, suit);
        foreach (var kind in Provisions.All)
        {
            int want = KitWanted(a, character, kind) - KitCount(to, kind, fuel);
            var ids = from.GetItems().Select(i => i.Content.GetId()).Where(id => IsKitItem(kind, id, fuel)).Distinct().ToList();
            if (kind == KitItem.Meal)
            {
                // The meal its owner eats whole when hungry: the biggest that fits the room left at the threshold.
                var order = Consumables.KitMeals(ids.Select(EffectOf), SurvivalRules.Threshold(Need.Food, a.Survival, a.InjuredPercent),
                    SurvivalRules.Applies(Need.Food, world, suit), SurvivalRules.Applies(Need.Thirst, world, suit), SurvivalRules.Applies(Need.Diet, world, suit))
                    .Select(e => e.Id).ToList();
                ids = ids.OrderBy(id => order.IndexOf(id.ToString()) is var i && i >= 0 ? i : int.MaxValue).ToList();
            }
            else if (!KitKinds.IsBottle(kind))
            {
                ids = ids.OrderByDescending(id => Consumables.Gain(EffectOf(id), Provisions.For(kind))).ToList();
            }

            // A kit of drinks and food (iSurvival) takes one at a time by turns, so it holds some of each.
            bool byTurns = kind == KitItem.Meal && modMeals;
            bool moved = true;
            while (want > 0 && moved)
            {
                moved = false;
                foreach (var id in ids)
                {
                    if (want <= 0)
                        break;
                    int n = CrewInventory.Move(from, to, id, byTurns ? Math.Min(1, CrewInventory.Fits(to, id)) : Provisions.TopUp(want, 0, CrewInventory.Fits(to, id)));
                    want -= n;
                    if (n > 0)
                    {
                        moved = true;
                        taken[id] = (taken.TryGetValue(id, out var t) ? t : 0) + n;
                    }
                }
            }
        }

        if (taken.Count == 0)
            return false;
        served = taken.Keys.Any(id => ServesNeed(need, id, fuel));
        ModLink.SendEvent(a.IdentityId, SurvivalRules.ResuppliedEvent, CrewInventory.Describe(taken) + " from " + store.DisplayNameText);
        return true;
    }

    /// <summary>Whether an item helps a need fetched from a store: a meal or drink that fills it (hunger by the Food
    /// stat, so iSurvival's water-only drinks don't count), a bottle of the gas; anything for the rest.</summary>
    private static bool ServesNeed(Need need, MyDefinitionId id, string fuel)
    {
        switch (need)
        {
            case Need.Food:
            case Need.Thirst:
            case Need.Diet:
                return IsKitItem(KitItem.Meal, id) && Consumables.Gain(EffectOf(id), need) > 0;
            case Need.Oxygen:
                return IsKitItem(KitItem.OxygenBottle, id);
            case Need.Hydrogen:
                return IsKitItem(KitItem.HydrogenBottle, id, fuel);
            default:
                return true;
        }
    }
}
