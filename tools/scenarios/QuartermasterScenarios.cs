using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using Sandbox.ModAPI;
using VRage.Game;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// The test station owned by a test player, a quartermaster of its faction posted at the button panel, and blocks
    /// with nothing in them that no conveyor reaches (the station's floor is armour). The scenario stocks the cargo.
    /// </summary>
    public abstract class QuartermasterScenario : StationScenario
    {
        protected static readonly MyDefinitionId Ammo = new MyDefinitionId(typeof(MyObjectBuilder_AmmoMagazine), "NATO_25x184mm");

        protected static readonly MyDefinitionId Uranium = new MyDefinitionId(typeof(MyObjectBuilder_Ingot), "Uranium");

        protected static readonly MyDefinitionId Ice = new MyDefinitionId(typeof(MyObjectBuilder_Ore), "Ice");

        protected MyCubeBlock BlockAt(Vector3I cell) => Station.Grid.GetCubeBlock(cell)?.FatBlock;

        protected static double Fill(MyCubeBlock block)
        {
            var inventory = block.GetInventory(0);
            return (double)inventory.CurrentVolume / (double)inventory.MaxVolume;
        }

        protected static int Amount(MyCubeBlock block, MyDefinitionId item)
        {
            return (int)block.GetInventory(0).GetItemAmount(item);
        }

        protected void Stock(MyObjectBuilder_PhysicalObject item, int amount)
        {
            Station.Cargo.GetInventory(0).AddItems(amount, item);
        }

        protected string Reports()
        {
            return string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail.Replace('\t', ' ')));
        }

        protected static int Supplied(PluginMessage e)
        {
            // "NATO_25x184mm x12 to Gatling Turret"
            int x = e.Detail.IndexOf(" x");
            int to = e.Detail.IndexOf(" to ");
            int n;
            return x >= 0 && to > x && int.TryParse(e.Detail.Substring(x + 2, to - x - 2), out n) ? n : 0;
        }
    }

    /// <summary>
    /// An empty Gatling turret with its conveyor off: the quartermaster fetches boxes from the cargo, walks them to the
    /// turret and fills it to the definition's InventoryFillFactorMax, taking from the cargo only what it put in.
    /// </summary>
    public sealed class QuartermasterStocksTurret : QuartermasterScenario
    {
        private static readonly Vector3I TurretCell = new Vector3I(2, 1, -2);

        public override int MaxFrames => 5000;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_LargeGatlingTurret { UseConveyorSystem = false }, string.Empty, TurretCell));
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 0), "HQA"))
                yield return w;
            if (!Ready)
                yield break;
            var turret = BlockAt(TurretCell);
            var definition = turret?.BlockDefinition as MyLargeTurretBaseDefinition;
            if (!Check(turret != null && definition != null && Amount(turret, Ammo) == 0, "the station has an empty Gatling turret"))
                yield break;
            Stock(new MyObjectBuilder_AmmoMagazine { SubtypeName = Ammo.SubtypeName }, 40);

            Assign("Duty", CrewRole.Quartermaster);
            foreach (var w in Walk(() => Has("supplied"), 4000))
                yield return w;
            Log("reports: " + Reports() + "; turret fill " + Fill(turret).ToString("P0") + " (target " + definition.InventoryFillFactorMax.ToString("P0") + ")");
            var supplied = Find("supplied");
            if (!Check(supplied != null && supplied.Detail.Contains(Ammo.SubtypeName), "it supplied the turret with its ammo (frame " + Frame + ")"))
                yield break;
            Check(Find("fetched")?.Detail.Contains("from") == true, "after fetching it from the cargo");
            int inTurret = Amount(turret, Ammo);
            Check(inTurret == Supplied(supplied) && CargoCount(Ammo) == 40 - inTurret, "the cargo lost exactly what the turret got (" + inTurret + ")");
            double box = MyDefinitionManager.Static.GetPhysicalItemDefinition(Ammo).Volume / (double)turret.GetInventory(0).MaxVolume;
            Check(Fill(turret) >= definition.InventoryFillFactorMax - 1e-6 && Fill(turret) < definition.InventoryFillFactorMax + box,
                "filled to the turret's refill target, " + Fill(turret).ToString("P0"));
            Check(Count(Ammo) == 0, "carrying nothing back");
            Check(LargestStep < 1.0, "it moved on foot: largest jump between samples " + LargestStep.ToString("0.00") + " m");
            Check(!Has("teleported"), "it was never teleported");
        }
    }

    /// <summary>
    /// A Supply Officer (two jobs a trip) with an empty small reactor and an empty O2/H2 generator, both with their
    /// conveyors on: it waits 10 s, then takes uranium and ice in one trip, stocks the reactor first (its priority),
    /// with 60 minutes of full-power fuel, then the generator.
    /// </summary>
    public sealed class QuartermasterStocksPowerAndGas : QuartermasterScenario
    {
        private static readonly Vector3I ReactorCell = new Vector3I(2, 1, -2);

        private static readonly Vector3I GeneratorCell = new Vector3I(-2, 1, 3);

        public override int MaxFrames => 6000;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_Reactor(), "LargeBlockSmallGenerator", ReactorCell));
            blocks.Add(TestStation.Place(new MyObjectBuilder_OxygenGenerator(), string.Empty, GeneratorCell));
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 400), "HQB"))
                yield return w;
            if (!Ready)
                yield break;
            var reactor = BlockAt(ReactorCell);
            var generator = BlockAt(GeneratorCell);
            if (!Check(reactor is Sandbox.ModAPI.IMyReactor && generator is Sandbox.ModAPI.IMyGasGenerator, "the station has a reactor and an O2/H2 generator"))
                yield break;
            Stock(new MyObjectBuilder_Ingot { SubtypeName = Uranium.SubtypeName }, 200);
            Stock(new MyObjectBuilder_Ore { SubtypeName = Ice.SubtypeName }, 8000);

            Assign("Duty", CrewRole.Quartermaster, tier: 1);
            int start = Frame;
            foreach (var w in Walk(() => Has("fetched"), 500))
                yield return w;
            Check(!Has("fetched"), "with their conveyors on, it leaves them 10 s first (nothing fetched by frame " + (Frame - start) + ")");
            foreach (var w in Walk(() => Events.Count(e => e.EventName == "supplied") >= 2, 4500))
                yield return w;
            Log("reports: " + Reports());
            var fetched = Find("fetched");
            Check(fetched != null && fetched.Detail.Contains(Uranium.SubtypeName) && fetched.Detail.Contains(Ice.SubtypeName),
                "one trip took uranium and ice (" + (fetched?.Detail ?? "nothing") + ")");
            var supplied = Events.Where(e => e.EventName == "supplied").ToList();
            if (!Check(supplied.Count >= 2, "it supplied both (frame " + Frame + ")"))
                yield break;
            Check(supplied[0].Detail.Contains(Uranium.SubtypeName) && supplied[1].Detail.Contains(Ice.SubtypeName), "the reactor first, then the generator");

            var definition = (MyReactorDefinition)reactor.BlockDefinition;
            double perMinute = definition.FuelInfos[0].ConsumptionPerSecond_Items * 60;
            int expected = SupplyRules.ReactorUnits(0, perMinute);
            // It burns some at once, so compare what it was given.
            Check(Supplied(supplied[0]) == expected && Amount(reactor, Uranium) >= expected - 1,
                "the reactor got 60 minutes of full power: " + Supplied(supplied[0]) + " of " + expected + " uranium");
            Check(Amount(generator, Ice) > 0 && Amount(generator, Ice) == Supplied(supplied[1]), "the generator got the ice it carried (" + Amount(generator, Ice) + ")");
            Check(!Has("teleported"), "it was never teleported");
        }
    }

    /// <summary>
    /// An empty turret and no ammo anywhere: the quartermaster queues the ammo at the assembler that builds it (not
    /// the basic assembler, which can't), then reports "out-of-supplies" once.
    /// </summary>
    public sealed class QuartermasterQueuesAmmo : QuartermasterScenario
    {
        private static readonly Vector3I TurretCell = new Vector3I(2, 1, -2);

        private static readonly Vector3I AssemblerCell = new Vector3I(-3, 1, -4);

        public override int MaxFrames => 4000;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_LargeGatlingTurret { UseConveyorSystem = false }, string.Empty, TurretCell));
            blocks.Add(TestStation.Place(new MyObjectBuilder_Assembler(), "LargeAssembler", AssemblerCell));
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 800), "HQC"))
                yield return w;
            if (!Ready)
                yield break;
            var assembler = BlockAt(AssemblerCell) as Sandbox.ModAPI.IMyAssembler;
            if (!Check(BlockAt(TurretCell) != null && assembler != null, "the station has an empty turret and an assembler"))
                yield break;

            Assign("Duty", CrewRole.Quartermaster);
            foreach (var w in Walk(() => Has("out-of-supplies"), 3000))
                yield return w;
            Log("reports: " + Reports());
            var queued = Find("queued");
            Check(queued != null && queued.Detail.Contains(Ammo.SubtypeName) && queued.Detail.Contains(assembler.DisplayNameText),
                "it queued the ammo at the assembler that builds it (" + (queued?.Detail ?? "nothing") + ")");
            Check(Station.Assembler.IsQueueEmpty, "and nothing at the basic assembler");
            Check(Has("out-of-supplies"), "then reported out-of-supplies (frame " + Frame + ")");
            yield return 300;
            Check(Events.Count(e => e.EventName == "queued") == 1 && Events.Count(e => e.EventName == "out-of-supplies") == 1, "once each");
        }
    }

    /// <summary>
    /// A Security crew member down to one magazine for its rifle (which it loads): the quartermaster brings it up to
    /// five from the cargo, from within 2 m. With three left it needs nothing, until a supply request (/hh supply) tops it up.
    /// </summary>
    public sealed class QuartermasterArmsCrew : QuartermasterScenario
    {
        public override int MaxFrames => 6000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 1200), "HQD"))
                yield return w;
            if (!Ready)
                yield break;
            long guardCharacter = SpawnCrew(new Vector3I(-2, 1, 0), "Scenario Guard", "HQD");
            yield return 2;
            long guard = IdentityOf(guardCharacter);
            var body = MyEntities.GetEntityById(guardCharacter) as Sandbox.Game.Entities.Character.MyCharacter;
            if (!Check(guard != 0 && body != null, "a second crew member spawned"))
                yield break;

            // Its rifle's magazines, cut down to one; ten of them in the cargo.
            var inventory = body.GetInventory();
            MyDefinitionId magazine = default(MyDefinitionId);
            foreach (var item in inventory.GetItems())
            {
                var weaponItem = MyDefinitionManager.Static.GetPhysicalItemDefinition(item.Content.GetId()) as MyWeaponItemDefinition;
                MyWeaponDefinition weapon;
                if (weaponItem != null && MyDefinitionManager.Static.TryGetWeaponDefinition(weaponItem.WeaponDefinitionId, out weapon) && weapon.HasAmmoMagazines())
                {
                    magazine = weapon.AmmoMagazinesId.OrderByDescending(m => (int)inventory.GetItemAmount(m)).First();
                    break;
                }
            }

            if (!Check(magazine.TypeId == typeof(MyObjectBuilder_AmmoMagazine), "it carries a gun (" + magazine.SubtypeName + ")"))
                yield break;
            int carried = (int)inventory.GetItemAmount(magazine);
            if (carried > 1)
                inventory.RemoveItemsOfType(carried - 1, magazine);
            Stock(new MyObjectBuilder_AmmoMagazine { SubtypeName = magazine.SubtypeName }, 10);
            AssignCrew(guard, "Duty", CrewRole.Security, Station.Panel.EntityId);

            Assign("Duty", CrewRole.Quartermaster);
            foreach (var w in Walk(() => Has("supplied"), 3500))
                yield return w;
            Log("reports: " + Reports());
            var supplied = Find("supplied");
            // The guard loads its last magazine into its rifle when it equips it, so its inventory may hold none.
            if (!Check(supplied != null && supplied.Detail.Contains(magazine.SubtypeName) && Supplied(supplied) >= 4,
                "it brought the guard magazines (" + (supplied?.Detail ?? "nothing") + ", frame " + Frame + ")"))
                yield break;
            Check((int)inventory.GetItemAmount(magazine) == 5 && CargoCount(magazine) == 10 - Supplied(supplied), "the guard has five, the cargo the rest");
            Check(Vector3D.Distance(Character.PositionComp.GetPosition(), body.PositionComp.GetPosition()) <= 2.5, "handed over from beside it");

            inventory.RemoveItemsOfType(2, magazine);
            Events.Clear();
            yield return 300;
            Check(!Has("supplied"), "with three left, it needs nothing");
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.SupplyRequest(guard));
            foreach (var w in Walk(() => Has("supplied"), 2000))
                yield return w;
            Log("reports: " + Reports());
            Check(Find("supplied")?.Detail.Contains(magazine.SubtypeName + " x2") == true && (int)inventory.GetItemAmount(magazine) == 5,
                "asked, it tops it up to five again (frame " + Frame + ")");
            Check(!Has("teleported"), "it was never teleported");
        }
    }
}
