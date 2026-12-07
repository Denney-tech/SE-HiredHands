using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Blocks;
using Sandbox.Game.GameSystems.BankingAndCurrency;
using Sandbox.Game.SessionComponents;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Game.ObjectBuilders.Definitions;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// Phase 15 (user, 2026-12-07): with wages on, a crew member at its post buys for itself, from a station, the medkit
    /// its kit lacks and the base doesn't stock, then the next tier's gear it saves for, then coffee for its breaks,
    /// each delivered into its own pack, the station paid, the cost reported for its balance ("bought-own").
    /// </summary>
    public sealed class CrewBuysOwnKit : StationScenario
    {
        private static readonly MyDefinitionId Medkit = MyDefinitionId.Parse("MyObjectBuilder_ConsumableItem/Medkit");

        private static readonly MyDefinitionId Coffee = MyDefinitionId.Parse("MyObjectBuilder_ConsumableItem/CosmicCoffee");

        private static readonly MyDefinitionId Welder = MyDefinitionId.Parse("MyObjectBuilder_PhysicalGunObject/Welder2Item");

        public override int MaxFrames => 12000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(-8000, 0, 6000), "HWK"))
                yield return w;
            if (!Ready)
                yield break;

            var trader = MySession.Static.Players.CreateNewIdentity("HH Test Trader HWT");
            MyAPIGateway.Session.Factions.CreateFaction(trader.IdentityId, "HWT", "HH Trader HWT", string.Empty, string.Empty, MyFactionTypes.Trader);
            yield return 10;
            var traders = MySession.Static.Factions.TryGetFactionByTag("HWT");
            var player = MySession.Static.Factions.TryGetFactionByTag("HWK");
            if (!Check(traders != null && player != null, "a trader faction and the player's faction exist"))
                yield break;
            MyAPIGateway.Session.Factions.SetReputation(player.FactionId, traders.FactionId, 0);
            MyAPIGateway.Session.Factions.SetReputation(traders.FactionId, player.FactionId, 0);

            var economy = MySession.Static.GetComponent<MySessionComponentEconomy>();
            var station = new MyFactionStation(MyEntityIdentifier.AllocateId(MyEntityIdentifier.ID_OBJECT_TYPE.STATION), "HH Own Shop", Station.Grid.PositionComp.GetPosition() + new Vector3D(1000, 0, 0),
                MyStationTypeEnum.SpaceStation, traders, "HHTest", null);
            int Price(MyDefinitionId id) => System.Math.Max(1, economy.GetMinimumItemPrice(id) * 90 / 100);
            station.StoreItems.Add(new MyStoreItem(1, Medkit, 10, Price(Medkit), ItemTypes.PhysicalItem, StoreItemTypes.Offer));
            station.StoreItems.Add(new MyStoreItem(2, Coffee, 10, Price(Coffee), ItemTypes.PhysicalItem, StoreItemTypes.Offer));
            station.StoreItems.Add(new MyStoreItem(3, Welder, 2, Price(Welder), ItemTypes.PhysicalItem, StoreItemTypes.Offer));
            traders.AddStation(station);

            var pack = Character.GetInventory();
            pack.RemoveItemsOfType((MyFixedPoint)pack.GetItemAmount(Medkit), Medkit);
            pack.RemoveItemsOfType((MyFixedPoint)pack.GetItemAmount(Welder), Welder);
            long traderStart = MyBankingSystem.GetBalance(traders.FactionId);
            var a = Posted(Welder.ToString());
            Events.Clear();
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));

            for (int i = 0; i < 3600 && Bought().Count < 1; i += 30)
                yield return 30;
            if (!Check(Bought().Count >= 1 && Bought()[0].Contains(Medkit.ToString()), "it buys the medkit its kit lacks first (" + Reports() + ")"))
                yield break;
            Check(Count(Medkit) == 1, "the medkit is in its own pack");
            long medkitCharge = long.Parse(Bought()[0].Split('|')[0]);
            Check(medkitCharge > Price(Medkit) && MyBankingSystem.GetBalance(traders.FactionId) == traderStart + medkitCharge, "the station is paid the price and a fee (" + medkitCharge + " SC)");

            for (int i = 0; i < 3600 && Bought().Count < 2; i += 30)
                yield return 30;
            Check(Bought().Count >= 2 && Bought()[1].Contains(Welder.ToString()) && Count(Welder) == 1, "then the next tier's welder it saves for (" + Reports() + ")");

            a = Posted(string.Empty);
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));
            for (int i = 0; i < 3600 && Bought().Count < 3; i += 30)
                yield return 30;
            Check(Bought().Count >= 3 && Bought()[2].Contains(Coffee.ToString()) && Count(Coffee) == 2, "with no gear to save for, two coffees for its breaks (" + Reports() + ")");
            Check(station.StoreItems.First(s => s.Id == 1).Amount == 9 && station.StoreItems.First(s => s.Id == 2).Amount == 8, "the station's stock went down by what it sold");
        }

        private Assignment Posted(string upgrade)
        {
            return new Assignment
            {
                IdentityId = Identity, CrewId = "scenario-wages", Role = CrewRole.Engineer, Tier = 0, GridId = Station.Grid.EntityId, PostId = Station.Cargo.EntityId,
                Kit = new KitSettings { Meals = 0, Medkits = 1, OxygenBottles = 0, HydrogenBottles = 0, Powerkits = 0, RadiationKits = 0, Extras = 0 },
                MealsPerCrew = 0, Wages = true, Balance = 100000, Upgrade = upgrade,

                // A short delay for the test: 5 s and 1 km at 1,000 km a minute.
                DeliveryBaseSeconds = 5, DeliveryKmPerMinute = 1000,
            };
        }

        private List<string> Bought()
        {
            return Events.Where(e => e.IdentityId == Identity && e.EventName == "bought-own").Select(e => e.Detail).ToList();
        }

        private string Reports()
        {
            return string.Join(", ", Events.Where(e => e.EventName != "emoted").Select(e => e.EventName + " " + e.Detail.Replace('\t', ' ')));
        }
    }

    /// <summary>
    /// Phase 15: the payday on the mod's own server. A hired Guard is paid its 150 SC from the faction's account at the
    /// start of a day; with the account empty the next day, the wage is owed; topped up, the owed wage is paid first.
    /// </summary>
    public sealed class WagesPayday : ModHookScenario
    {
        public override int MaxFrames => 3000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpHooked(new Vector3D(-8000, 0, 9000), "HWP"))
                yield return w;
            if (!Hooked)
                yield break;
            var faction = MySession.Static.Factions.TryGetFactionByTag("HWP");
            string id = Hire(CrewRole.Security, "Pay Guard", 0);
            yield return 30;
            if (!Check(id != null && faction != null, "a Guard is hired"))
                yield break;

            MyBankingSystem.ChangeBalance(faction.FactionId, 10000);
            long start = MyBankingSystem.GetBalance(faction.FactionId);
            Mark();
            MyAPIGateway.Utilities.SendModMessage(TestHooks.Channel, TestHooks.NewDay());
            foreach (var w in WaitFor("Payday for HWP", 300))
                yield return w;
            yield return 10;
            Check(Logged("Payday for HWP: paid 150 SC to 1 crew, owed 0 SC."), "the payday pays the Guard's 150 SC");
            Check(MyBankingSystem.GetBalance(faction.FactionId) == start - 150, "from the faction's account (" + (start - MyBankingSystem.GetBalance(faction.FactionId)) + " SC)");

            MyBankingSystem.ChangeBalance(faction.FactionId, -MyBankingSystem.GetBalance(faction.FactionId));
            Mark();
            MyAPIGateway.Utilities.SendModMessage(TestHooks.Channel, TestHooks.NewDay());
            foreach (var w in WaitFor("Payday for HWP", 300))
                yield return w;
            Check(Logged("Payday for HWP: paid 0 SC to 1 crew, owed 150 SC."), "an empty account owes the wage");

            MyBankingSystem.ChangeBalance(faction.FactionId, 1000);
            Mark();
            MyAPIGateway.Utilities.SendModMessage(TestHooks.Channel, TestHooks.NewDay());
            foreach (var w in WaitFor("Payday for HWP", 300))
                yield return w;
            yield return 10;
            Check(Logged("Payday for HWP: paid 300 SC to 1 crew, owed 0 SC."), "topped up, the owed wage and the day's are paid");
            Check(MyBankingSystem.GetBalance(faction.FactionId) == 700, "leaving 700 SC (" + MyBankingSystem.GetBalance(faction.FactionId) + ")");

            Mark();
            Send(new Request { Kind = RequestKind.Ledger });
            foreach (var w in WaitFor("Crew ledger for HWP", 300))
                yield return w;
            Check(GameLogLines("wages: today -300").Count > 0, "/hh ledger shows today's wages (" + LastReply() + ")");
        }
    }
}
