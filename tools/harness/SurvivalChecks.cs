using System;
using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>Phase 11, crew survive as players do (user decisions 2026-11-28): which needs exist, thresholds and
    /// levels, the order of care that spares medical supplies, meal choice, the personal kit, role duties, and the
    /// levels' wire and record formats.</summary>
    public static class SurvivalChecks
    {
        public static void Run()
        {
            Applies();
            Levels();
            Steps();
            Air();
            Meals();
            Kit();
            Duties();
            Wire();
            ModNeeds();
        }

        private static SuitTraits Player()
        {
            return new SuitTraits { UsesOxygen = true, HydrogenJetpack = true, HasFood = true, HasRadiation = true };
        }

        private static void Applies()
        {
            Check.Section("survival: which needs exist");
            var world = new SurvivalWorld();
            Check.That(SurvivalRules.All.All(n => n == Need.Air || n == Need.Thirst || n == Need.Rest || n == Need.Diet || SurvivalRules.Applies(n, world, Player())),
                "a player suit in a survival world has all six");
            Check.That(!SurvivalRules.Applies(Need.Thirst, world, Player()) && !SurvivalRules.Applies(Need.Rest, world, Player()) && !SurvivalRules.Applies(Need.Diet, world, Player()),
                "without iSurvival's stats: no thirst, rest or diet");
            var droid = new SuitTraits { HasFood = false, HasRadiation = false, UnlimitedEnergy = false };
            Check.That(!SurvivalRules.Applies(Need.Oxygen, world, droid) && !SurvivalRules.Applies(Need.Hydrogen, world, droid) && !SurvivalRules.Applies(Need.Food, world, droid),
                "a droid without oxygen use, jetpack or food never needs them");
            Check.That(SurvivalRules.Applies(Need.Energy, world, droid) && SurvivalRules.Applies(Need.Health, world, droid), "but needs energy and health");
            Check.That(!SurvivalRules.Applies(Need.Energy, world, new SuitTraits { UnlimitedEnergy = true }), "an NPC suit's unlimited energy never runs low");
            Check.That(!SurvivalRules.Applies(Need.Hydrogen, new SurvivalWorld { Jetpack = false }, Player()), "jetpacks off: no hydrogen");
            Check.That(!SurvivalRules.Applies(Need.Oxygen, new SurvivalWorld { Oxygen = false }, Player()), "oxygen off: no oxygen");
            Check.That(!SurvivalRules.Applies(Need.Food, new SurvivalWorld { FoodRate = 0 }, Player()), "hunger off: no food");
            Check.That(!SurvivalRules.Applies(Need.Radiation, new SurvivalWorld { Radiation = false }, Player()), "radiation off: no radiation");
            Check.That(SurvivalRules.Applies(Need.Health, null, null) && !SurvivalRules.Applies(Need.Food, null, null), "unknown: only health");
        }

        private static void Levels()
        {
            Check.Section("survival: thresholds and levels");
            var d = Settings.Defaults();
            Check.That(d.Survival.EnergyPercent == 25 && d.Survival.OxygenPercent == 25 && d.Survival.HydrogenPercent == 25 && d.Survival.FoodPercent == 30 &&
                d.Survival.RadiationPercent == 40, "player-like defaults: 25/25/25, food 30, radiation 40");
            Check.Near(0.5f, (float)SurvivalRules.Threshold(Need.Health, d.Survival, d.InjuredThresholdPercent), 0.001f, "health uses the injured threshold");
            var bad = new Settings { Survival = new SurvivalSettings { FoodPercent = 0, RadiationPercent = 120 }, Kit = null };
            var warnings = new List<string>();
            bad.Validate(warnings);
            Check.That(bad.Survival.FoodPercent == 30 && bad.Survival.RadiationPercent == 40 && bad.Kit != null && warnings.Count == 2,
                "out-of-range thresholds are repaired with a warning each, a missing kit filled in (" + string.Join("; ", warnings) + ")");

            Check.Equal(NeedLevel.Ok, SurvivalRules.Level(Need.Food, 0.31, 0.3, 0), "food above its threshold is fine");
            Check.Equal(NeedLevel.Low, SurvivalRules.Level(Need.Food, 0.29, 0.3, 0), "below it, low");
            Check.Equal(NeedLevel.Critical, SurvivalRules.Level(Need.Food, 0.14, 0.3, 0), "below half of it, critical");
            Check.Equal(NeedLevel.Ok, SurvivalRules.Level(Need.Oxygen, -1, 0.25, 0), "a stat the body lacks never wants seeing to");
            Check.Equal(NeedLevel.Ok, SurvivalRules.Level(Need.Radiation, 0.3, 0.4, 0.745), "radiation under its threshold is fine");
            Check.Equal(NeedLevel.Low, SurvivalRules.Level(Need.Radiation, 0.5, 0.4, 0.745), "over it, low");
            Check.Equal(NeedLevel.Critical, SurvivalRules.Level(Need.Radiation, 0.75, 0.4, 0.745), "at the game's damage level, critical");
            Check.Equal(NeedLevel.Critical, SurvivalRules.Level(Need.Radiation, 0.75, 0.4, 0), "the damage level defaults to the game's 74.5%");

            Check.That(!SurvivalRules.Done(Need.Energy, 0.5, 0.25, CareStep.Block) && SurvivalRules.Done(Need.Energy, 0.995, 0.25, CareStep.Block), "a block fills energy");
            Check.That(SurvivalRules.Done(Need.Energy, 0.5, 0.25, CareStep.Kit), "a kit only needs it past its threshold");
            Check.That(!SurvivalRules.Done(Need.Radiation, 0.3, 0.4, CareStep.Shelter) && SurvivalRules.Done(Need.Radiation, 0.19, 0.4, CareStep.Shelter), "shelter until radiation is at half its threshold");
            Check.That(!SurvivalRules.Done(Need.Health, 0.9, 0.5, CareStep.Block) && SurvivalRules.Done(Need.Health, 0.99, 0.5, CareStep.Block), "a medical room heals all the way");

            var levels = new Dictionary<Need, NeedLevel> { { Need.Health, NeedLevel.Low }, { Need.Food, NeedLevel.Critical }, { Need.Energy, NeedLevel.Low } };
            Check.Equal((Need?)Need.Food, SurvivalRules.Worst(levels), "critical comes first");
            levels[Need.Food] = NeedLevel.Ok;
            Check.Equal((Need?)Need.Health, SurvivalRules.Worst(levels), "then health before energy");
            Check.Equal((Need?)null, SurvivalRules.Worst(new Dictionary<Need, NeedLevel> { { Need.Food, NeedLevel.Ok } }), "nothing low: nothing to do");
            Check.That(SurvivalRules.LowEvent(Need.Food) == "hungry" && SurvivalRules.LowEvent(Need.Oxygen) == "low-oxygen" && SurvivalRules.LowEvent(Need.Hydrogen) == "low-hydrogen" &&
                SurvivalRules.LowEvent(Need.Radiation) == "irradiated" && SurvivalRules.LowEvent(Need.Energy) == "low-power", "radio events for low needs");
        }

        private static void Steps()
        {
            Check.Section("survival: sparing medical supplies");
            var health = SurvivalRules.Steps(Need.Health, NeedLevel.Low, false, true);
            Check.That(health.SequenceEqual(new[] { CareStep.Recovering, CareStep.Eat, CareStep.Block, CareStep.Kit }),
                "out of a fight, health: free regeneration, a healing meal, a block, then a medkit (" + string.Join(",", health) + ")");
            Check.That(SurvivalRules.Steps(Need.Health, NeedLevel.Low, false, false)[0] == CareStep.Eat, "without breathable air, the meal first");
            Check.That(SurvivalRules.Steps(Need.Health, NeedLevel.Low, true, true).SequenceEqual(new[] { CareStep.Kit, CareStep.Eat, CareStep.Block }), "in a fight, the medkit first, then falling back to a block");
            Check.That(SurvivalRules.Steps(Need.Health, NeedLevel.Critical, false, true)[0] == CareStep.Kit, "at critical, the medkit first");
            var rad = SurvivalRules.Steps(Need.Radiation, NeedLevel.Low, false, false);
            Check.That(rad.SequenceEqual(new[] { CareStep.Shelter, CareStep.Eat, CareStep.Kit }), "radiation: shelter, a meal that lowers it, then a radiation kit (" + string.Join(",", rad) + ")");
            Check.That(SurvivalRules.Steps(Need.Radiation, NeedLevel.Low, false, true)[0] == CareStep.Recovering, "already sheltered: let it decay");
            Check.That(SurvivalRules.Steps(Need.Radiation, NeedLevel.Critical, false, false)[0] == CareStep.Kit, "at critical, the kit first");
            Check.That(SurvivalRules.Steps(Need.Energy, NeedLevel.Low, false, false).SequenceEqual(new[] { CareStep.Block, CareStep.Kit }), "energy: recharge at a block, then a powerkit");
            Check.That(SurvivalRules.Steps(Need.Energy, NeedLevel.Critical, false, false)[0] == CareStep.Kit, "at critical, the powerkit first");
            Check.That(SurvivalRules.Steps(Need.Food, NeedLevel.Low, false, false).SequenceEqual(new[] { CareStep.Eat, CareStep.Stores }), "food: eat, then fetch from stores");
            Check.That(SurvivalRules.Steps(Need.Oxygen, NeedLevel.Low, false, false).SequenceEqual(new[] { CareStep.Block, CareStep.Stores }), "oxygen: bottles refill by themselves, so a block, then a bottle from stores");
            Check.That(SurvivalRules.Steps(Need.Hydrogen, NeedLevel.Critical, true, false).Count == 0, "no hydrogen trips in a fight (no emergency)");

            Check.Section("falling back and starving (user, 2026-12-03)");
            Check.That(SurvivalRules.Steps(Need.Oxygen, NeedLevel.Low, true, false).SequenceEqual(new[] { CareStep.Block, CareStep.Stores }), "low oxygen in a fight: fall back to a refill");
            Check.That(SurvivalRules.Steps(Need.Energy, NeedLevel.Low, true, false).SequenceEqual(new[] { CareStep.Kit, CareStep.Block }), "low energy in a fight: a powerkit, else fall back");
            Check.That(SurvivalRules.Steps(Need.Radiation, NeedLevel.Low, true, false).SequenceEqual(new[] { CareStep.Kit, CareStep.Eat, CareStep.Shelter }), "irradiated in a fight: a kit, else shelter");
            Check.That(SurvivalRules.Steps(Need.Food, NeedLevel.Low, true, false).SequenceEqual(new[] { CareStep.Eat, CareStep.Stores }), "hungry in a fight: eat, else fetch food");
            Check.That(SurvivalRules.Steps(Need.Food, NeedLevel.Critical, false, false).SequenceEqual(new[] { CareStep.Eat, CareStep.Stores, CareStep.Rest }), "starving with nothing to eat: rest in a bed or cryopod");
            Check.That(SurvivalRules.Steps(Need.Food, NeedLevel.Low, false, false).All(s => s != CareStep.Rest) && SurvivalRules.Steps(Need.Food, NeedLevel.Critical, true, false).All(s => s != CareStep.Rest), "only when starving, and never in a fight");
            Check.That(SurvivalRules.Retreats(Need.Health) && SurvivalRules.Retreats(Need.Food) && SurvivalRules.Retreats(Need.Radiation) && !SurvivalRules.Retreats(Need.Hydrogen), "every need but hydrogen sends a fighter back");
            var defensive = new Dictionary<Need, NeedLevel> { { Need.Health, NeedLevel.Ok }, { Need.Hydrogen, NeedLevel.Critical } };
            Check.That(!SurvivalRules.Defensive(defensive), "low hydrogen alone keeps the fight as it is");
            defensive[Need.Energy] = NeedLevel.Low;
            Check.That(SurvivalRules.Defensive(defensive), "low energy makes it defensive");
            Check.That(SurvivalRules.GoesAlone(false, Need.Food, NeedLevel.Low, false), "posted crew go when low");
            Check.That(!SurvivalRules.GoesAlone(true, Need.Food, NeedLevel.Low, false) && SurvivalRules.GoesAlone(true, Need.Food, NeedLevel.Critical, false), "a squad member alone only at critical");
            Check.That(SurvivalRules.GoesAlone(true, Need.Health, NeedLevel.Low, true) && !SurvivalRules.GoesAlone(true, Need.Hydrogen, NeedLevel.Low, true), "or falling back from a fight (not for hydrogen)");
            Check.That(SurvivalRules.CareRange(true, NeedLevel.Critical) == SurvivalRules.ShelterRangeMeters && SurvivalRules.CareRange(true, NeedLevel.Low) == SurvivalRules.BlockRangeMeters
                && SurvivalRules.CareRange(false, NeedLevel.Critical) == SurvivalRules.BlockRangeMeters, "falling back stays near (150 m); a squad member at critical goes up to 1 km");
        }

        /// <summary>Phase 16 (user decisions 2026-12-07): crew without a helmet breathe the air around them.</summary>
        private static void Air()
        {
            Check.Section("survival: helmetless crew and air");
            var world = new SurvivalWorld();
            var open = new SuitTraits { UsesOxygen = true, HydrogenJetpack = true, HasFood = true, HasRadiation = true, Breathes = true };
            Check.That(SurvivalRules.Applies(Need.Air, world, open) && !SurvivalRules.Applies(Need.Oxygen, world, open), "no helmet: air, not the suit's tank");
            Check.That(!SurvivalRules.Applies(Need.Air, world, Player()), "a sealed suit never needs air");
            Check.That(!SurvivalRules.Applies(Need.Air, new SurvivalWorld { Oxygen = false }, open), "oxygen off: no air need either");
            Check.That(!SurvivalRules.Applies(Provisions.For(KitItem.OxygenBottle), world, open), "so no O2 bottle in its kit");
            var d = Settings.Defaults();
            Check.Equal(60, d.Survival.AirPercent, "air wanted: 60% (user)");
            double t = SurvivalRules.Threshold(Need.Air, d.Survival, 50);
            Check.Equal(NeedLevel.Ok, SurvivalRules.Level(Need.Air, 1, t, 0), "a planet's air or a full room is fine");
            Check.Equal(NeedLevel.Low, SurvivalRules.Level(Need.Air, 0.55, t, 0), "below 60%, low");
            Check.Equal(NeedLevel.Critical, SurvivalRules.Level(Need.Air, 0.5, t, 0), "at the game's 50%, where it hurts, critical");
            Check.Equal(NeedLevel.Critical, SurvivalRules.Level(Need.Air, 0, t, 0), "vacuum, critical");
            Check.Equal(NeedLevel.Critical, SurvivalRules.Level(Need.Air, 0.65, t, 0.7), "a definition that hurts sooner is critical sooner");
            Check.That(SurvivalRules.Steps(Need.Air, NeedLevel.Low, false, false).SequenceEqual(new[] { CareStep.Air }) && SurvivalRules.Steps(Need.Air, NeedLevel.Critical, true, false).SequenceEqual(new[] { CareStep.Air }),
                "nothing carried helps: it goes to air, in a fight too");
            Check.That(SurvivalRules.GoesAlone(true, Need.Air, NeedLevel.Low, false), "a squad member short of air goes before it is hurt");
            Check.That(SurvivalRules.Retreats(Need.Air) && SurvivalRules.LowEvent(Need.Air) == "short-of-air", "it falls back from a fight and says so");
            Check.Equal((Need?)Need.Air, SurvivalRules.Worst(new Dictionary<Need, NeedLevel> { { Need.Health, NeedLevel.Critical }, { Need.Air, NeedLevel.Critical } }), "air comes before everything");
            Check.Equal((Need?)Need.Air, SurvivalRules.Worst(new Dictionary<Need, NeedLevel> { { Need.Food, NeedLevel.Critical }, { Need.Air, NeedLevel.Low } }), "low air comes before critical food");
            Check.That(SurvivalRules.AirWanted(t, 0.5) == 0.6 && System.Math.Abs(SurvivalRules.AirWanted(t, 0.7) - 0.75) < 1e-9 && System.Math.Abs(SurvivalRules.AirWanted(0.4, 0.5) - 0.55) < 1e-9,
                "the air wanted is the threshold, and 5 points above the model's damage level");
            Check.That(SurvivalRules.AirWanted(t, 0) == 0.6 && SurvivalRules.AirWanted(t, 1) == 0.6, "an unknown damage level: the threshold alone");
            Check.That(SurvivalRules.Done(Need.Air, 0.6, t, CareStep.Air) && !SurvivalRules.Done(Need.Air, 0.59, t, CareStep.Air), "done once the air is back to 60%");
            var v = new Vitals { Health = 1, Air = 0.2 };
            Check.That(v.Get(Need.Air) == 0.2 && v.Encode() == "1,,,,,," && Vitals.Decode(v.Encode()).Air == Vitals.None, "air is read live, never kept on the record");

            var a = CrewAssignment.From(new CrewRecord { Id = "n", Name = "Nia", IdentityId = 6, State = CrewState.Deployed, GridId = 7, PostId = 8 }, Settings.Defaults(), Routine.Duty);
            a.Survival.AirPercent = 70;
            var m = PluginProtocol.Parse(PluginProtocol.Assign(a));
            Check.Equal(70, m.Assignment.Survival.AirPercent, "the assignment carries the air threshold");
            var fields = PluginProtocol.Assign(a).TrimEnd('\n', '\r').Split('\t');
            Check.Equal(60, PluginProtocol.Parse(string.Join("\t", fields.Take(66)) + "\n").Assignment.Survival.AirPercent, "an older mod's gets the default");
            var ask = PluginProtocol.Parse(PluginProtocol.AirRequest(3, 1.5, -2, 1e6, 99));
            Check.That(ask.Kind == PluginMessageKind.AirRequest && ask.Request == 3 && ask.X == 1.5 && ask.Y == -2 && ask.Z == 1e6 && ask.SeatId == 99, "the mod asks for the air at a point");
            var air = PluginProtocol.Parse(PluginProtocol.AirReport(3, 0.42));
            Check.That(air.Kind == PluginMessageKind.Air && air.Request == 3 && air.Air == 0.42, "and the plugin answers");
            Check.That(PluginProtocol.Parse(PluginProtocol.AirReport(3, 7)).Air == 1, "a share, at most full");
        }

        private static ItemEffect Item(string id, double food, double health)
        {
            return new ItemEffect { Id = id, Food = food, Health = health };
        }

        private static void Meals()
        {
            Check.Section("survival: choosing a meal");
            var cola = Item("ClangCola", 0.03, 0.05);
            var ration = Item("Ration", 0.4, 0.1);
            var soup = Item("Soup", 0.6, 0.1);
            var steak = Item("SteakDinner", 1.0, 0.1);
            var meat = Item("RawMeat", 0.3, -0.4);
            var medkit = new ItemEffect { Id = "Medkit", Health = 0.25 };
            var radkit = new ItemEffect { Id = "RadiationKit", Radiation = -1, Immunity = 1 };
            var powerkit = new ItemEffect { Id = "Powerkit", Energy = 0.25 };
            var all = new[] { cola, ration, soup, steak, meat, medkit, radkit, powerkit };

            Check.Equal("Soup", Consumables.Meal(all, 0.29, 1, 0.5, false, false).Id, "at 29% food: the biggest meal that fits (soup, not the steak)");
            Check.Equal("SteakDinner", Consumables.Meal(all, 0.02, 1, 0.5, false, false).Id, "nearly empty: the steak");
            Check.Equal("Ration", Consumables.Meal(new[] { ration, steak }, 0.5, 1, 0.5, false, false).Id, "half full: the ration, not the steak");
            Check.Equal("SteakDinner", Consumables.Meal(new[] { steak }, 0.25, 1, 0.5, false, false).Id, "only a big meal, mostly used: eaten");
            Check.That(Consumables.Meal(new[] { steak }, 0.6, 1, 0.5, false, false) == null, "only a big meal, mostly wasted: not eaten");
            Check.That(Consumables.Meal(new[] { steak }, 0.25, 1, 0.5, false, true) == null, "the routine eats only whole meals");
            Check.That(Consumables.Meal(new[] { meat, medkit }, 0.25, 1, 0.5, false, false) == null, "raw meat only when starving");
            Check.Equal("RawMeat", Consumables.Meal(new[] { meat }, 0.1, 1, 0.5, true, false).Id, "starving with nothing else and health to spare: raw meat");
            Check.That(Consumables.Meal(new[] { meat }, 0.1, 0.8, 0.5, true, false) == null, "but not when it would take health below the threshold");
            Check.Equal("Ration", Consumables.Meal(new[] { meat, ration }, 0.1, 1, 0.5, true, false).Id, "anything safe beats raw meat");

            Check.Equal("Ration", Consumables.HealingMeal(all, 0.5).Id, "a healing meal that fits, healing most, the smaller of equals");
            Check.That(Consumables.HealingMeal(new[] { steak, medkit }, 0.5) == null, "no room for the steak: no healing meal (the medkit is not food)");
            Check.Equal("ClangCola", Consumables.HealingMeal(all, 0.99).Id, "nearly full: still room for a drink");
            Check.That(Consumables.RadiationMeal(all, 0.5) == null, "no vanilla food lowers radiation");
            var antirad = new ItemEffect { Id = "Antirad", Food = 0.1, Radiation = -0.3 };
            Check.Equal("Antirad", Consumables.RadiationMeal(new[] { antirad, ration }, 0.5).Id, "a modded food that lowers radiation");
            Check.Equal("Medkit", Consumables.Kit(all, Need.Health).Id, "the medkit for health");
            Check.Equal("RadiationKit", Consumables.Kit(all, Need.Radiation).Id, "the radiation kit for radiation");
            Check.Equal("Powerkit", Consumables.Kit(all, Need.Energy).Id, "the powerkit for energy");
            Check.That(Consumables.Kit(new[] { steak }, Need.Health) == null, "food is never a kit");
        }

        private static void Kit()
        {
            Check.Section("survival: the personal kit");
            var kit = Settings.Defaults().Kit;
            Check.That(kit.Meals == 2 && kit.Medkits == 1 && kit.OxygenBottles == 1 && kit.HydrogenBottles == 1 && kit.Powerkits == 1 && kit.RadiationKits == 1,
                "defaults: 2 meals, a medkit, a bottle of each gas, a powerkit, a radiation kit");
            Check.Equal(2, Provisions.Wanted(KitItem.Meal, kit, CrewRole.Engineer, true), "an engineer keeps two meals");
            Check.Equal(0, Provisions.Wanted(KitItem.OxygenBottle, kit, CrewRole.Engineer, false), "no bottle where oxygen doesn't apply");
            Check.Equal(0, Provisions.Wanted(KitItem.Medkit, kit, CrewRole.Medic, true), "a medic's medkits are its own restock's, not the kit's");
            Check.That(RoleDuties.RestocksItself(CrewRole.Medic, KitItem.Medkit) && !RoleDuties.RestocksItself(CrewRole.Quartermaster, KitItem.Medkit), "only the medic restocks medkits itself");
            Check.Equal(1 + kit.Extras, Provisions.Wanted(KitItem.RadiationKit, kit, CrewRole.Medic, true), "a medic keeps extra radiation kits");
            Check.Equal(2, Provisions.Wanted(KitItem.Meal, kit, CrewRole.Medic, true), "but not meals");
            Check.That(Provisions.All.All(i => Provisions.Wanted(i, kit, CrewRole.Quartermaster, true) == Provisions.Wanted(i, kit, CrewRole.Pilot, true) + kit.Extras),
                "a quartermaster keeps extras of everything");
            Check.Equal(Need.Hydrogen, Provisions.For(KitItem.HydrogenBottle), "a hydrogen bottle serves hydrogen");
            Check.Equal(2, Provisions.TopUp(3, 1, 5), "top up what is missing");
            Check.Equal(1, Provisions.TopUp(3, 1, 1), "as far as it fits");
            Check.Equal(0, Provisions.TopUp(1, 2, 5), "never more than wanted");
        }

        private static void Duties()
        {
            Check.Section("survival: overlapping duties");
            Check.That(RoleDuties.Main(CrewRole.Medic, Duty.Treat) && RoleDuties.Main(CrewRole.Quartermaster, Duty.SupplyPeople), "medics treat, quartermasters supply");
            Check.That(RoleDuties.Takes(CrewRole.Medic, Duty.Treat, true), "a medic treats whoever else is free");
            Check.That(!RoleDuties.Takes(CrewRole.Quartermaster, Duty.Treat, true) && RoleDuties.Takes(CrewRole.Quartermaster, Duty.Treat, false),
                "a quartermaster treats only when no medic is free");
            Check.That(!RoleDuties.Does(CrewRole.Engineer, Duty.Treat) && !RoleDuties.Does(CrewRole.Miner, Duty.SupplyPeople), "others neither treat nor supply");
            Check.That(RoleDuties.CarryFactor(CrewRole.Medic, Duty.Treat) == 2 && RoleDuties.CarryFactor(CrewRole.Quartermaster, Duty.Treat) == 1, "specialists carry double");
        }

        private static void Wire()
        {
            Check.Section("survival: levels on the wire and in records");
            var v = new Vitals { Health = 0.5, Energy = 0.2534, Oxygen = 1, Food = 0.3, Radiation = 0, Immunity = 0 };
            string text = v.Encode();
            Check.Equal("0.5,0.253,1,,0.3,0,0", text, "seven fields, three decimals, empty for a stat the body lacks");
            var back = Vitals.Decode(text);
            Check.That(back.Health == 0.5 && back.Energy == 0.253 && back.Hydrogen == Vitals.None && back.Food == 0.3 && back.Radiation == 0, "and back");
            Check.That(new Vitals().IsEmpty && new Vitals().Encode() == string.Empty && Vitals.Decode(string.Empty).IsEmpty, "a new hire has none");
            Check.That(Vitals.Decode("x,-2,9").Health == Vitals.None && Vitals.Decode("x,-2,9").Energy == Vitals.None && Vitals.Decode("x,-2,9").Oxygen == 1,
                "unreadable fields are none, over-full is full");

            var s = Settings.Defaults();
            s.Survival.FoodPercent = 35;
            s.Kit.Meals = 3;
            var r = new CrewRecord { Id = "v", Name = "Val", Role = CrewRole.Miner, IdentityId = 5, Vitals = text, State = CrewState.Deployed, GridId = 7, PostId = 8 };
            var a = CrewAssignment.From(r, s, Routine.Duty);
            var m = PluginProtocol.Parse(PluginProtocol.Assign(a));
            Check.That(m.Kind == PluginMessageKind.Assign && m.Assignment.Survival.FoodPercent == 35 && m.Assignment.Kit.Meals == 3 && m.Assignment.Vitals == text &&
                m.Assignment.FieldTool == a.FieldTool, "the assignment carries the thresholds, the kit and the levels to start with");
            var fields = PluginProtocol.Assign(a).TrimEnd('\n', '\r').Split('\t');
            var om = PluginProtocol.Parse(string.Join("\t", fields.Take(30)) + "\n");
            Check.That(om.Kind == PluginMessageKind.Assign && om.Assignment.Survival.FoodPercent == 30 && om.Assignment.Kit.Meals == 2 && om.Assignment.Vitals == string.Empty,
                "an older mod's assignment gets the defaults");
            var rep = PluginProtocol.Parse(PluginProtocol.VitalsReport(5, v));
            Check.That(rep.Kind == PluginMessageKind.Vitals && rep.IdentityId == 5 && rep.Vitals == text, "the plugin's report");
            var ask = PluginProtocol.Parse(PluginProtocol.VitalsRequest(5));
            Check.That(ask.Kind == PluginMessageKind.VitalsRequest && ask.IdentityId == 5, "and the mod's request");
            var rows = TextCodec.Parse(RecordCodec.WriteAll(new[] { r }));
            Check.Equal(text, RecordCodec.Read(rows[0]).Vitals, "the record keeps the levels through standby");
        }

        /// <summary>iSurvival's needs (mod compatibility, 2026-12-09): thirst, rest and a diet of four food groups.</summary>
        private static void ModNeeds()
        {
            Check.Section("survival: iSurvival's needs");
            var world = new SurvivalWorld();
            var body = new SuitTraits { UsesOxygen = true, HydrogenJetpack = true, HasFood = false, HasRadiation = true, HasWater = true, HasFatigue = true, HasDiet = true };
            Check.That(SurvivalRules.Applies(Need.Thirst, world, body) && SurvivalRules.Applies(Need.Rest, world, body) && SurvivalRules.Applies(Need.Diet, world, body),
                "a body with iSurvival's stats is thirsty, tired and hungry by group");
            Check.That(!SurvivalRules.Applies(Need.Food, world, body), "its Food stat is gone, so vanilla food isn't a need");
            Check.That(!SurvivalRules.Applies(Need.Thirst, new SurvivalWorld { ModNeeds = false }, body), "Survival/ModNeeds off: crew ignore them");

            var s = Settings.Defaults().Survival;
            Check.That(s.ModNeeds && s.ThirstPercent == 30 && s.RestPercent == 25 && s.DietPercent == 30, "defaults: on, 30% water, 25% rest, 30% diet");
            Check.Equal(0.3, SurvivalRules.Threshold(Need.Thirst, s, 50), "thirst's threshold");
            Check.That(SurvivalRules.Steps(Need.Thirst, NeedLevel.Low, false, false).SequenceEqual(new[] { CareStep.Eat, CareStep.Stores }), "thirst: drink, then the stores");
            Check.That(SurvivalRules.Steps(Need.Diet, NeedLevel.Low, false, false).SequenceEqual(new[] { CareStep.Eat, CareStep.Stores }), "diet: eat, then the stores");
            Check.That(SurvivalRules.Steps(Need.Rest, NeedLevel.Low, false, false).SequenceEqual(new[] { CareStep.Rest }), "tired: sleep in a bed or cryopod");
            Check.That(SurvivalRules.Steps(Need.Rest, NeedLevel.Critical, true, false).Count == 0, "never in a fight");
            Check.That(!SurvivalRules.Done(Need.Rest, 0.5, 0.25, CareStep.Rest) && SurvivalRules.Done(Need.Rest, SurvivalRules.RestedAt, 0.25, CareStep.Rest), "sleep until rested");
            Check.That(!SurvivalRules.Done(Need.Rest, 0.91, 0.95, CareStep.Rest) && SurvivalRules.Done(Need.Rest, 0.95, 0.95, CareStep.Rest),
                "and past a threshold set above that");
            Check.That(SurvivalRules.SleepsIn("LargeBlockBed", false) && SurvivalRules.SleepsIn("Anything", true) && SurvivalRules.SleepsIn("SmallCryoPod", false),
                "iSurvival's beds: cryopods and blocks named bed or cryo");
            Check.That(!SurvivalRules.SleepsIn("LargeBlockCouch", false), "not a couch");
            Check.Equal(SurvivalRules.ThirstyEvent, SurvivalRules.LowEvent(Need.Thirst), "thirsty on the radio");
            Check.Equal(SurvivalRules.TiredEvent, SurvivalRules.LowEvent(Need.Rest), "tired on the radio");

            var v = new Vitals { Health = 1, Water = 0.2, Fatigue = 0.8, Carbs = 0.5, Protein = 0.1, Vitamins = 0.6, Fats = 0.7, Stomach = 0.3 };
            Check.Equal(0.1, v.Diet, "diet is the lowest group");
            Check.Equal(0.2, v.Get(Need.Thirst), "thirst reads water");
            var back = Vitals.Decode(v.Encode());
            Check.That(back.Water == 0.2 && back.Fatigue == 0.8 && back.Protein == 0.1 && back.Fats == 0.7, "the mod's stats survive standby");
            Check.That(Vitals.Decode(new Vitals { Health = 1 }.Encode()).Water == Vitals.None, "and stay absent without them");

            var water = new ItemEffect { Id = "Water", Water = 0.5 };
            var sip = new ItemEffect { Id = "Sip", Water = 0.1 };
            var salty = new ItemEffect { Id = "Salty", Water = 0.3, Health = -0.1 };
            Check.Equal("Water", Consumables.Drink(new[] { sip, water, salty }, 0.4).Id, "the drink that fills most without going over");
            Check.Equal("Sip", Consumables.Drink(new[] { sip, water }, 0.8).Id, "nearly full: the smallest");
            Check.That(Consumables.Drink(new[] { salty }, 0.1) == null, "nothing that hurts");
            Check.Equal(0.5, Consumables.Gain(water, Need.Thirst), "a drink's gain");

            var bread = new ItemEffect { Id = "Bread", Carbs = 0.3, Protein = 0.02 };
            var jerky = new ItemEffect { Id = "Jerky", Protein = 0.3, Fats = 0.1 };
            var lean = new ItemEffect { Id = "Lean", Protein = 0.3 };
            Check.Equal("Jerky", Consumables.DietMeal(new[] { bread, jerky }, v).Id, "food for the lowest group (protein)");
            Check.Equal("Lean", Consumables.DietMeal(new[] { jerky, lean }, v).Id, "the smaller of equals");
            v.Stomach = SurvivalRules.StomachFull;
            Check.That(Consumables.DietMeal(new[] { jerky }, v) == null, "nothing into a full stomach");

            // Buying for the kit (user, 2026-12-10): the lowest group first, then the next best, and up to two extra
            // when nothing held helps the lowest group.
            var low = new Vitals { Carbs = 0.1, Protein = 0.6, Vitamins = 0.3, Fats = 0.8 };
            var pasta = new ItemEffect { Id = "Pasta", Carbs = 0.3 };
            var greens = new ItemEffect { Id = "Greens", Vitamins = 0.3 };
            var butter = new ItemEffect { Id = "Butter", Fats = 0.3 };
            var slop = new ItemEffect { Id = "Slop", Carbs = 0.5, Health = -0.2 };
            var shop = Consumables.DietShopping(new[] { lean, butter, greens, pasta, slop, sip }, low).Select(i => i.Id).ToList();
            Check.Equal("Pasta,Greens,Lean,Butter", string.Join(",", shop), "carbs first, then vitamins, protein and fats; nothing that hurts or feeds no group");
            Check.Equal("Greens,Lean", string.Join(",", Consumables.DietShopping(new[] { lean, greens }, low).Select(i => i.Id)),
                "nothing for carbs on offer: the next best group");
            var offer = new[] { pasta, lean };
            Check.Equal(2, Consumables.DietFoodToBuy(2, 0, new ItemEffect[0], offer, low), "an empty half buys its share");
            Check.Equal(1, Consumables.DietFoodToBuy(2, 2, new[] { lean, lean }, offer, low), "a full half of protein buys one for carbs");
            Check.Equal(0, Consumables.DietFoodToBuy(2, 3, new[] { lean, lean, pasta }, offer, low), "and then nothing: carbs are covered");
            Check.Equal(1, Consumables.DietFoodToBuy(2, 3, new[] { lean, lean, greens }, offer, low), "still nothing for carbs: one more");
            Check.Equal(0, Consumables.DietFoodToBuy(2, 4, new[] { lean, lean, greens, butter }, offer, low), "but never more than two over the half");
            Check.Equal(0, Consumables.DietFoodToBuy(2, 2, new[] { lean, lean }, new[] { lean, greens }, low), "nothing on offer for carbs: it waits");
            Check.Equal(0, Consumables.DietFoodToBuy(2, 2, new[] { lean, lean }, offer, new Vitals()), "without the group stats, only the share");
            var soup = new ItemEffect { Id = "Soup", Water = 0.5, Carbs = 0.3 };
            Check.Equal(0, Consumables.DietFoodToBuy(2, 2, new[] { lean, lean, soup }, offer, low), "a mixed drink that helps carbs covers them, though it counts as a drink");

            Check.Equal(KitItem.Meal, KitKinds.Of(new ItemEffect { Carbs = 0.2, Protein = 0.1, Health = 0.05 }), "iSurvival's food is still a meal");
            Check.Equal(KitItem.Meal, KitKinds.Of(new ItemEffect { Water = 0.3, Health = 0.05 }), "and its water");
            var modBody = new SuitTraits { HasWater = true, HasDiet = true };
            Check.That(Provisions.Applies(KitItem.Meal, world, modBody) && !Provisions.Applies(KitItem.Meal, new SurvivalWorld { ModNeeds = false }, modBody),
                "a kit keeps meals for iSurvival's needs too");
            Check.That(!Provisions.Applies(KitItem.RadiationKit, world, modBody), "and nothing for needs it doesn't have");
            var kit = Consumables.KitMeals(new[] { sip, water, salty, bread, jerky }, 0.3, false, true, true).Select(i => i.Id).ToList();
            Check.Equal("Water,Jerky,Sip,Bread", string.Join(",", kit), "drinks and food by turns, the biggest first, nothing that hurts");
            Check.Equal(0, Consumables.KitMeals(new[] { sip, bread }, 0.3, true, false, false).Count, "vanilla hunger: only what feeds");
            Check.That(Math.Abs(new ItemEffect { Carbs = 0.1, Protein = 0.1, Vitamins = 0.1, Fats = 0.025 }.Feeds - 1) < 1e-9,
                "130 of 400 points feed like a vanilla bar");

            var a = CrewAssignment.From(new CrewRecord { Id = "i", Name = "Isa", Role = CrewRole.Chef, IdentityId = 6, State = CrewState.Deployed, GridId = 7, PostId = 8 },
                Settings.Defaults(), Routine.Duty);
            a.Survival.ModNeeds = false;
            a.Survival.ThirstPercent = 40;
            var m = PluginProtocol.Parse(PluginProtocol.Assign(a));
            Check.That(!m.Assignment.Survival.ModNeeds && m.Assignment.Survival.ThirstPercent == 40 && m.Assignment.Survival.DietPercent == 30, "the assignment carries them");
            var fields = PluginProtocol.Assign(a).TrimEnd('\n', '\r').Split('\t');
            var old = PluginProtocol.Parse(string.Join("\t", fields.Take(69)) + "\n");
            Check.That(old.Assignment.Survival.ModNeeds && old.Assignment.Survival.ThirstPercent == 30, "an older mod's assignment gets the defaults");
        }
    }
}
