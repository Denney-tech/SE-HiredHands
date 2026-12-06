using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HiredHands.Core;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Definitions;
using Sandbox.Game.AI;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.ModAPI;
using SpaceEngineers.Game.EntityComponents.GameLogic;
using VRage;
using VRage.Game;
using VRage.ObjectBuilders;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// The test station owned by a test player, with a farmer (Phase 13) of its faction posted at a farm plot. The
    /// plots are watered by hand (the station has no irrigation), and the farmer has no personal kit, so what it
    /// carries is its work.
    /// </summary>
    public abstract class FarmerScenario : StationScenario
    {
        protected static readonly MyDefinitionId GrainSeed = MyDefinitionId.Parse("MyObjectBuilder_SeedItem/Grain");

        protected static readonly MyDefinitionId Grain = new MyDefinitionId(typeof(MyObjectBuilder_PhysicalObject), "Grain");

        protected static readonly MyDefinitionId Algae = new MyDefinitionId(typeof(MyObjectBuilder_PhysicalObject), "Algae");

        private static readonly FieldInfo HealthSync = typeof(MyFarmPlotLogic).GetField("m_plantHealthSync", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo GrowthRemaining = typeof(MyFarmPlotLogic).GetField("m_plantGrowthTimeRemainingInFrames", BindingFlags.Instance | BindingFlags.NonPublic);

        protected MyCubeBlock BlockAt(Vector3I cell) => Station.Grid.GetCubeBlock(cell)?.FatBlock;

        protected int InCargo(MyDefinitionId item) => (int)Station.Cargo.GetInventory(0).GetItemAmount(item);

        protected static MyFarmPlotLogic Plot(MyCubeBlock block)
        {
            MyFarmPlotLogic plot = null;
            return block != null && block.Components.TryGet(out plot) ? plot : null;
        }

        /// <summary>Fills the plot's water, as an irrigation system would.</summary>
        protected static void Water(MyCubeBlock block)
        {
            IMyResourceStorageComponent water;
            if (block != null && block.Components.TryGet(out water))
                water.ChangeFilledRatio(1.0, true);
        }

        /// <summary>Keeps the plant at full health: the test station is in open space, whose cold kills a plant in
        /// seconds (a real farm is in an airtight room).</summary>
        protected static void KeepAlive(MyFarmPlotLogic plot)
        {
            var sync = HealthSync.GetValue(plot);
            sync.GetType().GetProperty("Value").SetValue(sync, 100f);
        }

        protected static float Remaining(MyFarmPlotLogic plot) => (float)GrowthRemaining.GetValue(plot);

        protected static void SetRemaining(MyFarmPlotLogic plot, float frames) => GrowthRemaining.SetValue(plot, frames);

        protected static void Add(VRage.Game.ModAPI.IMyInventory inventory, MyDefinitionId item, int amount)
        {
            inventory.AddItems((MyFixedPoint)amount, (MyObjectBuilder_PhysicalObject)MyObjectBuilderSerializer.CreateNewObject(item));
        }

        /// <summary>Posts the farmer at <paramref name="postId"/> with its tier's defaults and no kit.</summary>
        protected void AssignFarmer(long postId, int tier)
        {
            Events.Clear();
            var t = Settings.Defaults().Role(CrewRole.Farmer).Tiers[tier];
            var a = new Assignment
            {
                IdentityId = Identity, CrewId = "scenario", Role = CrewRole.Farmer, Tier = tier, GridId = Station.Grid.EntityId, Activity = "Duty",
                PostId = postId, BedId = Station.Bed.EntityId, Plots = t.Plots, GrowthPercent = t.GrowthPercent, BonusYield = t.BonusYield, Plans = t.Plans,
                ForageMultiplier = t.ForageMultiplier,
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
    /// A Farmer posted at a plot with a grown Grain plant, two Grain seeds in the cargo and a half-full algae farm: it
    /// harvests the Grain with its +1 ("harvested"), empties the algae farm, stores both ("hauled") and replants the plot
    /// with a seed it fetches from the cargo.
    /// </summary>
    public sealed class FarmerHarvestsAndReplants : FarmerScenario
    {
        private static readonly Vector3I PlotCell = new Vector3I(-3, 1, -3);

        private static readonly Vector3I AlgaeCell = new Vector3I(-3, 1, 3);

        public override int MaxFrames => 7000;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_FunctionalBlock(), "LargeBlockFarmPlot", PlotCell));
            blocks.Add(TestStation.Place(new MyObjectBuilder_FunctionalBlock(), "LargeBlockAlgaeFarm", AlgaeCell));
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(8000, 0, 1200), "HGA"))
                yield return w;
            if (!Ready)
                yield break;
            var block = BlockAt(PlotCell);
            var plot = Plot(block);
            var algae = BlockAt(AlgaeCell);
            if (!Check(plot != null && ((MyFunctionalBlock)block).IsWorking, "the station has a working farm plot") || !Check(algae?.GetInventory(0) != null, "and an algae farm"))
                yield break;
            Water(block);
            Check(plot.PlantSeed(GrainSeed), "Grain was planted by hand");
            SetRemaining(plot, 1);
            for (int i = 0; i < 300 && !plot.IsPlantFullyGrown; i += 20)
            {
                Water(block);
                yield return 20;
            }

            if (!Check(plot.IsPlantFullyGrown && plot.IsAlive, "and grew in one step (" + plot.OutputItemAmount + " Grain on it)"))
                yield break;
            int onPlant = plot.OutputItemAmount;
            Add(Station.Cargo.GetInventory(0), GrainSeed, 2);
            var algaeInventory = algae.GetInventory(0);
            int algaeFits = (int)algaeInventory.ComputeAmountThatFits(Algae);
            Add(algaeInventory, Algae, System.Math.Max(1, algaeFits));
            Log("algae farm holds " + (int)algaeInventory.GetItemAmount(Algae) + " Algae, " + ((double)algaeInventory.CurrentVolume / (double)algaeInventory.MaxVolume).ToString("P0") + " full");

            AssignFarmer(block.EntityId, 0);
            foreach (var w in Walk(() => Has("harvested"), 3000))
                yield return w;
            var harvested = Find("harvested");
            Log("reports: " + Reports());
            if (!Check(harvested != null && harvested.Detail.Contains("Grain x" + (onPlant + 1)), "it harvested the " + onPlant + " Grain with its +1 (" + (harvested?.Detail ?? "nothing") + ", frame " + Frame + ")"))
                yield break;
            for (int i = 0; i < 3000 && !(plot.IsPlantPlanted && InCargo(Grain) > 0 && algaeInventory.GetItemAmount(Algae) == 0); i += 30)
            {
                Water(block);
                yield return 30;
            }

            Log("reports: " + Reports() + "; cargo " + InCargo(Grain) + " Grain, " + InCargo(Algae) + " Algae, " + InCargo(GrainSeed) + " seeds; carrying " + Count(Grain) + " Grain, " + Count(Algae) + " Algae");
            Check(InCargo(Grain) == onPlant + 1 && Has("hauled"), "it stored the harvest in the cargo");
            Check(algaeInventory.GetItemAmount(Algae) == 0 && InCargo(Algae) > 0, "it emptied the algae farm into the cargo");
            Check(plot.IsPlantPlanted && plot.IsAlive && plot.OutputItem == Grain, "it replanted the plot with Grain");
            Check(InCargo(GrainSeed) + Count(GrainSeed) == 1, "taking one seed for it");
            Check(LargestStep < 1.0, "it moved on foot: largest jump between samples " + LargestStep.ToString("0.00") + " m");
            Check(!Has("no-seeds") && !Has("thirsty-crops"), "with no complaints");
        }
    }

    /// <summary>
    /// An Agronomist posted at a watered plot growing Grain, beside an empty plot, with no seeds anywhere, four Grain in
    /// the cargo and a Food Processor: the Grain grows half as fast again while it is on Duty, and it queues a Grain seed
    /// at the processor for the empty plot, keeping two Grain back for the chef ("queued").
    /// </summary>
    public sealed class AgronomistGrowsAndMakesSeeds : FarmerScenario
    {
        private static readonly Vector3I PlotCell = new Vector3I(-3, 1, -3);

        private static readonly Vector3I EmptyCell = new Vector3I(-3, 1, -1);

        private static readonly Vector3I ProcessorCell = new Vector3I(-3, 1, 3);

        public override int MaxFrames => 5000;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_FunctionalBlock(), "LargeBlockFarmPlot", PlotCell));
            blocks.Add(TestStation.Place(new MyObjectBuilder_FunctionalBlock(), "LargeBlockFarmPlot", EmptyCell));
            blocks.Add(TestStation.Place(new MyObjectBuilder_Assembler(), "FoodProcessor", ProcessorCell));
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(8000, 0, 1600), "HGB"))
                yield return w;
            if (!Ready)
                yield break;
            var block = BlockAt(PlotCell);
            var plot = Plot(block);
            var empty = Plot(BlockAt(EmptyCell));
            var processor = BlockAt(ProcessorCell) as MyAssembler;
            if (!Check(plot != null && empty != null && processor != null && processor.IsWorking, "the station has two farm plots and a working Food Processor"))
                yield break;
            Water(block);
            Water(BlockAt(EmptyCell));
            Check(plot.PlantSeed(GrainSeed), "Grain was planted by hand in one");
            KeepAlive(plot);
            Add(Station.Cargo.GetInventory(0), Grain, 4);

            // The game's pace first, with nobody tending.
            yield return 30;
            float before = Remaining(plot);
            for (int i = 0; i < 600; i += 30)
            {
                Water(block);
                KeepAlive(plot);
                yield return 30;
            }

            float untended = before - Remaining(plot);
            AssignFarmer(block.EntityId, 2);
            yield return 120;
            before = Remaining(plot);
            for (int i = 0; i < 600; i += 30)
            {
                Water(block);
                KeepAlive(plot);
                yield return 30;
            }

            float tended = before - Remaining(plot);
            Log("growth over 600 frames: " + untended.ToString("0") + " untended, " + tended.ToString("0") + " tended");
            Check(untended > 0 && tended >= 1.35f * untended, "the Grain it tends grows about 1.5x as fast (" + (untended > 0 ? (tended / untended).ToString("0.00") : "-") + "x)");

            for (int i = 0; i < 2400 && !Has("queued"); i += 30)
            {
                Water(block);
                KeepAlive(plot);
                yield return 30;
            }

            Log("reports: " + Reports() + "; queue: " + string.Join(", ", processor.Queue.Select(q => q.Blueprint.Id.SubtypeName + " x" + q.Amount)));
            var queued = Find("queued");
            Check(queued != null && queued.Detail.Contains("Grain seeds x1"), "it queued one Grain seed for the empty plot (" + (queued?.Detail ?? "nothing") + ", frame " + Frame + ")");
            Check(processor.Queue.Any(q => q.Blueprint.Results.Any(r => r.Id == GrainSeed)), "the processor's queue has it");
            Check(!Has("no-seeds") && !Has("crops-died"), "and didn't report no seeds, the plant alive");
            for (int i = 0; i < 600; i += 30)
            {
                Water(block);
                KeepAlive(plot);
                yield return 30;
            }

            Check(Events.Count(e => e.EventName == "queued") == 1 && !Has("no-seeds"), "with the seed queued, it waits for it without complaint");
        }
    }

    /// <summary>
    /// A Farmer in the leader's squad on a moon, a wolf 25 m off: on <c>/hh forage</c> aimed there it hunts the wolf with
    /// its pistol, loots the kill with its x2 ("hunted") and, with nothing else to find, says so.
    /// </summary>
    public sealed class FarmerHuntsWolf : FieldScenario
    {
        private static readonly MyDefinitionId Meat = new MyDefinitionId(typeof(MyObjectBuilder_ConsumableItem), "MammalMeatRaw");

        private MyCharacter m_wolf;

        public override void Cleanup()
        {
            base.Cleanup();
            if (m_wolf != null && !m_wolf.MarkedForClose)
                m_wolf.Close();
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOnMoon("HGC", new Vector3D(-5000, 0, 12000), new Vector3D(600000, 0, 0), WorkshopVehicle.LargeRover))
                yield return w;
            if (!Hooked || Ship == null || !Working())
                yield break;
            long leader = Identity;
            var stand = Ground(-8, 0);
            Character.Teleport(MatrixD.CreateWorld(stand + (Sky * 0.5), Vector3D.Normalize(Vector3D.Reject(Ship.Cockpit.WorldMatrix.Forward, Sky)), Sky));
            string farmer = Hire(CrewRole.Farmer, "Fay Farmer", 0);
            if (!Check(farmer != null, "a Farmer was hired"))
                yield break;
            for (int i = 0; i < 900 && Crew("Fay Farmer") == null; i += 60)
            {
                SendAs(leader, new Request { Kind = RequestKind.JoinSquad, CrewId = farmer });
                yield return 60;
            }

            var fay = Crew("Fay Farmer");
            if (!Check(fay != null, "she appeared near the leader"))
                yield break;
            Check(fay.EquippedTool != null || fay.GetInventory().GetItemAmount(MyDefinitionId.Parse("MyObjectBuilder_PhysicalGunObject/SemiAutoPistolItem")) > 0, "carrying her pistol");

            var den = Ground(-25, 15);
            var wolfBot = MyDefinitionManager.Static.GetBotDefinition(new MyDefinitionId(typeof(VRage.Game.ObjectBuilders.AI.Bot.MyObjectBuilder_AnimalBot), "Wolf")) as MyAgentDefinition;
            if (!Check(wolfBot != null, "the game has the wolf"))
                yield break;
            MyAIComponent.Static.SpawnNewBot(wolfBot, den + (Sky * 0.5), false);
            for (int i = 0; i < 300 && m_wolf == null; i += 10)
            {
                yield return 10;
                var sphere = new BoundingSphereD(den, 30);
                m_wolf = MyEntities.GetEntitiesInSphere(ref sphere).OfType<MyCharacter>().FirstOrDefault(c => c.Definition.Id.SubtypeName == "Space_Wolf");
            }

            if (!Check(m_wolf != null, "a wolf spawned 25 m off"))
                yield break;
            int loot = (int)m_wolf.GetInventory().GetItemAmount(Meat);
            Log("the wolf carries " + loot + " raw meat");

            Mark();
            SendAs(leader, new Request { Kind = RequestKind.SquadOrder, Order = SquadOrder.Forage, Flag = true, X = den.X, Y = den.Y, Z = den.Z });
            yield return 10;
            Check(LastReply().Contains("Squad (1): hunting and gathering"), "Forage is taken (" + LastReply() + ")");
            var told = Told(IdentityOf(fay.EntityId));
            Check(told != null && told.Order == SquadOrder.Forage && told.ForageMultiplier == 2 && told.WorkRadius == 100, "she was told: forage, x2, within 100 m");
            for (int i = 0; i < 4800 && !EventsOf(Crew("Fay Farmer")).Any(e => e.EventName == "hunted"); i += 60)
            {
                yield return 60;
                if (i % 600 == 0)
                    LogWhere("Fay Farmer", m_wolf.PositionComp.GetPosition());
            }

            Log("Fay's events: " + string.Join(", ", EventsOf(Crew("Fay Farmer")).Select(e => e.EventName + (string.IsNullOrEmpty(e.Detail) ? string.Empty : " (" + e.Detail + ")"))));
            Check(m_wolf.IsDead, "the wolf is dead");
            var hunted = EventsOf(Crew("Fay Farmer")).FirstOrDefault(e => e.EventName == "hunted");
            Check(hunted != null && hunted.Detail == "wolf", "she looted the wolf (\"hunted\")");
            for (int i = 0; i < 600 && Carried(Crew("Fay Farmer"), Meat) + InRover(Meat) < 2 * loot; i += 60)
                yield return 60;
            int meat = Carried(Crew("Fay Farmer"), Meat) + InRover(Meat);
            Check(loot > 0 && meat == 2 * loot, "taking twice the wolf's " + loot + " raw meat (" + meat + ")");
            Check(m_wolf.GetInventory().GetItemAmount(Meat) == 0, "the body is empty");
        }
    }
}
