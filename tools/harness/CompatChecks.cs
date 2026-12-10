using System.Collections.Generic;
using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>Mod compatibility (branch mod-compat, 2026-12-09): kits known by what they do, not by name.</summary>
    public static class CompatChecks
    {
        public static void Run()
        {
            Kits();
            Tools();
            Ores();
            Treats();
            Blocks();
            OtherCrews();
            Refusals();
            NeedsPost();
            Water();
            ModMealValue();
        }

        private static void ModMealValue()
        {
            Check.Section("compat: iSurvival's meals are worth cooking");
            var carbs = new ItemEffect { Id = "MyObjectBuilder_ConsumableItem/Pasta", Carbs = 0.3 };
            Check.That(Cooking.Value(carbs) > 0, "a meal of food groups only has a value, so its assembler is a kitchen");
            var pack = new ItemEffect { Id = "MyObjectBuilder_ConsumableItem/Pack", Food = 0.4, Health = 0.1 };
            Check.That(System.Math.Abs(Cooking.Value(pack) - 0.5) < 1e-9, "a vanilla meal keeps its value");
            Check.That(Cooking.Value(new ItemEffect { Id = "x", Carbs = 0.3, Health = -0.1 }) == 0, "one that hurts is still worth nothing");
        }

        private static void Water()
        {
            Check.Section("compat: Water Mod's depth");
            Check.That(System.Math.Abs(WaterRules.Pressure(100, 9.81) - 981) < 1e-9, "100 m down in 1 g: 981 kPa");
            Check.That(WaterRules.Pressure(-3, 9.81) == 0, "nothing above the surface");
            Check.That(!WaterRules.TooDeep(200, 9.81) && WaterRules.TooDeep(250, 9.81), "a walk stops short of the crushing depth (about 240 m in 1 g)");
            Check.That(!WaterRules.TooDeep(1000, 0.5), "lighter gravity, deeper water");
            Check.That(WaterRules.TooDeep(200, 9.81, 2000) && !WaterRules.TooDeep(200, 9.81, 0), "denser water, shallower; no density given, water's");
        }

        private static void NeedsPost()
        {
            Check.Section("compat: iSurvival's NEEDS list");
            Check.Equal("PEPCONEEDS1|HiredHands|1|5,6", string.Join(";", ModNeedsPost.Messages(new long[] { 5, 6 }, 0)), "one post for a few bodies");
            var many = new List<long>();
            for (long i = 1; i <= 70; i++)
                many.Add(i);
            var posts = ModNeedsPost.Messages(many, 0);
            Check.That(posts.Count == 2 && posts[1].StartsWith("PEPCONEEDS1|HiredHands2|1|65,") && posts[0].Split('|')[3].Split(',').Length == 64,
                "64 ids a post, a second source for the rest");
            Check.Equal("PEPCONEEDS1|HiredHands|1|;PEPCONEEDS1|HiredHands2|1|", string.Join(";", ModNeedsPost.Messages(new long[0], 2)),
                "sources no longer needed are emptied");
            Check.Equal(2, ModNeedsPost.Posts(70), "and counted");
        }

        private static void Refusals()
        {
            Check.Section("compat: why a spawn was refused");
            string limit = SpawnRefusal.Why("Ann", 32, 32, 20, "LCRW");
            Check.That(limit.Contains("bot limit (32)") && limit.Contains("20 of them belong to other mods"), "the bot limit first, with other mods' share");
            Check.That(SpawnRefusal.Why("Ann", 10, 32, 0, "LCRW").Contains("another crew's squad (LCRW)"), "else another crew on the grid");
            Check.That(SpawnRefusal.Why("Ann", 10, 32, 0, null).Contains("SpaceEngineers.log"), "else the game's log");
        }

        private static void OtherCrews()
        {
            Check.Section("compat: other crew mods' bots");
            Check.That(OtherCrewRules.Classify(false, true, false, false, null, null) == OtherCrew.None, "a player is a player");
            Check.That(OtherCrewRules.Classify(true, false, false, false, null, null) == OtherCrew.None, "ours are ours");
            Check.That(OtherCrewRules.Classify(false, false, true, false, "Shadow", "") == OtherCrew.ControllableCrew, "Controllable Crew by its mark");
            Check.That(OtherCrewRules.Classify(false, false, false, true, "X", "") == OtherCrew.AiEnabled
                && OtherCrewRules.Classify(false, false, false, false, "[AE]", "AiEnabled NPC Faction") == OtherCrew.AiEnabled, "AiEnabled by its API or faction");
            Check.That(OtherCrewRules.Classify(false, false, false, false, "Crew of Rangers", "") == OtherCrew.LivingCrews
                && OtherCrewRules.Classify(false, false, false, false, "Mine", "Our people (Living Crews)") == OtherCrew.LivingCrews, "Living Crews by its faction");
            Check.That(OtherCrewRules.Classify(false, false, false, false, "SPRT", "Space pirates") == OtherCrew.Bot, "any other bot");
            Check.That(OtherCrewRules.GreetEvent(OtherCrew.AiEnabled) == "othercrew-ae" && OtherCrewRules.GreetEvent(OtherCrew.None) == string.Empty, "a greeting event per mod");
            Check.That(OtherCrewRules.Allied(false, true) && !OtherCrewRules.Allied(false, false), "allied: our faction or a friendly one");
        }

        private static void Blocks()
        {
            Check.Section("compat: beds and kitchens from their definitions");
            Check.That(PostRules.IsLyingPose("Bed_Laying_Pose") && PostRules.IsLyingPose("Normal_Bed_Laying_Pose") && PostRules.IsLyingPose("ModBunk_Lying"),
                "the vanilla beds' poses and a mod's lying pose");
            Check.That(!PostRules.IsLyingPose("passengerseat_small") && !PostRules.IsLyingPose("Table_Sitting_Pose") && !PostRules.IsLyingPose(null),
                "seats aren't beds");
            Check.That(RoutineRules.IsKitchen("LargeBlockKitchen", null) && RoutineRules.IsKitchen("ModKitchenCounter", null), "by name, as before");
            Check.That(!RoutineRules.IsKitchen("LargeGridMacrowave", null) && RoutineRules.IsKitchen("largegridmacrowave", "Grill, LargeGridMacrowave"),
                "an odd name counts once Settings.xml names it");
            var s = new Settings { KitchenBlocks = new List<string> { " Grill " } };
            s.Validate(new List<string>());
            var a = CrewAssignment.From(new CrewRecord { Id = "k", Name = "Kai", IdentityId = 10, State = CrewState.Deployed, GridId = 7, PostId = 8 }, s, Routine.Duty);
            Check.That(RoutineRules.IsKitchen("Grill", PluginProtocol.Parse(PluginProtocol.Assign(a)).Assignment.KitchenBlocks), "the plugin gets KitchenBlocks");
        }

        private static void Treats()
        {
            Check.Section("compat: treats from Settings.xml");
            var s = new Settings();
            s.Validate(new List<string>());
            Check.That(s.Treats.Count == 3 && s.Treats.Contains("ClangCola"), "no list: the vanilla three");
            s = new Settings { Treats = new List<string> { " ModSoda ", "" } };
            s.Validate(new List<string>());
            Check.That(s.Treats.Count == 1 && s.Treats[0] == "ModSoda", "a named list, trimmed");
            var a = CrewAssignment.From(new CrewRecord { Id = "t", Name = "Tia", IdentityId = 9, State = CrewState.Deployed, GridId = 7, PostId = 8 }, s, Routine.Duty);
            var m = PluginProtocol.Parse(PluginProtocol.Assign(a));
            Check.That(Morale.IsTreat("modsoda", m.Assignment.Treats) && !Morale.IsTreat("ClangCola", m.Assignment.Treats), "the plugin gets the list");
            var fields = PluginProtocol.Assign(a).TrimEnd('\n', '\r').Split('\t');
            var old = PluginProtocol.Parse(string.Join("\t", fields, 0, 67) + "\n").Assignment;
            Check.That(Morale.IsTreat("ClangCola", old.Treats), "an older mod's assignment: the defaults");
        }

        private static void Ores()
        {
            Check.Section("compat: common ores from the voxel materials");
            var materials = new List<KeyValuePair<string, bool>>
            {
                new KeyValuePair<string, bool>("Stone", false), new KeyValuePair<string, bool>("Ice", false), new KeyValuePair<string, bool>("Ice", true),
                new KeyValuePair<string, bool>("Iron", true), new KeyValuePair<string, bool>("Sand", false), new KeyValuePair<string, bool>("Thorium", true),
            };
            var common = FieldRules.CommonOres(materials);
            Check.That(common.Contains("Stone") && common.Contains("ice") && common.Contains("Sand"), "stone, ice and a modded planet's sand are common");
            Check.That(!common.Contains("Iron") && !common.Contains("Thorium"), "deposits, modded ones too, are not");
            var bulk = FieldRules.BulkOres(materials);
            Check.That(bulk.Contains("Stone") && bulk.Contains("Sand") && !bulk.Contains("Ice"), "only never-rare ores are left out of reports; ice deposits count");
        }

        private static void Tools()
        {
            Check.Section("compat: a tool that isn't loaded falls back by speed");
            var loaded = new List<ToolCandidate>
            {
                new ToolCandidate { Subtype = "WelderItem", Kind = "Welder", Speed = 1 },
                new ToolCandidate { Subtype = "Welder2Item", Kind = "Welder", Speed = 1.5 },
                new ToolCandidate { Subtype = "Welder3Item", Kind = "Welder", Speed = 2.25 },
                new ToolCandidate { Subtype = "Welder4Item", Kind = "Welder", Speed = 3.25 },
                new ToolCandidate { Subtype = "AngleGrinderItem", Kind = "AngleGrinder", Speed = 1 },
            };
            Check.That(ToolChoice.Pick("Welder2Item", "Welder", 1, 3, loaded) == "Welder2Item", "a loaded tool is kept");
            Check.That(ToolChoice.Pick("ModWelderMk1", "Welder", 0, 3, loaded) == "WelderItem", "a missing first-tier tool: the slowest");
            Check.That(ToolChoice.Pick("ModWelderMk3", "Welder", 2, 3, loaded) == "Welder4Item", "a missing last-tier tool: the fastest");
            Check.That(ToolChoice.VanillaKind("AngleGrinderItem") == "AngleGrinder" && ToolChoice.VanillaKind("Welder3Item") == "Welder"
                && ToolChoice.VanillaKind("HandDrill4Item") == "HandDrill" && ToolChoice.VanillaKind("ModCutter") == string.Empty,
                "a disabled vanilla default still names its kind");
            Check.That(ToolChoice.Pick("ModWelderMk2", "Welder", 1, 3, loaded) == "Welder3Item", "a middle tier: the middle of the speeds");
            Check.That(ToolChoice.Pick("ModDrill", "HandDrill", 0, 3, loaded) == null, "no tool of the kind: none");
            Check.That(ToolChoice.KindOf("AngleGrinderItem", loaded) == "AngleGrinder" && ToolChoice.KindOf("Nope", loaded) == string.Empty, "a tool's kind");
        }

        private static ItemEffect E(string id, double health = 0, double food = 0, double radiation = 0, double energy = 0, double immunity = 0)
        {
            return new ItemEffect { Id = id, Health = health, Food = food, Radiation = radiation, Energy = energy, Immunity = immunity };
        }

        private static void Kits()
        {
            Check.Section("compat: kits by their main benefit");
            Check.That(KitKinds.Of(E("Medkit", health: 0.25)) == KitItem.Medkit, "the medkit heals");
            Check.That(KitKinds.Of(E("Powerkit", energy: 0.25)) == KitItem.Powerkit, "the powerkit charges");
            Check.That(KitKinds.Of(E("RadiationKit", radiation: -0.999, immunity: 1)) == KitItem.RadiationKit, "the radiation kit");
            Check.That(KitKinds.Of(E("ClangCola", health: 0.05, food: 0.03)) == KitItem.Meal, "Clang Cola heals more than it feeds but is a drink");
            Check.That(KitKinds.Of(E("MealPack_Burrito", health: 0.1, food: 0.891)) == KitItem.Meal, "a meal pack is a meal");
            Check.That(KitKinds.Of(E("MealPack_ClangCrunchies", health: -0.2, food: 1.005)) == KitItem.Meal, "a meal that hurts is still food");
            Check.That(KitKinds.Of(E("MammalMeatRaw", health: -0.4, food: -0.3)) == null, "raw meat is no kit");
            var aloe = E("RadiationReliefTablets", radiation: -1.125, food: 0.15);
            Check.That(KitKinds.Of(aloe) == KitItem.RadiationKit && !aloe.IsFood, "Aloe's tablets are a radiation kit, not food");

            var tablets = new KitCandidate { Id = "ConsumableItem/RadiationReliefTablets", Effect = aloe, Volume = 1 };
            var vanilla = new KitCandidate { Id = "ConsumableItem/RadiationKit", Vanilla = true, Effect = E("RadiationKit", radiation: -0.999, immunity: 1), Volume = 8 };
            Check.That(KitKinds.Pick(KitItem.RadiationKit, new[] { tablets, vanilla }, null) == vanilla.Id, "the vanilla kit is preferred while loaded");
            Check.That(KitKinds.Pick(KitItem.RadiationKit, new[] { tablets }, null) == tablets.Id, "a modded kit stands in without it");
            var big = new KitCandidate { Id = "ConsumableItem/BigMed", Effect = E("BigMed", health: 1), Volume = 10 };
            var small = new KitCandidate { Id = "ConsumableItem/SmallMed", Effect = E("SmallMed", health: 0.5), Volume = 1 };
            Check.That(KitKinds.Pick(KitItem.Medkit, new[] { big, small }, null) == small.Id, "among modded kits, the most per litre");
            Check.That(KitKinds.Pick(KitItem.Powerkit, new[] { big, small }, null) == null, "no powerkit loaded: none");

            Check.Section("compat: bottles by their gas");
            var o2 = new KitCandidate { Id = "OxygenContainerObject/OxygenBottle", Vanilla = true, Gas = KitKinds.Oxygen, Capacity = 100, Volume = 120 };
            var h2 = new KitCandidate { Id = "GasContainerObject/HydrogenBottle", Vanilla = true, Gas = KitKinds.Hydrogen, Capacity = 100, Volume = 120 };
            var methane = new KitCandidate { Id = "GasContainerObject/MethaneBottle", Gas = "Methane", Capacity = 50, Volume = 60 };
            var all = new List<KitCandidate> { o2, h2, methane };
            Check.That(KitKinds.Pick(KitItem.OxygenBottle, all, null) == o2.Id && KitKinds.Pick(KitItem.HydrogenBottle, all, null) == h2.Id, "oxygen and hydrogen bottles");
            Check.That(KitKinds.Pick(KitItem.HydrogenBottle, all, "Methane") == methane.Id, "a suit burning another gas gets bottles of it");
            Check.That(!KitKinds.Is(KitItem.OxygenBottle, h2, null) && !KitKinds.Is(KitItem.Medkit, o2, null), "a bottle is only its own gas's kit");
        }
    }
}
