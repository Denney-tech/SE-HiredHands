using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.ModAPI;
using VRage.Game;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// The test station owned by a test player, with a chef (Phase 12) of its faction. The cargo holds a Grain and a
    /// Fruit only, so the one meal it can make is a Fruit Bar. The chef keeps one meal per crew member, and no personal
    /// kit, so the kit's top-up leaves the cooked meal in the cargo.
    /// </summary>
    public abstract class ChefScenario : StationScenario
    {
        protected static readonly MyDefinitionId Grain = new MyDefinitionId(typeof(MyObjectBuilder_PhysicalObject), "Grain");

        protected static readonly MyDefinitionId Fruit = new MyDefinitionId(typeof(MyObjectBuilder_ConsumableItem), "Fruit");

        protected static readonly MyDefinitionId FruitBar = new MyDefinitionId(typeof(MyObjectBuilder_ConsumableItem), "MealPack_FruitBar");

        protected MyCubeBlock BlockAt(Vector3I cell) => Station.Grid.GetCubeBlock(cell)?.FatBlock;

        protected int InCargo(MyDefinitionId item) => (int)Station.Cargo.GetInventory(0).GetItemAmount(item);

        protected void StockPantry()
        {
            var cargo = Station.Cargo.GetInventory(0);
            cargo.AddItems(1, new MyObjectBuilder_PhysicalObject { SubtypeName = Grain.SubtypeName });
            cargo.AddItems(1, new MyObjectBuilder_ConsumableItem { SubtypeName = Fruit.SubtypeName });
        }

        /// <summary>Posts the chef at <paramref name="postId"/> with a stock of one meal per crew member and no kit.</summary>
        protected void AssignChef(long postId, int tier)
        {
            Events.Clear();
            var a = new Assignment
            {
                IdentityId = Identity, CrewId = "scenario", Role = CrewRole.Chef, Tier = tier, GridId = Station.Grid.EntityId, Activity = "Duty",
                PostId = postId, BedId = Station.Bed.EntityId, MealsPerCrew = 1, CookSpeedPercent = tier == 2 ? 200 : 100, Plans = tier == 2,
                Kit = new KitSettings { Meals = 0, Medkits = 0, OxygenBottles = 0, HydrogenBottles = 0, Powerkits = 0, RadiationKits = 0, Extras = 0 },
            };
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));
        }

        protected string Reports()
        {
            return string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail.Replace('\t', ' ')));
        }
    }

    /// <summary>
    /// A Head Chef posted at the button panel, with a full Kitchen block (no terminal) across the station: it takes the
    /// Grain and the Fruit from the cargo, cooks a Fruit Bar at the kitchen ("cooked") and stores it in the cargo.
    /// </summary>
    public sealed class ChefCooksAtKitchen : ChefScenario
    {
        private static readonly Vector3I KitchenCell = new Vector3I(-3, 1, -3);

        public override int MaxFrames => 5000;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_Kitchen(), "LargeBlockKitchen", KitchenCell));
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(8000, 0, 0), "HKA"))
                yield return w;
            if (!Ready)
                yield break;
            var kitchen = Station.Grid.GetCubeBlock(KitchenCell);
            if (!Check(kitchen != null && RoutineRules.IsKitchen(kitchen.BlockDefinition.Id.SubtypeName) && !(kitchen.FatBlock is MyTerminalBlock),
                "the station has a Kitchen block without a terminal"))
                yield break;
            StockPantry();

            AssignChef(Station.Panel.EntityId, 2);
            foreach (var w in Walk(() => Has("cooked"), 3000))
                yield return w;
            Log("reports: " + Reports());
            var cooked = Find("cooked");
            if (!Check(cooked != null && cooked.Detail.Contains("FruitBar"), "it cooked a Fruit Bar (frame " + Frame + ")"))
                yield break;
            kitchen.GetWorldBoundingBox(out var box);
            Check(box.Distance(Character.GetHeadMatrix(true).Translation) <= 5.0, "standing at the kitchen");
            Check(InCargo(Grain) == 0 && InCargo(Fruit) == 0, "from the Grain and the Fruit in the cargo");
            foreach (var w in Walk(() => InCargo(FruitBar) > 0, 1500))
                yield return w;
            Check(InCargo(FruitBar) == 1, "the meal went into the cargo (frame " + Frame + ")");
            Check(Count(FruitBar) == 0 && Count(Grain) == 0 && Count(Fruit) == 0, "carrying nothing back");
            Check(LargestStep < 1.0, "it moved on foot: largest jump between samples " + LargestStep.ToString("0.00") + " m");
            Check(!Has("teleported"), "it was never teleported");
            foreach (var w in Walk(() => false, 300))
                yield return w;
            Check(InCargo(FruitBar) == 1 && !Has("no-ingredients"), "with one meal per crew member in stock it rests");
        }
    }

    /// <summary>
    /// A Cook posted at a working Food Processor: it walks to the processor and queues the Fruit Bar the stock lacks
    /// ("queued"), leaving the ingredients to the processor's conveyors.
    /// </summary>
    public sealed class ChefQueuesAtProcessor : ChefScenario
    {
        private static readonly Vector3I ProcessorCell = new Vector3I(-3, 1, -3);

        public override int MaxFrames => 3000;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_Assembler(), "FoodProcessor", ProcessorCell));
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(8000, 0, 400), "HKB"))
                yield return w;
            if (!Ready)
                yield break;
            var processor = BlockAt(ProcessorCell) as MyAssembler;
            if (!Check(processor != null && processor.IsWorking, "the station has a working Food Processor"))
                yield break;
            StockPantry();

            AssignChef(processor.EntityId, 0);
            foreach (var w in Walk(() => Has("queued"), 2000))
                yield return w;
            Log("reports: " + Reports() + "; queue: " + string.Join(", ", processor.Queue.Select(q => q.Blueprint.Id.SubtypeName + " x" + q.Amount)));
            var queued = Find("queued");
            if (!Check(queued != null && queued.Detail.Contains("FruitBar x1"), "it queued one Fruit Bar (frame " + Frame + ")"))
                yield break;
            Check(processor.Queue.Any(q => q.Blueprint.Results.Any(r => r.Id == FruitBar)), "the processor's queue has it");
            Check(!Has("cooked"), "and didn't cook by hand");
            Check(InCargo(Grain) == 1 && InCargo(Fruit) == 1, "leaving the ingredients in the cargo");
            int queuedRuns = processor.Queue.Sum(q => (int)q.Amount);
            foreach (var w in Walk(() => false, 900))
                yield return w;
            Check(processor.Queue.Sum(q => (int)q.Amount) <= queuedRuns && Events.Count(e => e.EventName == "queued") == 1, "the queued meal counts toward the stock: nothing more is queued");
        }
    }

    /// <summary>
    /// A Cook posted at the button panel with no quartermaster about, no stock to keep and two Chilis in the cargo,
    /// and a hungry guard (food 20%, nothing to eat) idling nearby: the chef fetches the guard's kit of two meals and
    /// hands them over from beside it ("supplied").
    /// </summary>
    public sealed class ChefHandsOutMeal : SurvivalScenario
    {
        private static readonly MyDefinitionId Chili = new MyDefinitionId(typeof(MyObjectBuilder_ConsumableItem), "MealPack_Chili");

        public override int MaxFrames => 5000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(8000, 0, 800), "HKC"))
                yield return w;
            if (!Ready)
                yield break;
            World(1f, true);
            long guardCharacter = SpawnCrew(new Vector3I(-2, 1, 0), "Scenario Guard", "HKC");
            yield return 2;
            long guard = IdentityOf(guardCharacter);
            var body = MyEntities.GetEntityById(guardCharacter) as MyCharacter;
            if (!Check(guard != 0 && body != null, "a hungry guard spawned"))
                yield break;
            KeepStandIn(guard);
            var inventory = body.GetInventory();
            foreach (var item in inventory.GetItems().ToList())
            {
                if (item.Content is MyObjectBuilder_ConsumableItem)
                    inventory.RemoveItemsOfType(item.Amount, item.Content.GetId());
            }

            MyEntityStat food = null;
            if (!Check(body.StatComp != null && body.StatComp.TryGetStat(FoodStat, out food), "its suit has hunger"))
                yield break;
            food.Value = 0.2f * food.MaxValue;
            Station.Cargo.GetInventory(0).AddItems(2, Item(Chili.SubtypeName));

            Events.Clear();
            var a = new Assignment
            {
                IdentityId = Identity, CrewId = "scenario", Role = CrewRole.Chef, GridId = Station.Grid.EntityId, Activity = "Duty",
                PostId = Station.Panel.EntityId, BedId = Station.Bed.EntityId, MealsPerCrew = 0,
                Kit = new KitSettings { Meals = 0, Medkits = 0, OxygenBottles = 0, HydrogenBottles = 0, Powerkits = 0, RadiationKits = 0, Extras = 0 },
            };
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));
            foreach (var w in Walk(() => Has("supplied"), 4000))
                yield return w;
            Log("reports: " + Reports() + "; guard food " + (food.Value / food.MaxValue).ToString("P0"));
            var supplied = Find("supplied");
            if (!Check(supplied != null && supplied.Detail.Contains("MealPack_Chili") && supplied.Detail.Contains("Scenario Guard"),
                "the chef handed the guard a Chili (" + (supplied?.Detail ?? "nothing") + ", frame " + Frame + ")"))
                yield break;
            Check(Vector3D.Distance(Character.PositionComp.GetPosition(), body.PositionComp.GetPosition()) <= 2.5, "from beside it");
            int handed = (int)body.GetInventory().GetItemAmount(Chili);
            Check(supplied.Detail.Contains("x2") && (int)Station.Cargo.GetInventory(0).GetItemAmount(Chili) == 0,
                "a crew member's kit of two meals, from the cargo (the guard holds " + handed + ", eating as it goes)");
            Check(Count(Chili) == 0, "keeping none itself");
            Check(!Has("cooked") && !Has("queued"), "with no stock to keep, it cooked nothing");
            Check(!Has("teleported"), "it was never teleported");
            foreach (var w in Walk(() => food.Value / food.MaxValue > 0.3, 1200))
                yield return w;
            Check(food.Value / food.MaxValue > 0.3, "and the guard ate (food " + (food.Value / food.MaxValue).ToString("P0") + ")");
        }
    }
}
