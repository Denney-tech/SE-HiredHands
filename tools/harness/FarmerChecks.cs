using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>Phase 13, the Farmer: posts, tiers, settings, crop choice, seeds, plots, the growth and yield bonuses,
    /// crop names and <c>/hh plant</c>, the wire and the Crop button (user decisions 2026-12-03 and 2026-12-05).</summary>
    public static class FarmerChecks
    {
        private const string Veg = "MyObjectBuilder_ConsumableItem/Vegetables";
        private const string Grain = "MyObjectBuilder_PhysicalObject/Grain";
        private const string Fruit = "MyObjectBuilder_ConsumableItem/Fruit";

        public static void Run()
        {
            Posts();
            Tiers();
            Crops();
            Seeds();
            Plots();
            Bonuses();
            Names();
            Wire();
            Screen();
            Forage();
        }

        private static Crop C(string produce, string seedSubtype)
        {
            return new Crop { Produce = produce, Seed = "MyObjectBuilder_SeedItem/" + seedSubtype, MinYield = 2, MaxYield = 4 };
        }

        private static Dictionary<string, int> D(params object[] items)
        {
            var d = new Dictionary<string, int>();
            for (int i = 0; i + 1 < items.Length; i += 2)
                d[(string)items[i]] = (int)items[i + 1];
            return d;
        }

        private static void Posts()
        {
            Check.Section("farmer posts");
            Check.That(PostRules.MayPost(CrewRole.Farmer, PostKind.Farm), "a farmer posts at a farm plot or irrigation system");
            Check.That(new[] { PostKind.Kitchen, PostKind.Cargo, PostKind.Engineering, PostKind.Other }.All(k => !PostRules.MayPost(CrewRole.Farmer, k)), "and nowhere else");
            Check.That(!PostRules.MayPost(CrewRole.Chef, PostKind.Farm) && !PostRules.MayPost(CrewRole.Engineer, PostKind.Farm), "a farm block is no chef's or engineer's post");
            Check.That(PostRules.MayPost(CrewRole.Security, PostKind.Farm), "Security posts anywhere");
            Check.Equal("farm block", PostRules.KindName(PostKind.Farm), "the screen calls it a farm block");
            Check.That(PostRules.Places(CrewRole.Farmer).Contains("irrigation"), "refusals name the places");
            Check.Equal(CrewRole.Farmer, CrewRoles.FromInt(8), "the stored role number reads back");
            Check.That(CrewRoles.NeedsPlugin(CrewRole.Farmer), "farming needs the plugin");
        }

        private static void Tiers()
        {
            Check.Section("farmer tiers");
            var t = Settings.Defaults().Role(CrewRole.Farmer).Tiers;
            Check.That(t.Select(x => x.Name).SequenceEqual(new[] { "Farmer", "Botanist", "Agronomist" }), "Farmer, Botanist and Agronomist (user, 2026-12-05)");
            Check.That(t.Select(x => x.Price).SequenceEqual(new[] { 15000, 30000, 60000 }), "at 15k, 30k and 60k");
            Check.That(t.Select(x => x.Plots).SequenceEqual(new[] { 4, 8, 16 }), "tending 4, 8 and 16 plots");
            Check.That(t.Select(x => x.GrowthPercent).SequenceEqual(new[] { 110, 125, 150 }), "crops growing 1.1x, 1.25x and 1.5x as fast");
            Check.That(t.Select(x => x.BonusYield).SequenceEqual(new[] { 1, 2, 3 }), "with +1, +2 and +3 produce");
            Check.That(!t[0].Plans && !t[1].Plans && t[2].Plans, "the Agronomist plans crops and makes seeds");
            Check.That(Settings.Defaults().Role(CrewRole.Chef).Tiers[2].Plans, "the Head Chef still plans the menu");
            var bad = Settings.Defaults();
            bad.Role(CrewRole.Farmer).Tiers[0].GrowthPercent = 0;
            bad.Role(CrewRole.Farmer).Tiers[1].Plots = -3;
            bad.Role(CrewRole.Farmer).Tiers[2].ForageMultiplier = 0;
            bad.Role(CrewRole.Farmer).Tiers[2].ForageMeters = 5000;
            var w = new List<string>();
            bad.Validate(w);
            Check.That(bad.Role(CrewRole.Farmer).Tiers[0].GrowthPercent == 110 && bad.Role(CrewRole.Farmer).Tiers[1].Plots == 8 && bad.Role(CrewRole.Farmer).Tiers[2].ForageMultiplier == 4
                && bad.Role(CrewRole.Farmer).Tiers[2].ForageMeters == 200 && w.Count(x => x.Contains("Role Farmer")) == 4,
                "bad farmer values are repaired, with warnings");
        }

        private static void Crops()
        {
            Check.Section("farmer crops");
            var veg = C(Veg, "Vegetables");
            var grain = C(Grain, "Grain");
            var fruit = C(Fruit, "Fruit");
            var crops = new List<Crop> { veg, grain, fruit };
            var recipes = new List<Recipe>
            {
                new Recipe { Id = "a", Meal = new ItemEffect { Id = "m/A", Food = 0.3 }, Inputs = { { Veg, 3 }, { Fruit, 1 } } },
                new Recipe { Id = "b", Meal = new ItemEffect { Id = "m/B", Food = 0.3 }, Inputs = { { Grain, 1 }, { Veg, 1 } } },
                new Recipe { Id = "c", Meal = new ItemEffect { Id = "m/C", Food = 0.3, Health = -0.4 }, Inputs = { { Fruit, 9 } } },
            };
            var demand = Farming.Demand(recipes);
            Check.That(demand[Veg] == 4 && demand[Grain] == 1 && demand[Fruit] == 1, "demand is what the meal recipes call for (none from a meal that hurts)");

            var seeds = D(veg.Seed, 2, grain.Seed, 2, fruit.Seed, 2);
            Check.That(Farming.PickCrop(crops, demand, seeds, null, string.Empty, 1) == veg, "with nothing stored, the crop the recipes call for most");
            var stocked = D(veg.Seed, 2, grain.Seed, 2, fruit.Seed, 2, Veg, 8);
            Check.That(Farming.PickCrop(crops, demand, stocked, null, string.Empty, 1) == fruit, "with vegetables stocked twice over, the next: fruit (ties: more seeds, then the name)");
            var growing = D(Fruit, 3);
            Check.That(Farming.PickCrop(crops, demand, stocked, growing, string.Empty, 1) == grain, "what is growing counts too");
            Check.That(Farming.PickCrop(crops, demand, D(grain.Seed, 1), null, string.Empty, 1) == grain, "only crops with a seed to hand");
            Check.That(Farming.PickCrop(crops, demand, D(grain.Seed, 1), null, string.Empty, 2) == null, "and enough of them for a plot");
            Check.That(Farming.PickCrop(crops, demand, seeds, null, "fruit", 1) == fruit, "a farmer's own crop comes first");
            Check.That(Farming.PickCrop(crops, demand, D(veg.Seed, 3), null, "Fruit", 1) == null, "and only that crop");
            var mushroom = C("MyObjectBuilder_ConsumableItem/Mushrooms", "Mushrooms");
            Check.That(Farming.PickCrop(new List<Crop> { mushroom, grain }, demand, D(mushroom.Seed, 5, grain.Seed, 1, Grain, 50), null, string.Empty, 1) == grain,
                "a crop no recipe uses comes after one that is well stocked");
            Check.Equal(4, Farming.ExpectedYield(veg, 1), "a farmer expects 3 from the game's 2-4 and 1 more");
        }

        private static void Seeds()
        {
            Check.Section("farmer seeds");
            Check.Equal(4, Farming.SeedsToMake(5, 1, 1, 0, 10), "seeds for the empty plots, less those stored");
            Check.Equal(2, Farming.SeedsToMake(5, 1, 1, 2, 10), "and those queued");
            Check.Equal(3, Farming.SeedsToMake(5, 1, 0, 0, 5), "keeping 2 produce back for the chef");
            Check.Equal(0, Farming.SeedsToMake(5, 1, 0, 0, 2), "none from the last 2");
            Check.Equal(0, Farming.SeedsToMake(0, 1, 0, 0, 10), "none with no empty plot");
            Check.Equal(6, Farming.SeedsToMake(3, 2, 0, 0, 10), "plots that take 2 seeds each");
        }

        private static void Plots()
        {
            Check.Section("farmer plots");
            var byDistance = new List<long> { 1, 2, 3, 4, 5, 6 };
            Check.That(Farming.Claim(byDistance, new HashSet<long>(), 4).SequenceEqual(new long[] { 1, 2, 3, 4 }), "a Farmer tends the 4 nearest plots");
            Check.That(Farming.Claim(byDistance, new HashSet<long> { 2, 3 }, 4).SequenceEqual(new long[] { 1, 4, 5, 6 }), "skipping those another farmer holds");
            Check.Equal(6, Farming.Claim(byDistance, null, 16).Count, "an Agronomist all six");
        }

        private static void Bonuses()
        {
            Check.Section("farmer bonuses");
            Check.Equal(10f, Farming.ExtraGrowthFrames(110, 100), "at 1.1x a plant grows 10 extra frames in 100");
            Check.Equal(50f, Farming.ExtraGrowthFrames(150, 100), "at 1.5x, 50");
            Check.Equal(0f, Farming.ExtraGrowthFrames(80, 100), "never slower than the game");
            Check.Equal(5, Farming.Yield(3, 2, true), "a Botanist's harvest: the game's 3 and 2 more");
            Check.Equal(0, Farming.Yield(3, 2, false), "a dead plant gives nothing");
            Check.That(Farming.WaitToHeal(true, true, 80f, true), "a grown plant below full health that is healing is left to heal (user, 2026-12-06)");
            Check.That(!Farming.WaitToHeal(true, true, 100f, true), "at full health it is harvested");
            Check.That(!Farming.WaitToHeal(true, true, 80f, false), "one that isn't healing (dry, too hot or cold) is harvested now");
            Check.That(!Farming.WaitToHeal(true, false, 0f, true), "a dead one is cleared");
            Check.That(!Farming.WaitToHeal(false, true, 80f, true), "a growing one isn't harvestable anyway");
        }

        private static void Names()
        {
            Check.Section("farmer names and /hh plant");
            Check.Equal("Vegetables", Farming.CropName(Veg), "a crop goes by its produce subtype");
            var known = new List<string> { "Fruit", "Grain", "Mushrooms", "Vegetables" };
            Check.Equal("Mushrooms", Farming.ParseCrop("mushroom", known), "a crop named without its s");
            Check.Equal("Grain", Farming.ParseCrop("GRAIN", known), "any case");
            Check.Equal(string.Empty, Farming.ParseCrop("balanced", known), "balanced goes back to the mix");
            Check.That(Farming.ParseCrop("cheese", known) == null, "an unknown crop is refused");
            Check.Equal("Grain", Farming.NextCrop("Fruit", known), "the picker steps to the next crop");
            Check.Equal(string.Empty, Farming.NextCrop("Vegetables", known), "and back to balanced after the last");
            var farmer = new CrewRecord { Id = "f", Name = "F", FactionId = 1, Role = CrewRole.Farmer };
            Check.That(Rules.CropProblem(farmer, 1, true, "Grain", known) == null && Rules.CropProblem(farmer, 1, true, string.Empty, known) == null, "a farmer may be set to a crop or the mix");
            Check.Equal("Only farmers plant crops.", Rules.CropProblem(new CrewRecord { FactionId = 1, Role = CrewRole.Chef }, 1, true, "Grain", known), "only farmers have a crop");
            Check.Equal("Only faction leaders may manage crew.", Rules.CropProblem(farmer, 1, false, "Grain", known), "only those who manage crew set it");
            var posted = new CrewRecord { Id = "p", FactionId = 1, Role = CrewRole.Farmer, State = CrewState.Deployed, GridId = 77 };
            var chef = new CrewRecord { Id = "c", FactionId = 1, Role = CrewRole.Chef, State = CrewState.Deployed, GridId = 77 };
            Check.That(Farming.PostedFarmers(new[] { posted, chef }, 1, new HashSet<long> { 77 }).Select(r => r.Id).SequenceEqual(new[] { "p" }), "/hh plant finds the farmers posted on the grid group");
            string crop;
            Check.That(ChatCommands.TryParsePlant("plant grain", out crop) && crop == "grain", "/hh plant grain");
            Check.That(ChatCommands.TryParsePlant("plant", out crop) && crop == string.Empty, "/hh plant alone");
            Check.That(!ChatCommands.TryParsePlant("planted", out crop), "not another word");
            Check.That(ChatCommands.Help.Contains("/hh plant"), "the help lists it");
        }

        private static void Wire()
        {
            Check.Section("farmer wire");
            var r = new CrewRecord { Id = "f", Name = "F", FactionId = 1, Role = CrewRole.Farmer, Tier = 2, GridId = 77, IdentityId = 900, Crop = "Grain" };
            Check.Equal("Grain", RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { r })).Single().Crop, "the record keeps the farmer's crop");
            Check.Equal(string.Empty, RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { new CrewRecord { Id = "o", Name = "O", FactionId = 1 } })).Single().Crop, "a record without one plants the mix");
            var a = PluginProtocol.Parse(PluginProtocol.Assign(CrewAssignment.From(r, Settings.Defaults(), Routine.Duty))).Assignment;
            Check.That(a != null && a.Crop == "Grain" && a.Plots == 16 && a.GrowthPercent == 150 && a.BonusYield == 3 && a.Plans, "an Agronomist is told its crop, plots, growth, yield and that it plans");
            var m = new CrewRecord { Id = "m", Name = "M", FactionId = 1, Role = CrewRole.Miner, IdentityId = 901, Crop = "Grain" };
            Check.Equal(string.Empty, PluginProtocol.Parse(PluginProtocol.Assign(CrewAssignment.From(m, Settings.Defaults(), Routine.Duty))).Assignment.Crop, "only farmers are told a crop");
            var q = MessageCodec.Decode(MessageCodec.EncodeRequest(new Request { Kind = RequestKind.SetCrop, CrewId = "f", Name = "Grain" })) as Request;
            Check.That(q != null && q.Kind == RequestKind.SetCrop && q.Name == "Grain", "a set-crop request round trips");
        }

        private static void Forage()
        {
            Check.Section("farmer hunting and gathering");
            var t = Settings.Defaults().Role(CrewRole.Farmer).Tiers;
            Check.That(t.Select(x => x.WeaponsContainer).SequenceEqual(new[] { Loadouts.Sidearm, Loadouts.GuardLight, Loadouts.GuardLight }),
                "armed pistol, rifle, rifle (user, 2026-12-05)");
            Check.That(t.Select(x => x.ForageMultiplier).SequenceEqual(new[] { 2, 3, 4 }), "taking x2, x3 and x4 of a player's");
            Check.That(t.Select(x => x.ForageMeters).SequenceEqual(new[] { 100, 150, 200 }), "within 100, 150 and 200 m");
            Check.Equal(1, Settings.Defaults().Role(CrewRole.Miner).Tiers[0].ForageMultiplier, "other roles gather like a player");
            Check.Equal(3, Farming.ExtraForage(1, 4), "an Agronomist's bush gives 3 more than a player's 1");
            Check.Equal(4, Farming.ExtraForage(4, 2), "a Farmer's 4-meat wolf gives 4 more");
            Check.Equal(0, Farming.ExtraForage(3, 1), "x1 adds nothing");
            Check.Equal(0, Farming.ExtraForage(0, 4), "an empty find adds nothing");
            Check.Equal("wolf", Farming.AnimalName("Space_Wolf"), "a wolf on the radio");
            Check.Equal("spider", Farming.AnimalName("Space_spider_black"), "a spider of any colour");
            Check.Equal("animal", Farming.AnimalName(string.Empty), "an unknown animal");

            Check.Equal(SquadOrder.Forage, ChatCommands.OrderOf("forage"), "/hh forage");
            Check.That(KeyBindings.Orders.Contains(SquadOrder.Forage) && new KeyBindings().Of(SquadOrder.Forage) != null, "Forage has a key");
            Check.Equal(FieldJob.Forage, FieldRules.Job(CrewRole.Farmer, SquadOrder.Forage), "farmers hunt and gather");
            Check.Equal(FieldJob.Collect, FieldRules.Job(CrewRole.Quartermaster, SquadOrder.Forage), "quartermasters pick up and haul");
            Check.Equal(FieldJob.Guard, FieldRules.Job(CrewRole.Security, SquadOrder.Forage), "fighters guard the hunters");
            Check.Equal(FieldJob.Scout, FieldRules.Job(CrewRole.Farmer, SquadOrder.Explore), "on Explore a farmer scouts (and gathers on the way)");
            Check.That(FieldRules.IsField(SquadOrder.Forage), "Forage is a field order");
            Check.That(FieldRules.OrderProblem(SquadOrder.Forage, false, true, string.Empty) != null, "refused off a planet");
            Check.That(FieldRules.OrderProblem(SquadOrder.Forage, true, false, string.Empty).Contains("Farmer"), "refused without a farmer");
            Check.That(FieldRules.OrderProblem(SquadOrder.Forage, true, true, string.Empty) == null, "taken on a planet with a farmer");
            Check.Equal(150, FieldRules.AreaMeters(FieldJob.Forage, CrewRole.Farmer, 100, 150), "a Botanist forages within 150 m");
            Check.Equal((int)FieldRules.WorkMeters, FieldRules.AreaMeters(FieldJob.Forage, CrewRole.Farmer, 100), "no set area: the work area");
            Check.Equal(VehicleGoal.Stop, HelmRules.Goal(new HelmSituation { InSquad = true, Order = SquadOrder.Forage }), "the vehicle waits for the haul");

            var f = new CrewRecord { Id = "g", Name = "G", FactionId = 1, Role = CrewRole.Farmer, Tier = 2, IdentityId = 902, LeaderIdentityId = 5, Order = SquadOrder.Forage, State = CrewState.Deployed };
            var a = PluginProtocol.Parse(PluginProtocol.Assign(CrewAssignment.From(f, Settings.Defaults(), Routine.Duty, 0, 0))).Assignment;
            Check.That(a != null && a.Order == SquadOrder.Forage && a.ForageMultiplier == 4 && a.WorkRadius == 200, "an Agronomist on a forage order is told x4 within 200 m");
            var s = new CrewRecord { Id = "s", Name = "S", FactionId = 1, Role = CrewRole.Security, IdentityId = 903, LeaderIdentityId = 5, Order = SquadOrder.Forage };
            var b = PluginProtocol.Parse(PluginProtocol.Assign(CrewAssignment.From(s, Settings.Defaults(), Routine.Duty, 0, 0))).Assignment;
            Check.That(b.ForageMultiplier == 1 && b.WorkRadius == (int)FieldRules.WorkMeters, "a guard on it gathers like a player and guards the work area");
        }

        private static void Screen()
        {
            Check.Section("farmer screen");
            var farmer = new CrewRecord { Id = "f", Name = "F", FactionId = 1, Role = CrewRole.Farmer, State = CrewState.Deployed };
            var v = new RosterView { FactionId = 1, BlockId = 501, CanManage = true, FactionCap = 8, GridCap = 4, ViewerIdentityId = 50, MaxSquad = 4 };
            v.Records.Add(farmer);
            var m = new HiredHands.Core.Ui.CrewScreenModel(new HiredHands.Core.Ui.Rect(0.1f, 0.08f, 0.8f, 0.84f), new[] { "Default_Astronaut" });
            m.SetView(v, 10);
            m.HandleInput(m.RowRect(0).CenterX, m.RowRect(0).CenterY, true, false, false, 0, 10);
            m.HandleInput(m.RowRect(0).CenterX, m.RowRect(0).CenterY, true, true, true, 0, 10);
            Check.That(m.SelectedIsFarmer() && !m.SelectedIsChef(), "a farmer shows the crop picker");
            Check.Equal("No crops are loaded.", m.CropProblem(), "it needs the loaded crops");
            m.Crops.AddRange(new[] { "Fruit", "Grain" });
            m.HandleInput(m.OreButton.CenterX, m.OreButton.CenterY, true, false, false, 0, 11);
            var q = m.HandleInput(m.OreButton.CenterX, m.OreButton.CenterY, true, true, true, 0, 11);
            Check.That(q != null && q.Kind == RequestKind.SetCrop && q.CrewId == "f" && q.Name == "Fruit", "a click sets the next crop");
        }
    }
}
