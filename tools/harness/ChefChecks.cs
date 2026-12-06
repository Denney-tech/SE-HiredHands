using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>Phase 12, the Chef: posts, tiers, settings, duties, the menu and stock rules, the meal override and the
    /// wire formats (user decisions 2026-12-03).</summary>
    public static class ChefChecks
    {
        private const double Threshold = 0.3;

        public static void Run()
        {
            Posts();
            Tiers();
            Duties();
            Menu();
            Stock();
            Meals();
            Wire();
            Screen();
        }

        private static Recipe R(string meal, double food, double health, int amount, double seconds, params object[] inputs)
        {
            var r = new Recipe
            {
                Id = "MyObjectBuilder_BlueprintDefinition/" + meal,
                Meal = new ItemEffect { Id = "MyObjectBuilder_ConsumableItem/MealPack_" + meal, Food = food, Health = health },
                Amount = amount,
                Seconds = seconds,
            };
            for (int i = 0; i + 1 < inputs.Length; i += 2)
                r.Inputs[(string)inputs[i]] = (int)inputs[i + 1];
            return r;
        }

        private static Dictionary<string, int> Stores(params object[] items)
        {
            var d = new Dictionary<string, int>();
            for (int i = 0; i + 1 < items.Length; i += 2)
                d[(string)items[i]] = (int)items[i + 1];
            return d;
        }

        private static void Posts()
        {
            Check.Section("chef posts");
            Check.That(PostRules.MayPost(CrewRole.Chef, PostKind.Kitchen), "a chef posts at a kitchen");
            Check.That(new[] { PostKind.Engineering, PostKind.Cargo, PostKind.Other, PostKind.Medical, PostKind.Bed }.All(k => !PostRules.MayPost(CrewRole.Chef, k)), "and nowhere else");
            Check.That(!PostRules.MayPost(CrewRole.Engineer, PostKind.Kitchen), "a Food Processor is no engineer's post (user, 2026-12-03)");
            Check.That(PostRules.MayPost(CrewRole.Security, PostKind.Kitchen), "Security posts at any block");
            Check.Equal("kitchen", PostRules.KindName(PostKind.Kitchen), "the screen calls it a kitchen");
            Check.That(PostRules.Places(CrewRole.Chef).Contains("food processor"), "refusals name the places");
            Check.Equal(CrewRole.Chef, CrewRoles.FromInt(7), "the stored role number reads back");
            CrewRole role;
            Check.That(CrewRoles.TryParse("chef", out role) && role == CrewRole.Chef, "the role parses by name");
            Check.That(CrewRoles.NeedsPlugin(CrewRole.Chef), "cooking needs the plugin");
            Check.That(RoutineRules.IsKitchen("FoodProcessor") && RoutineRules.IsKitchen("LargeBlockInsetKitchen") && RoutineRules.IsKitchen("SmallBlockKitchenFridge"), "the kitchen posts are kitchen blocks");
        }

        private static void Tiers()
        {
            Check.Section("chef tiers");
            var s = Settings.Defaults();
            var t = s.Role(CrewRole.Chef).Tiers;
            Check.That(t.Select(x => x.Name).SequenceEqual(new[] { "Cook", "Chef", "Head Chef" }), "Cook, Chef and Head Chef");
            Check.That(t.Select(x => x.Price).SequenceEqual(new[] { 15000, 30000, 60000 }), "at 15k, 30k and 60k");
            Check.That(t.Select(x => x.CookSpeedPercent).SequenceEqual(new[] { 100, 150, 200 }), "cooking at 1x, 1.5x and 2x a Food Processor");
            Check.That(!t[0].Plans && !t[1].Plans && t[2].Plans, "the Head Chef plans the menu");
            Check.That(t.All(x => x.WeaponsContainer == Loadouts.Sidearm && x.Models.Count > 0), "with a sidearm and the support looks");
            Check.That(s.Role(CrewRole.Engineer).Tiers.All(x => x.CookSpeedPercent == 100 && !x.Plans), "other roles keep the defaults");
            Check.Equal(4, s.MealsPerCrew, "4 meals per crew member by default");

            var bad = Settings.Defaults();
            bad.MealsPerCrew = -1;
            bad.Role(CrewRole.Chef).Tiers[1].CookSpeedPercent = 5;
            var w = new List<string>();
            bad.Validate(w);
            Check.That(bad.MealsPerCrew == 4 && w.Any(x => x.Contains("MealsPerCrew")), "a bad stock size is repaired, with a warning");
            Check.That(bad.Role(CrewRole.Chef).Tiers[1].CookSpeedPercent == 150 && w.Any(x => x.Contains("CookSpeedPercent")), "and a bad speed");
        }

        private static void Duties()
        {
            Check.Section("chef duties");
            Check.That(RoleDuties.Main(CrewRole.Chef, Duty.Cook) && !RoleDuties.Does(CrewRole.Quartermaster, Duty.Cook), "cooking is the chef's alone");
            Check.That(RoleDuties.Secondary(CrewRole.Chef, Duty.SupplyPeople) && !RoleDuties.Main(CrewRole.Chef, Duty.SupplyPeople), "it hands out food when no quartermaster can");
            Check.That(RoleDuties.SuppliesOnly(CrewRole.Chef, KitItem.Meal) && !RoleDuties.SuppliesOnly(CrewRole.Chef, KitItem.Medkit) && RoleDuties.SuppliesOnly(CrewRole.Quartermaster, KitItem.Medkit), "meals only");
            Check.That(RoleDuties.KeepsExtra(CrewRole.Chef, KitItem.Meal) && !RoleDuties.KeepsExtra(CrewRole.Chef, KitItem.Medkit), "it keeps extra meals");
            var kit = new KitSettings();
            Check.Equal(kit.Meals + kit.Extras, Provisions.Wanted(KitItem.Meal, kit, CrewRole.Chef, true), "its kit carries the extras");
        }

        private static void Menu()
        {
            Check.Section("chef menu");
            var chili = R("Chili", 0.4, 0.1, 1, 8, "Vegetables", 2, "Grain", 1);
            var slaw = R("GardenSlaw", 0.2, 0.05, 1, 8, "Vegetables", 1);
            var bar = R("FruitBar", 0.2, 0.05, 1, 8, "Grain", 1);
            var steak = R("SteakDinner", 1.0, 0.1, 1, 8, "Meat", 1);
            var slop = R("Slop", 0.3, -0.4, 1, 8, "Grain", 1);
            var all = new List<Recipe> { chili, slaw, bar, steak, slop };

            Check.That(Cooking.IsMeal(chili) && !Cooking.IsMeal(slop), "a meal that hurts is never cooked");
            Check.That(Cooking.EatenWhole(chili.Meal, Threshold) && !Cooking.EatenWhole(steak.Meal, Threshold), "crew eat a chili whole at 30%, not a steak dinner");
            Check.Equal(2, Cooking.Runs(chili, Stores("Vegetables", 5, "Grain", 3)), "runs are limited by the scarcest ingredient");
            Check.Equal(0, Cooking.Runs(chili, Stores("Vegetables", 5)), "none without one of them");

            var stores = Stores("Vegetables", 2, "Grain", 2);
            Check.That(Cooking.Pick(all, stores, Threshold, string.Empty, false) == chili, "a cook makes the best meal it can now");
            Check.That(Cooking.Pick(all, stores, Threshold, string.Empty, true) == slaw, "a head chef plans: two slaws and two bars feed more than a chili and a bar");
            Check.Equal(4, stores["Vegetables"] + stores["Grain"], "picking leaves the stores alone");
            Check.That(Cooking.Pick(all, Stores("Meat", 1, "Vegetables", 2, "Grain", 1), Threshold, string.Empty, false) == chili, "a meal eaten whole before a bigger one");
            Check.That(Cooking.Pick(all, Stores("Meat", 1), Threshold, string.Empty, false) == steak, "but a big meal beats none");
            Check.That(Cooking.Pick(all, Stores("Grain", 3), Threshold, string.Empty, false) == bar, "never the slop");
            Check.That(Cooking.Pick(all, new Dictionary<string, int>(), Threshold, string.Empty, true) == null, "nothing to cook from empty stores");

            Check.That(Cooking.Pick(all, stores, Threshold, "FruitBar", false) == bar, "a chef's own meal comes first");
            Check.That(Cooking.Pick(all, stores, Threshold, "fruitbar", true) == bar, "named any case, even by a head chef");
            Check.That(Cooking.Pick(all, Stores("Vegetables", 2), Threshold, "FruitBar", false) == null, "and only that meal");

            var big = new List<Recipe>();
            for (int i = 0; i < 20; i++)
                big.Add(R("Meal" + i, 0.05 * (i + 1), 0, 1, 8, "Grain", 1 + (i % 3), "Vegetables", 1 + (i % 2)));
            var many = Stores("Grain", 500, "Vegetables", 500);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var pick = Cooking.Pick(big, many, Threshold, string.Empty, true);
            Check.That(pick != null && sw.ElapsedMilliseconds < 500, "a plan over 20 recipes and full stores is quick (" + sw.ElapsedMilliseconds + " ms)");
        }

        private static void Stock()
        {
            Check.Section("chef stock");
            Check.Equal(12, Cooking.StockShort(4, 3, 0, 0), "4 meals for each of 3 crew");
            Check.Equal(5, Cooking.StockShort(4, 3, 5, 2), "less what is stored and queued");
            Check.Equal(0, Cooking.StockShort(4, 3, 20, 0), "nothing past the stock");
            Check.Equal(4, Cooking.StockShort(4, 0, 0, 0), "at least the chef itself is fed");
            Check.Equal(0, Cooking.StockShort(0, 5, 0, 0), "no stock at 0");
            var two = R("Dumplings", 0.3, 0.1, 2, 8, "Grain", 1);
            Check.Equal(3, Cooking.RunsFor(5, two), "runs round up to the meals");
            Check.Equal(0, Cooking.RunsFor(0, two), "none for none");
            Check.Equal(8.0, Cooking.CookSeconds(two, 100), "a cook works at a Food Processor's speed");
            Check.Equal(4.0, Cooking.CookSeconds(two, 200), "a head chef twice as fast");
            Check.That(System.Math.Abs(Cooking.CookSeconds(two, 150) - (8.0 / 1.5)) < 1e-9, "a chef at 1.5x");
        }

        private static void Meals()
        {
            Check.Section("chef meals");
            Check.Equal("Chili", Cooking.MealName("MyObjectBuilder_ConsumableItem/MealPack_Chili"), "a meal pack goes by its meal");
            Check.Equal("MammalMeatCooked", Cooking.MealName("MyObjectBuilder_ConsumableItem/MammalMeatCooked"), "other food by its subtype");
            var known = new List<string> { "Chili", "GardenSlaw", "SteakDinner" };
            Check.Equal("GardenSlaw", Cooking.ParseMeal("garden slaw", known), "a meal named with spaces");
            Check.Equal(string.Empty, Cooking.ParseMeal("menu", known), "menu goes back to the menu");
            Check.Equal(string.Empty, Cooking.ParseMeal(" ", known), "so does nothing");
            Check.That(Cooking.ParseMeal("cheese", known) == null, "an unknown meal is refused");
            Check.Equal("GardenSlaw", Cooking.NextMeal("Chili", known), "the picker steps to the next meal");
            Check.Equal(string.Empty, Cooking.NextMeal("SteakDinner", known), "and back to the menu after the last");
            var chef = new CrewRecord { Id = "c", Name = "C", FactionId = 1, Role = CrewRole.Chef };
            Check.That(Rules.MealProblem(chef, 1, true, "Chili", known) == null && Rules.MealProblem(chef, 1, true, string.Empty, known) == null, "a chef may be set to a meal or the menu");
            Check.That(Rules.MealProblem(chef, 1, true, "cheese", known).StartsWith("That isn't a meal"), "nothing else");
            Check.Equal("Only chefs cook.", Rules.MealProblem(new CrewRecord { FactionId = 1, Role = CrewRole.Miner }, 1, true, "Chili", known), "only chefs have a meal");
            Check.Equal("Only faction leaders may manage crew.", Rules.MealProblem(chef, 1, false, "Chili", known), "only those who manage crew set it");

            var posted = new CrewRecord { Id = "p", FactionId = 1, Role = CrewRole.Chef, State = CrewState.Deployed, GridId = 77 };
            var standby = new CrewRecord { Id = "s", FactionId = 1, Role = CrewRole.Chef, State = CrewState.Standby, GridId = 78 };
            var reserve = new CrewRecord { Id = "r", FactionId = 1, Role = CrewRole.Chef, State = CrewState.Reserve, GridId = 77 };
            var other = new CrewRecord { Id = "o", FactionId = 2, Role = CrewRole.Chef, State = CrewState.Deployed, GridId = 77 };
            var miner = new CrewRecord { Id = "m", FactionId = 1, Role = CrewRole.Miner, State = CrewState.Deployed, GridId = 77 };
            var found = Cooking.PostedChefs(new[] { posted, standby, reserve, other, miner }, 1, new HashSet<long> { 77, 78 });
            Check.That(found.Select(r => r.Id).SequenceEqual(new[] { "p", "s" }), "/hh cook finds the faction's chefs posted on the grid group");
            Check.Equal(0, Cooking.PostedChefs(new[] { posted }, 1, new HashSet<long> { 12 }).Count, "nobody posted elsewhere");
            string meal;
            Check.That(ChatCommands.TryParseCook("cook chili", out meal) && meal == "chili", "/hh cook chili");
            Check.That(ChatCommands.TryParseCook("cook", out meal) && meal == string.Empty, "/hh cook alone");
            Check.That(!ChatCommands.TryParseCook("cooking", out meal), "not another word");
            Check.That(ChatCommands.Help.Contains("/hh cook"), "the help lists it");
        }

        private static void Wire()
        {
            Check.Section("chef wire");
            var r = new CrewRecord { Id = "c", Name = "C", FactionId = 1, Role = CrewRole.Chef, Tier = 2, GridId = 77, IdentityId = 900, Meal = "Chili" };
            var back = RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { r })).Single();
            Check.Equal("Chili", back.Meal, "the record keeps the chef's meal");
            var old = RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { new CrewRecord { Id = "o", Name = "O", FactionId = 1 } })).Single();
            Check.Equal(string.Empty, old.Meal, "a record without one cooks from the menu");

            var s = Settings.Defaults();
            s.MealsPerCrew = 6;
            var a = PluginProtocol.Parse(PluginProtocol.Assign(CrewAssignment.From(r, s, Routine.Duty))).Assignment;
            Check.That(a != null && a.Meal == "Chili" && a.MealsPerCrew == 6 && a.CookSpeedPercent == 200 && a.Plans, "a head chef is told its meal, the stock, its speed and that it plans");
            r.Tier = 0;
            a = PluginProtocol.Parse(PluginProtocol.Assign(CrewAssignment.From(r, s, Routine.Duty))).Assignment;
            Check.That(a.CookSpeedPercent == 100 && !a.Plans, "a cook neither speeds up nor plans");
            var m = new CrewRecord { Id = "m", Name = "M", FactionId = 1, Role = CrewRole.Miner, IdentityId = 901, Meal = "Chili" };
            a = PluginProtocol.Parse(PluginProtocol.Assign(CrewAssignment.From(m, s, Routine.Duty))).Assignment;
            Check.Equal(string.Empty, a.Meal, "only chefs are told a meal");

            var q = new Request { Kind = RequestKind.SetMeal, CrewId = "c", BlockId = 5, Name = "Chili" };
            var qb = MessageCodec.Decode(MessageCodec.EncodeRequest(q)) as Request;
            Check.That(qb != null && qb.Kind == RequestKind.SetMeal && qb.Name == "Chili" && qb.BlockId == 5, "a set-meal request round trips");
        }

        private static void Screen()
        {
            Check.Section("chef screen");
            var chef = new CrewRecord { Id = "c", Name = "C", FactionId = 1, Role = CrewRole.Chef, Tier = 0, State = CrewState.Deployed };
            var v = new RosterView { FactionId = 1, BlockId = 501, CanManage = true, FactionCap = 8, GridCap = 4, ViewerIdentityId = 50, MaxSquad = 4 };
            v.Records.Add(chef);
            var m = new HiredHands.Core.Ui.CrewScreenModel(new HiredHands.Core.Ui.Rect(0.1f, 0.08f, 0.8f, 0.84f), new[] { "Default_Astronaut" });
            m.SetView(v, 10);
            m.HandleInput(m.RowRect(0).CenterX, m.RowRect(0).CenterY, true, false, false, 0, 10);
            m.HandleInput(m.RowRect(0).CenterX, m.RowRect(0).CenterY, true, true, true, 0, 10);
            Check.That(m.SelectedIsChef() && !m.SelectedIsMiner(), "a chef shows the meal picker");
            Check.Equal("No meals are loaded.", m.MealProblem(), "it needs the loaded meals");
            m.Meals.AddRange(new[] { "Chili", "GardenSlaw" });
            Check.Equal("Chili", m.NextMeal(), "the picker starts at the first meal");
            m.HandleInput(m.OreButton.CenterX, m.OreButton.CenterY, true, false, false, 0, 11);
            var q = m.HandleInput(m.OreButton.CenterX, m.OreButton.CenterY, true, true, true, 0, 11);
            Check.That(q != null && q.Kind == RequestKind.SetMeal && q.CrewId == "c" && q.Name == "Chili", "a click sets the next meal");
        }
    }
}
