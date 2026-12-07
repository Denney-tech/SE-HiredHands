using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Contracts;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Blocks;
using Sandbox.Game.GameSystems.BankingAndCurrency;
using Sandbox.Game.SessionComponents;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Contracts;
using VRage;
using VRage.Game;
using VRage.Game.ObjectBuilders.Definitions;
using VRage.ObjectBuilders;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// A Broker (tier 2) in its leader's squad on an NPC trade station (Phase 14): the test station is made a trader
    /// faction's station in code, with a Medkit and Steel Plate offer under cost and a Gold Ingot order over cost. With
    /// buying on Auto it tells the deals ("deal-tip"), buys the two Medkits the squad's kits lack and its wish list's
    /// Steel Plates within the cap, at its 10% haggled price, from the faction's account ("bought"); with selling on Ask
    /// it proposes the Gold above its reserve, as much as one deal's cap allows ("deal-offer"), and sells it when the leader
    /// says yes ("sold").
    /// </summary>
    public sealed class BrokerTradesAtStation : StationScenario
    {
        private static readonly MyDefinitionId Medkit = MyDefinitionId.Parse("MyObjectBuilder_ConsumableItem/Medkit");

        private static readonly MyDefinitionId SteelPlate = MyDefinitionId.Parse("MyObjectBuilder_Component/SteelPlate");

        private static readonly MyDefinitionId Gold = MyDefinitionId.Parse("MyObjectBuilder_Ingot/Gold");

        public override int MaxFrames => 9000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(8000, 0, 2000), "HBA"))
                yield return w;
            if (!Ready)
                yield break;

            var trader = MySession.Static.Players.CreateNewIdentity("HH Test Trader HBT");
            MyAPIGateway.Session.Factions.CreateFaction(trader.IdentityId, "HBT", "HH Trader HBT", string.Empty, string.Empty, MyFactionTypes.Trader);
            yield return 10;
            var traders = MySession.Static.Factions.TryGetFactionByTag("HBT");
            var player = MySession.Static.Factions.TryGetFactionByTag("HBA");
            if (!Check(traders != null && player != null, "a trader faction and the player's faction exist"))
                yield break;
            MyBankingSystem.ChangeBalance(traders.FactionId, 1000000);
            MyBankingSystem.ChangeBalance(player.FactionId, 100000);
            long startBalance = MyBankingSystem.GetBalance(player.FactionId);
            if (!Check(startBalance >= 100000 && MyBankingSystem.GetBalance(traders.FactionId) >= 1000000, "both have accounts with credits (" + startBalance + ")"))
                yield break;

            var economy = MySession.Static.GetComponent<MySessionComponentEconomy>();
            int medkitCost = economy.GetMinimumItemPrice(Medkit);
            int plateCost = economy.GetMinimumItemPrice(SteelPlate);
            int goldCost = economy.GetMinimumItemPrice(Gold);
            if (!Check(medkitCost > 10 && plateCost > 10 && goldCost > 10, "the economy prices the items (Medkit " + medkitCost + ", Steel Plate " + plateCost + ", Gold " + goldCost + ")"))
                yield break;
            var station = new MyFactionStation(MyEntityIdentifier.AllocateId(MyEntityIdentifier.ID_OBJECT_TYPE.STATION), "HH Test Tradepost", Station.Grid.PositionComp.GetPosition(),
                MyStationTypeEnum.SpaceStation, traders, "HHTest", null);
            station.StationEntityId = Station.Grid.EntityId;
            int medkitPrice = medkitCost * 90 / 100;
            int platePrice = plateCost * 90 / 100;
            int goldPrice = goldCost * 105 / 100;
            station.StoreItems.Add(new MyStoreItem(1, Medkit, 20, medkitPrice, ItemTypes.PhysicalItem, StoreItemTypes.Offer));
            station.StoreItems.Add(new MyStoreItem(2, SteelPlate, 500, platePrice, ItemTypes.PhysicalItem, StoreItemTypes.Offer));
            station.StoreItems.Add(new MyStoreItem(3, Gold, 100, goldPrice, ItemTypes.PhysicalItem, StoreItemTypes.Order));
            traders.AddStation(station);
            Give((MyObjectBuilder_PhysicalObject)MyObjectBuilderSerializer.CreateNewObject(Gold), 50);

            var tier = Settings.Defaults().Role(CrewRole.Broker).Tiers[1];
            var authority = new BrokerAuthority { Cap = 20 * plateCost };
            authority.Set(TradeCategory.Buying, AuthorityLevel.Auto);
            authority.Set(TradeCategory.Selling, AuthorityLevel.Ask);
            Events.Clear();
            var a = new Assignment
            {
                IdentityId = Identity, CrewId = "scenario", Role = CrewRole.Broker, Tier = 1, LeaderIdentityId = Founder.IdentityId, Order = SquadOrder.Hold,
                HoldX = Character.PositionComp.GetPosition().X, HoldY = Character.PositionComp.GetPosition().Y, HoldZ = Character.PositionComp.GetPosition().Z,
                Authority = authority.Encode(), Wants = TradeLists.EncodeWants(new Dictionary<string, int> { { SteelPlate.ToString(), 0 } }),
                Sells = TradeLists.EncodeSells(new Dictionary<string, int> { { Gold.ToString(), 10 } }),
                HagglePercent = tier.HagglePercent, ContractBonusPercent = tier.ContractBonusPercent, StationsCompared = tier.StationsCompared,
                Kit = new KitSettings { Meals = 0, Medkits = 1, OxygenBottles = 0, HydrogenBottles = 0, Powerkits = 0, RadiationKits = 0, Extras = 0 },
            };
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));

            for (int i = 0; i < 3000 && !Has(Brokerage.ProposeEvent); i += 60)
                yield return 60;
            Log("reports: " + Reports());
            Check(Has(Brokerage.TipEvent), "it tells the leader the deals here");
            long medkitUnit = Brokerage.Haggled(medkitPrice, tier.HagglePercent, true);
            long plateUnit = Brokerage.Haggled(platePrice, tier.HagglePercent, true);
            Check(Count(Medkit) == 2, "it bought the two Medkits the squad's kits lack (" + Count(Medkit) + ")");
            int platesBought = Count(SteelPlate);
            Check(platesBought > 0 && platesBought * plateUnit <= authority.Cap, "and Steel Plates for its wish list within the cap (" + platesBought + " at " + plateUnit + ")");
            long spent = (2 * medkitUnit) + (platesBought * plateUnit);
            Check(MyBankingSystem.GetBalance(player.FactionId) == startBalance - spent, "the faction paid the haggled prices (" + spent + " SC)");
            Check(station.StoreItems.First(s => s.Id == 1).Amount == 18, "the store's Medkit stock went down");
            if (!Check(Has(Brokerage.ProposeEvent), "with selling on Ask it proposes a sale"))
                yield break;
            Check(Count(Gold) == 50, "and sells nothing before the answer");

            long beforeSale = MyBankingSystem.GetBalance(player.FactionId);
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.DealAnswer(Identity, true));
            for (int i = 0; i < 300 && !Has(Brokerage.SoldEvent); i += 30)
                yield return 30;
            long goldUnit = Brokerage.Haggled(goldPrice, tier.HagglePercent, false);
            // Above its reserve of 10 it holds 40, but one deal stays within the cap.
            int sold = (int)System.Math.Min(40, authority.Cap / goldUnit);
            Check(Has(Brokerage.SoldEvent) && Count(Gold) == 50 - sold, "when the leader says yes it sells what the cap allows of the 40 above its reserve (" + sold + ")");
            Check(MyBankingSystem.GetBalance(player.FactionId) == beforeSale + (sold * goldUnit), "the faction got the haggled price (" + (sold * goldUnit) + " SC)");
            Log("reports: " + Reports());
        }

        private string Reports()
        {
            return string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail.Replace('\t', ' ')));
        }
    }

    /// <summary>
    /// A posted Broker orders for its base (Phase 14 home duties): a trader faction's station 50 km away offers Steel Plates
    /// and Medkits under cost. With buying on Auto and a wish list keeping 30 Steel Plates, it orders them ("ordered"):
    /// the station's stock is held at once and nothing is paid; after the delay they appear in the base's cargo and the
    /// faction pays the haggled price and the delivery fee ("delivered"), and it orders no more. With buying on Ask and 5
    /// Medkits wished for, it proposes the order ("deal-offer"), and orders and receives them after a yes.
    /// </summary>
    public sealed class BrokerOrdersForBase : StationScenario
    {
        private static readonly MyDefinitionId Medkit = MyDefinitionId.Parse("MyObjectBuilder_ConsumableItem/Medkit");

        private static readonly MyDefinitionId SteelPlate = MyDefinitionId.Parse("MyObjectBuilder_Component/SteelPlate");

        public override int MaxFrames => 9000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(-8000, 0, 2000), "HBO"))
                yield return w;
            if (!Ready)
                yield break;

            var trader = MySession.Static.Players.CreateNewIdentity("HH Test Trader HBR");
            MyAPIGateway.Session.Factions.CreateFaction(trader.IdentityId, "HBR", "HH Trader HBR", string.Empty, string.Empty, MyFactionTypes.Trader);
            yield return 10;
            var traders = MySession.Static.Factions.TryGetFactionByTag("HBR");
            var player = MySession.Static.Factions.TryGetFactionByTag("HBO");
            if (!Check(traders != null && player != null, "a trader faction and the player's faction exist"))
                yield break;
            MyAPIGateway.Session.Factions.SetReputation(player.FactionId, traders.FactionId, 0);
            MyAPIGateway.Session.Factions.SetReputation(traders.FactionId, player.FactionId, 0);
            if (!Check(!MySession.Static.Factions.AreFactionsEnemies(player.FactionId, traders.FactionId), "the trader isn't hostile to the player's faction"))
                yield break;
            MyBankingSystem.ChangeBalance(traders.FactionId, 1000000);
            MyBankingSystem.ChangeBalance(player.FactionId, 100000);

            var economy = MySession.Static.GetComponent<MySessionComponentEconomy>();
            int plateCost = economy.GetMinimumItemPrice(SteelPlate);
            int medkitCost = economy.GetMinimumItemPrice(Medkit);
            var at = Station.Grid.PositionComp.GetPosition();
            var station = new MyFactionStation(MyEntityIdentifier.AllocateId(MyEntityIdentifier.ID_OBJECT_TYPE.STATION), "HH Far Tradepost", at + new Vector3D(50000, 0, 0),
                MyStationTypeEnum.SpaceStation, traders, "HHTest", null);
            int platePrice = plateCost * 90 / 100;
            int medkitPrice = medkitCost * 90 / 100;
            station.StoreItems.Add(new MyStoreItem(1, SteelPlate, 500, platePrice, ItemTypes.PhysicalItem, StoreItemTypes.Offer));
            station.StoreItems.Add(new MyStoreItem(2, Medkit, 20, medkitPrice, ItemTypes.PhysicalItem, StoreItemTypes.Offer));
            traders.AddStation(station);

            var tier = Settings.Defaults().Role(CrewRole.Broker).Tiers[1];
            var authority = new BrokerAuthority { Cap = 100000 };
            authority.Set(TradeCategory.Buying, AuthorityLevel.Auto);
            var a = Posted(authority, new Dictionary<string, int> { { SteelPlate.ToString(), 30 } }, tier);
            long start = MyBankingSystem.GetBalance(player.FactionId);
            Events.Clear();
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));

            for (int i = 0; i < 1200 && !Has(Procurement.OrderedEvent); i += 30)
                yield return 30;
            if (!Check(Has(Procurement.OrderedEvent), "it orders the wish list's Steel Plates (" + Reports() + ")"))
                yield break;
            Check(station.StoreItems.First(s => s.Id == 1).Amount == 470, "the station holds 30 for it at once");
            Check(MyBankingSystem.GetBalance(player.FactionId) == start && CargoCount(SteelPlate) == 0, "nothing is paid or delivered yet");

            for (int i = 0; i < 1200 && !Has(Procurement.DeliveredEvent); i += 30)
                yield return 30;
            long unit = Brokerage.Haggled(platePrice, tier.HagglePercent, true);
            long total = Procurement.Total(30, unit, 50, Procurement.FeePercent, Procurement.FeePerKm, false);
            Check(Has(Procurement.DeliveredEvent) && CargoCount(SteelPlate) == 30, "after the delay the plates are in the base's cargo (" + CargoCount(SteelPlate) + ")");
            Check(MyBankingSystem.GetBalance(player.FactionId) == start - total, "the faction paid the haggled price and the fee on arrival (" + total + " SC, paid " + (start - MyBankingSystem.GetBalance(player.FactionId)) + ")");
            Events.Clear();
            yield return 720;
            Check(!Has(Procurement.OrderedEvent), "with the stock reached it orders no more");

            // On Ask, it proposes and waits for the answer.
            authority.Set(TradeCategory.Buying, AuthorityLevel.Ask);
            a = Posted(authority, new Dictionary<string, int> { { Medkit.ToString(), 5 } }, tier);
            Events.Clear();
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));
            for (int i = 0; i < 1200 && !Has(Brokerage.ProposeEvent); i += 30)
                yield return 30;
            if (!Check(Has(Brokerage.ProposeEvent) && !Has(Procurement.OrderedEvent), "on Ask it proposes the order first (" + Reports() + ")"))
                yield break;
            Check(station.StoreItems.First(s => s.Id == 2).Amount == 20, "and holds nothing before the answer");
            long number;
            string text;
            Brokerage.ReadProposal(Events.Last(e => e.EventName == Brokerage.ProposeEvent).Detail, out number, out text);
            if (!Check(number > 0 && text.Length > 0, "the proposal is numbered (" + number + ")"))
                yield break;

            // An answer naming another proposal (a late one) is ignored: the order stays open.
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.DealAnswer(Identity, true, number + 1));
            yield return 120;
            if (!Check(!Has(Procurement.OrderedEvent) && !Has(Brokerage.DeclinedEvent), "an answer naming another proposal changes nothing"))
                yield break;
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.DealAnswer(Identity, true, number));
            for (int i = 0; i < 1200 && !Has(Procurement.DeliveredEvent); i += 30)
                yield return 30;
            Check(Has(Procurement.OrderedEvent) && Has(Procurement.DeliveredEvent) && CargoCount(Medkit) == 5, "after a yes it orders and receives the 5 Medkits (" + CargoCount(Medkit) + ")");
            Log("reports: " + Reports());
        }

        private Assignment Posted(BrokerAuthority authority, Dictionary<string, int> wants, TierSettings tier)
        {
            return new Assignment
            {
                IdentityId = Identity, CrewId = "scenario", Role = CrewRole.Broker, Tier = 1, GridId = Station.Grid.EntityId, PostId = Station.Cargo.EntityId,
                Authority = authority.Encode(), Wants = TradeLists.EncodeWants(wants),
                HagglePercent = tier.HagglePercent, ContractBonusPercent = tier.ContractBonusPercent, StationsCompared = tier.StationsCompared,
                Kit = new KitSettings { Meals = 0, Medkits = 0, OxygenBottles = 0, HydrogenBottles = 0, Powerkits = 0, RadiationKits = 0, Extras = 0 },
                MealsPerCrew = 0,

                // A short delay for the test: 5 s and 50 km at 1,000 km a minute.
                DeliveryBaseSeconds = 5, DeliveryKmPerMinute = 1000,
            };
        }

        private int CargoCount(MyDefinitionId item)
        {
            return (int)Station.Cargo.GetInventory(0).GetItemAmount(item);
        }

        private string Reports()
        {
            return string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail.Replace('\t', ' ')));
        }
    }

    /// <summary>
    /// A squad's Broker takes an acquisition contract (Phase 14, untested before): a contract for 20 Gold Ingots is added
    /// at the station (the test station made a trader's station, with a contract block), made like the stations' own
    /// acquisitions, which take the items away (a mod's contract pushes them through the contract block's conveyor
    /// port instead, which the test station can't connect). With acquisitions on Auto, the
    /// broker, which carries the gold, takes it in its own name with the faction paying the deposit ("contract-taken"),
    /// raises the reward by its tier's bonus, hands the gold in from its pack ("contract-done"), and the faction ends up
    /// with the raised reward, its deposit back.
    /// </summary>
    public sealed class BrokerFillsAcquisition : StationScenario
    {
        private static readonly Vector3I ContractCell = new Vector3I(-3, 1, -3);

        private static readonly MyDefinitionId Gold = MyDefinitionId.Parse("MyObjectBuilder_Ingot/Gold");

        public override int MaxFrames => 6000;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_ContractBlock(), "ContractBlock", ContractCell));
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(-8000, 0, -2000), "HBC"))
                yield return w;
            if (!Ready)
                yield break;

            var trader = MySession.Static.Players.CreateNewIdentity("HH Test Trader HBK");
            MyAPIGateway.Session.Factions.CreateFaction(trader.IdentityId, "HBK", "HH Trader HBK", string.Empty, string.Empty, MyFactionTypes.Trader);
            yield return 10;
            var traders = MySession.Static.Factions.TryGetFactionByTag("HBK");
            var player = MySession.Static.Factions.TryGetFactionByTag("HBC");
            if (!Check(traders != null && player != null && Station.Grid.GetCubeBlock(ContractCell)?.FatBlock is MyContractBlock, "the factions and the contract block exist"))
                yield break;
            MyBankingSystem.ChangeBalance(player.FactionId, 100000);

            var station = new MyFactionStation(MyEntityIdentifier.AllocateId(MyEntityIdentifier.ID_OBJECT_TYPE.STATION), "HH Contract Post", Station.Grid.PositionComp.GetPosition(),
                MyStationTypeEnum.SpaceStation, traders, "HHTest", null);
            station.StationEntityId = Station.Grid.EntityId;
            traders.AddStation(station);

            int goldCost = MySession.Static.GetComponent<MySessionComponentEconomy>().GetMinimumItemPrice(Gold);
            // Worth more than the gold, and with the bonus and the deposit under a million (Brokerage.OwnAccountLimit).
            int reward = 20 * goldCost * 3 / 2;
            const int deposit = 1000;
            var contracts = MySession.Static.GetComponent<MySessionComponentContractSystem>();
            var added = contracts.AddContract(new MyContractAcquisition(0, reward, deposit, 120, 0, Gold, 20), station.Id);
            int up = 0;
            if (added.Success)
            {
                foreach (var c in contracts.GetAvailableContractsForFactionStation(station.Id))
                    up++;
            }

            // Like the stations' own acquisitions (MyContractTypeAcquisitionStrategy): the items are taken, not pushed on.
            if (contracts.GetContractById(added.ContractId) is MyContract made && made.ContractCondition is MyContractConditionDeliverItems condition)
                typeof(MyContractConditionDeliverItems).GetProperty("TransferItems").SetValue(condition, false);
            if (!Check(added.Success && up > 0, "an acquisition contract for 20 Gold is up at the station (reward " + reward + ")"))
                yield break;
            Give((MyObjectBuilder_PhysicalObject)MyObjectBuilderSerializer.CreateNewObject(Gold), 25);

            var tier = Settings.Defaults().Role(CrewRole.Broker).Tiers[1];
            var authority = new BrokerAuthority { Cap = 50000 };
            authority.Set(TradeCategory.Acquisitions, AuthorityLevel.Auto);
            long start = MyBankingSystem.GetBalance(player.FactionId);
            long brokerStart = System.Math.Max(0, MyBankingSystem.GetBalance(Identity));
            Log("the broker's own account: " + MyBankingSystem.GetBalance(Identity));
            Events.Clear();
            var a = new Assignment
            {
                IdentityId = Identity, CrewId = "scenario", Role = CrewRole.Broker, Tier = 1, LeaderIdentityId = Founder.IdentityId, Order = SquadOrder.Hold,
                HoldX = Character.PositionComp.GetPosition().X, HoldY = Character.PositionComp.GetPosition().Y, HoldZ = Character.PositionComp.GetPosition().Z,
                Authority = authority.Encode(), HagglePercent = tier.HagglePercent, ContractBonusPercent = tier.ContractBonusPercent, StationsCompared = tier.StationsCompared,
                Kit = new KitSettings { Meals = 0, Medkits = 0, OxygenBottles = 0, HydrogenBottles = 0, Powerkits = 0, RadiationKits = 0, Extras = 0 },
            };
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));

            for (int i = 0; i < 1800 && !Has(Brokerage.ContractDoneEvent); i += 30)
                yield return 30;
            Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail.Replace('\t', ' '))));
            Check(Has(Brokerage.ContractTakenEvent), "it takes the acquisition in its own name");
            if (!Check(Has(Brokerage.ContractDoneEvent), "and hands it in at once from its pack"))
                yield break;
            long raised = Brokerage.Reward(reward, tier.ContractBonusPercent);
            Check(Count(Gold) == 5, "the 20 Gold left its pack (" + Count(Gold) + " left)");
            Check(MyBankingSystem.GetBalance(player.FactionId) == start + raised + brokerStart,
                "the faction got the reward raised by 20% and its deposit back (" + raised + " SC; change " + (MyBankingSystem.GetBalance(player.FactionId) - start) + ")");
            Check(MyBankingSystem.GetBalance(Identity) == 0, "the broker's own account passes it all on");
        }
    }
}
