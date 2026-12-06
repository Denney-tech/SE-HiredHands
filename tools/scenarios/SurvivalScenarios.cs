using System;
using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Common.ObjectBuilders.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Character.Components;
using Sandbox.Game.EntityComponents;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// Phase 11 helpers: the run's world has oxygen on (with pressurization and auto-healing) and hunger off, so a
    /// scenario turns on what it tests and puts the world back afterwards; and setting a body's levels.
    /// </summary>
    public abstract class SurvivalScenario : StationScenario
    {
        private float m_foodRate;
        private bool m_oxygen;
        private bool m_changed;

        protected static readonly MyStringHash FoodStat = MyStringHash.GetOrCompute("Food");

        protected void World(float foodRate, bool oxygen)
        {
            m_foodRate = MySession.Static.Settings.FoodConsumptionRate;
            m_oxygen = MySession.Static.Settings.EnableOxygen;
            m_changed = true;
            MySession.Static.Settings.FoodConsumptionRate = foodRate;
            MySession.Static.Settings.EnableOxygen = oxygen;
        }

        public override void Cleanup()
        {
            if (MySession.Static != null && m_changed)
            {
                MySession.Static.Settings.FoodConsumptionRate = m_foodRate;
                MySession.Static.Settings.EnableOxygen = m_oxygen;
            }

            base.Cleanup();
        }

        protected double Food
        {
            get { return Character.StatComp.TryGetStat(FoodStat, out var s) ? s.Value / s.MaxValue : -1; }
            set
            {
                if (Character.StatComp.TryGetStat(FoodStat, out var s))
                    s.Value = (float)value * s.MaxValue;
            }
        }

        protected void Hurt(double toRatio)
        {
            Character.StatComp.DoDamage((float)((Character.StatComp.HealthRatio - toRatio) * Character.StatComp.Health.MaxValue));
        }

        protected double Energy
        {
            get { return Character.SuitEnergyLevel; }
            set { Character.SuitBattery.ResourceSource.SetRemainingCapacityByType(MyResourceDistributorComponent.ElectricityId, (float)value * 1E-05f); }
        }

        protected double Oxygen
        {
            get { return Character.OxygenComponent.GetGasFillLevel(MyCharacterOxygenComponent.OxygenId); }
            set
            {
                var id = MyCharacterOxygenComponent.OxygenId;
                Character.OxygenComponent.UpdateStoredGasLevel(ref id, (float)value);
            }
        }

        protected static MyObjectBuilder_ConsumableItem Item(string subtype)
        {
            return new MyObjectBuilder_ConsumableItem { SubtypeName = subtype };
        }

        protected static MyDefinitionId Id(string subtype)
        {
            return new MyDefinitionId(typeof(MyObjectBuilder_ConsumableItem), subtype);
        }

        protected string Reports()
        {
            return string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail));
        }
    }

    /// <summary>
    /// A hungry guard (food 25 %) carrying a Lasagna (75 %) and a Steak Dinner (100 %): it says "hungry" and eats the
    /// Lasagna, the meal that fills it without overeating, and keeps the steak.
    /// </summary>
    public sealed class CrewEatsWhenHungry : SurvivalScenario
    {
        public override int MaxFrames => 3000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 2400), "HVA"))
                yield return w;
            if (!Ready)
                yield break;
            World(1f, true);
            Assign("Duty", CrewRole.Security);
            foreach (var w in Walk(() => Has("at-post"), 1500))
                yield return w;
            Check(Food > 0.9, "the crew suit has hunger now that the world does (food " + Food.ToString("P0") + ")");
            Give(Item("MealPack_Lasagna"), 1);
            Give(Item("MealPack_SteakDinner"), 1);
            Events.Clear();
            Food = 0.25;
            foreach (var w in Walk(() => Has("ate"), 600))
                yield return w;
            Log("reports: " + Reports());
            Check(Has("hungry"), "it said it was hungry");
            if (!Check(Find("ate")?.Detail.Contains("Lasagna") == true, "it ate the Lasagna (" + (Find("ate")?.Detail ?? "nothing") + ")"))
                yield break;
            Check(Count(Id("MealPack_SteakDinner")) == 1 && Count(Id("MealPack_Lasagna")) == 0, "and kept the Steak Dinner");
            yield return 2400; // the meal works over time
            Check(Food > 0.85, "food is back up, " + Food.ToString("P0"));
        }
    }

    /// <summary>
    /// Out of a fight and without breathable air's free regeneration (oxygen off), a guard at 40 % health with half its
    /// food carries a medkit and a Chili: it eats the Chili (it heals 10 %) and keeps the medkit.
    /// </summary>
    public sealed class HurtCrewEatsBeforeMedkit : SurvivalScenario
    {
        public override int MaxFrames => 3000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 2800), "HVB"))
                yield return w;
            if (!Ready)
                yield break;
            World(1f, false);
            Assign("Duty", CrewRole.Security);
            foreach (var w in Walk(() => Has("at-post"), 1500))
                yield return w;
            Give(Item("Medkit"), 1);
            Give(Item("MealPack_Chili"), 1);
            Events.Clear();
            Food = 0.5;
            Hurt(0.4);
            foreach (var w in Walk(() => Has("ate") || Has("used"), 600))
                yield return w;
            Log("reports: " + Reports());
            Check(Find("ate")?.Detail.Contains("Chili") == true, "it ate the Chili (" + Reports() + ")");
            Check(Count(Id("Medkit")) == 1, "and kept its medkit");
            yield return 900;
            Check(Character.StatComp.HealthRatio >= 0.49, "health is back to the threshold, " + Character.StatComp.HealthRatio.ToString("P0"));
            Check(Count(Id("Medkit")) == 1, "still without the medkit");
        }
    }

    /// <summary>
    /// A guard whose suit is down to 20 % energy with no powerkit walks to the station's survival kit, recharges there to
    /// full ("recharged") and goes back to its post.
    /// </summary>
    public sealed class LowEnergyRechargesAtKit : SurvivalScenario
    {
        private static readonly Vector3I KitCell = new Vector3I(2, 1, -2);

        public override int MaxFrames => 6000;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_SurvivalKit(), "SurvivalKitLarge", KitCell));
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 3200), "HVC"))
                yield return w;
            if (!Ready)
                yield break;
            Assign("Duty", CrewRole.Security);
            foreach (var w in Walk(() => Has("at-post"), 1500))
                yield return w;
            if (!Check(Character.SuitBattery != null && !Character.Definition.UnlimitedSuitEnergy, "the crew suit's battery drains as a player's does"))
                yield break;
            Events.Clear();
            Energy = 0.2;
            foreach (var w in Walk(() => Has("recharged"), 4000))
                yield return w;
            Log("reports: " + Reports());
            Check(Has("low-power"), "it said its power was low");
            if (!Check(Has("recharged"), "it recharged at the survival kit (frame " + Frame + ", energy " + Energy.ToString("P0") + ")"))
                yield break;
            Check(Energy >= 0.98, "to full, " + Energy.ToString("P0"));
            foreach (var w in Walk(() => DistanceToPanel() < 3, 1200))
                yield return w;
            Check(DistanceToPanel() < 3, "then went back to its post");
            Check(!Has("teleported"), "it was never teleported");
        }
    }

    /// <summary>
    /// With no survival kit or medical room on the grid, a guard whose suit is down to 20 % energy sits in the
    /// station's passenger seat (nearer than the bed): sitting connects the suit to the powered grid, as for a player.
    /// It recharges to full there ("recharged"), gets up and goes back to its post (Phase 10's open item).
    /// </summary>
    public sealed class LowEnergyRechargesInSeat : SurvivalScenario
    {
        private static readonly Vector3I SeatCell = new Vector3I(-2, 1, 1);

        public override int MaxFrames => 6000;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_Cockpit(), "PassengerSeatLarge", SeatCell));
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 4000), "HVE"))
                yield return w;
            if (!Ready)
                yield break;
            Assign("Duty", CrewRole.Security);
            foreach (var w in Walk(() => Has("at-post"), 1500))
                yield return w;
            Events.Clear();
            Energy = 0.2;
            foreach (var w in Walk(() => Has("recharged"), 4000))
                yield return w;
            Log("reports: " + Reports());
            Check(Has("low-power"), "it said its power was low");
            if (!Check(Has("recharged"), "it recharged in a seat (frame " + Frame + ", energy " + Energy.ToString("P0") + ")"))
                yield break;
            Check(Find("recharged")?.Detail.Contains("Passenger") == true, "the passenger seat (" + Find("recharged")?.Detail + ")");
            Check(Energy >= 0.98, "to full, " + Energy.ToString("P0"));
            foreach (var w in Walk(() => DistanceToPanel() < 3, 1200))
                yield return w;
            Check(Character.Parent == null, "it got up");
            Check(DistanceToPanel() < 3, "then went back to its post");
            Check(!Has("teleported"), "it was never teleported");
        }
    }

    /// <summary>
    /// The crew suit breathes from its tank in the station's vacuum, and an oxygen bottle in its inventory refills it,
    /// the game's own refill for any character.
    /// </summary>
    public sealed class CrewSuitUsesOxygen : SurvivalScenario
    {
        public override int MaxFrames => 2400;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 3600), "HVD"))
                yield return w;
            if (!Ready)
                yield break;
            World(0f, true);
            Assign("Duty", CrewRole.Security);
            foreach (var w in Walk(() => Has("at-post"), 1500))
                yield return w;
            double before = Oxygen;
            yield return 600;
            if (!Check(Oxygen < before, "it uses its suit's oxygen in vacuum (" + before.ToString("P1") + " to " + Oxygen.ToString("P1") + ")"))
                yield break;
            Give(new MyObjectBuilder_OxygenContainerObject { SubtypeName = "OxygenBottle", GasLevel = 1f }, 1);
            Oxygen = 0.3;
            yield return 600;
            Check(Oxygen > 0.6, "an oxygen bottle refills its suit, " + Oxygen.ToString("P0"));
        }
    }

    /// <summary>
    /// Falling back (user, 2026-12-03): a Mercenary ordered to attack an unarmed raider of a faction at war drops to 35 %
    /// health with no medkit, in the station's vacuum (no free regeneration). It says "falling-back", walks to the
    /// survival kit on the leader's side of the station firing back as it goes, and heals there ("healed").
    /// </summary>
    public sealed class CrewFallsBackFromFight : SquadScenario
    {
        private static readonly Vector3I KitCell = new Vector3I(-2, 1, 3);

        public override int MaxFrames => 6000;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_SurvivalKit(), "SurvivalKitLarge", KitCell));
        }

        private static void RemoveAll(MyCharacter body, Func<MyPhysicalInventoryItem, bool> which)
        {
            var inventory = body.GetInventory();
            foreach (var item in inventory.GetItems().ToList())
            {
                if (which(item))
                    inventory.RemoveItems(item.ItemId);
            }
        }

        private string Reports()
        {
            return string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail));
        }

        public override IEnumerable<int> Run()
        {
            var factions = MyAPIGateway.Session.Factions;
            var founder = MySession.Static.Players.CreateNewIdentity("HH Test Raider");
            factions.CreateFaction(founder.IdentityId, "HVX", "HH Faction HVX", string.Empty, string.Empty, MyFactionTypes.PlayerMade);
            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 4400), "HVF"))
                yield return w;
            if (!Ready)
                yield break;
            var ours = factions.TryGetFactionByTag("HVF");
            var theirs = factions.TryGetFactionByTag("HVX");
            if (!Check(ours != null && theirs != null, "two factions"))
                yield break;
            foreach (var w in SpawnLeader(new Vector3I(-3, 1, 0), "HVF"))
                yield return w;
            if (Leader == null)
                yield break;
            MoveLeader(new Vector3I(-3, 1, 0));
            RemoveAll(Character, i => i.Content is MyObjectBuilder_ConsumableItem || i.Content.SubtypeName.Contains("Pistol"));
            Give(new MyObjectBuilder_PhysicalGunObject { SubtypeName = "AutomaticRifleItem" }, 1);
            Give(new MyObjectBuilder_AmmoMagazine { SubtypeName = "NATO_5p56x45mm" }, 6);

            long raiderId = SpawnCrew(new Vector3I(3, 1, -3), "Scenario Raider", "HVX");
            yield return 60;
            var raider = MyEntities.GetEntityById(raiderId) as MyCharacter;
            if (!Check(raider != null, "a raider stands across the station"))
                yield break;
            KeepStandIn(IdentityOf(raiderId));
            RemoveAll(raider, i => i.Content is MyObjectBuilder_PhysicalGunObject || i.Content is MyObjectBuilder_AmmoMagazine);
            factions.DeclareWar(ours.FactionId, theirs.FactionId);
            int hits = 0;
            Func<bool> keepRaider = () =>
            {
                var health = raider.StatComp?.Health;
                if (!raider.IsDead && health != null && health.Value < health.MaxValue)
                {
                    hits++;
                    health.Value = health.MaxValue; // it stays up, so the fight goes on
                }

                return false;
            };
            AssignSquad(Identity, LeaderIdentity, SquadOrder.Attack, target: raiderId, resume: SquadOrder.Follow, grid: Station.Grid.EntityId);
            Log("attack ordered at frame " + Frame + "; raider health " + raider.StatComp.HealthRatio.ToString("P0"));
            foreach (var w in Walk(() => keepRaider() || hits > 0, 1500))
                yield return w;
            Log("frame " + Frame + ": hits " + hits + ", member " + (Character.IsDead ? "dead" : Character.StatComp.HealthRatio.ToString("P0")) + ", holding "
                + (Character.CurrentWeapon?.DefinitionId.ToString() ?? "nothing") + ", " + Distance(Character, raider.PositionComp.GetPosition()).ToString("0.0") + " m from the raider, events "
                + Reports());
            if (!Check(hits > 0, "it opens fire on the raider and hits it (frame " + Frame + ")"))
                yield break;

            Events.Clear();
            Character.StatComp.DoDamage((float)((Character.StatComp.HealthRatio - 0.35) * Character.StatComp.Health.MaxValue));
            int shotWalking = 0, shooting = 0, navigating = 0, hitsOnTheWay = 0;
            int hitsBefore = hits;
            int aimSamples = 0;
            var kit = Station.Grid.GridIntegerToWorld(KitCell);
            var shootStates = new HashSet<string>();
            var shootField = typeof(SpaceEngineers.Game.AI.MyCombatAstronautActions).GetField("m_dbgShootState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            double startToKit = Vector3D.Distance(Character.PositionComp.GetPosition(), Station.Grid.GridIntegerToWorld(KitCell));
            foreach (var w in Walk(() =>
            {
                int h = hits;
                keepRaider();
                if (Has("falling-back") && !Has("healed") && Distance(Character, kit) > 3)
                {
                    bool shot = Character.IsShooting(MyShootActionEnum.PrimaryAction);
                    if (shot)
                        shooting++;
                    if (Bot.Navigation.Navigating)
                        navigating++;
                    if (shot && Bot.Navigation.Navigating)
                        shotWalking++;
                    hitsOnTheWay += hits - h;
                    string fireState = Bot.BotActions.GetType().GetField("m_returnFireState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(Bot.BotActions) as string ?? "?";
                    shootStates.Add((shootField?.GetValue(Bot.BotActions) as string ?? "?") + " / " + fireState);
                    if (fireState == "aiming" && aimSamples++ % 6 == 0)
                        Log("aiming at frame " + Frame + ": " + Bot.Navigation.DebugAimState + ", " + Distance(Character, raider.PositionComp.GetPosition()).ToString("0.0") + " m from the raider");
                }

                return Has("healed");
            }, 3600))
                yield return w;
            Log("reports: " + Reports() + "; on the way: " + shooting + " samples shooting, " + navigating + " navigating, " + shotWalking + " both, "
                + hitsOnTheWay + " hits; " + (hits - hitsBefore) + " hits after the wound; shoot states " + string.Join(" | ", shootStates));
            if (!Check(Find("falling-back")?.Detail.Contains("Survival Kit") == true, "it fell back to the survival kit (" + Reports() + ")"))
                yield break;
            Check(startToKit > 4, "from across the station (" + startToKit.ToString("0.0") + " m)");
            Check(hitsOnTheWay > 0 || shotWalking > 0, "firing back on the way");
            Check(Has("healed") && Character.StatComp.HealthRatio >= 0.9, "and healed there, " + Character.StatComp.HealthRatio.ToString("P0"));
            Check(!Character.IsDead, "alive");
        }
    }

    /// <summary>
    /// Starving (food 10 %) with nothing to eat and no meals in the stores, a guard lies down in its bed, where hunger
    /// stops ("starving"). When a meal reaches the station's cargo it gets up, fetches it and eats.
    /// </summary>
    public sealed class StarvingCrewRestsInBed : SurvivalScenario
    {
        public override int MaxFrames => 6000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 4800), "HVG"))
                yield return w;
            if (!Ready)
                yield break;
            World(1f, true);
            Assign("Duty", CrewRole.Security);
            foreach (var w in Walk(() => Has("at-post"), 1500))
                yield return w;
            var inventory = Character.GetInventory();
            foreach (var item in inventory.GetItems().ToList())
            {
                if (item.Content is MyObjectBuilder_ConsumableItem)
                    inventory.RemoveItems(item.ItemId);
            }

            Events.Clear();
            Food = 0.1;
            foreach (var w in Walk(() => Has("starving") && Character.Parent != null, 2400))
                yield return w;
            Log("reports: " + Reports());
            if (!Check(Has("starving") && Character.Parent == Station.Bed, "it lies down in its bed (" + Reports() + ", in " + (Character.Parent?.DisplayName ?? "nothing") + ")"))
                yield break;
            double lying = Food;
            yield return 600;
            Check(Food >= lying - 0.0001 && Character.Parent == Station.Bed, "hunger stops in bed (" + lying.ToString("P2") + " then " + Food.ToString("P2") + ")");

            Station.Cargo.GetInventory(0).AddItems(1, Item("MealPack_Chili"));
            foreach (var w in Walk(() => Has("ate"), 2400))
                yield return w;
            Log("reports: " + Reports());
            Check(Character.Parent == null, "it got up when food came");
            Check(Find("ate")?.Detail.Contains("Chili") == true, "fetched the meal and ate it (" + Reports() + ")");
        }
    }
}
