using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HiredHands.Core;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Blocks;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.GameSystems;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using VRage.Game;
using VRage;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// Mod compatibility (2026-12-09), group 1: a tier whose BotSubtype names another mod's bot definition. Living Crews
    /// (3842780236) defines humanoid bots whose BotModels list only the NPC suit. The tier is pointed at
    /// LivingCrewsHireMale; a guard picked to wear a variety face comes out wearing it (the plugin picks the model for
    /// the game's sample), not the definition's NPC suit. Runs in the OtherCrews pass (Run-Scenarios.ps1); without
    /// Living Crews it passes with a note.
    /// </summary>
    public sealed class OutsideDefinitionWearsPick : ModHookScenario
    {
        private const string Definition = "LivingCrewsHireMale";

        public override int MaxFrames => 1500;

        public override IEnumerable<int> Run()
        {
            if (!BotDefinitionLoaded(Definition))
            {
                Log("Living Crews isn't loaded: this scenario runs in Run-Scenarios.ps1's OtherCrews pass.");
                yield break;
            }

            foreach (var w in SetUpHooked(new Vector3D(5000, 0, 9400), "HCA"))
                yield return w;
            if (!Hooked)
                yield break;
            Check(Logged("picks models for other mods' bot definitions"), "the plugin said it picks models");
            MyAPIGateway.Utilities.SendModMessage(TestHooks.Channel, TestHooks.TierBot(CrewRole.Security, 0, Definition));
            yield return 2;
            Check(Logged("now spawns from HumanoidBot/" + Definition), "the Guard tier now spawns from Living Crews' definition");

            string guard = Hire(CrewRole.Security, "Ola Outside");
            Mark();
            Send(new Request { Kind = RequestKind.SetAppearance, CrewId = guard, Model = "Male Astronaut 1" });
            yield return 5;
            Check(!Logged("does not allow picking models"), "the screen allows picking a model for it (" + LastReply() + ")");
            Send(new Request { Kind = RequestKind.Assign, CrewId = guard, BlockId = ((IMyTerminalBlock)Station.Panel).EntityId, Watch = DutyWatch() });
            yield return 10;
            var ola = Body("Ola Outside") as MyCharacter;
            if (Check(ola != null, "the guard spawned (" + LastReply() + ")"))
            {
                Check(ola.Definition.Name == "Male Astronaut 1", "wearing the picked model, not the definition's NPC suit (" + ola.Definition.Name + ")");
                Check(!Logged("came out as"), "and the mod saw no mismatch");
            }

            Check(GameLogLines("[Hired Hands] ERROR").Count == 0, "the mod logged no errors");
        }

        internal static bool BotDefinitionLoaded(string subtype)
        {
            MyBotDefinition bot;
            return MyDefinitionId.TryParse("MyObjectBuilder_HumanoidBot/" + subtype, out var id) && MyDefinitionManager.Static.TryGetBotDefinition(id, out bot);
        }
    }

    /// <summary>
    /// Mod compatibility (2026-12-09), group 1's fallback: a guard without a helmet in the airtight room, full of air,
    /// with no pressurized cockpit anywhere. The room is breached: there is no air in reach and no door to shut, so at
    /// critical air it asks the mod to stand it down ("no-air-standby"), after saying it is short of air.
    /// </summary>
    public sealed class HelmetlessCrewStandsByWithoutAir : AirScenario
    {
        public override int MaxFrames => 3000;

        protected override bool WithCockpit => false;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 8400), "HAG"))
                yield return w;
            if (!Ready)
                yield break;
            World(0f, true);
            MoveTo(Character, RoomCell);
            foreach (var w in FillRoom())
                yield return w;
            if (!Check(RoomAir() > 0.95, "the room is airtight and full of air (" + RoomAir().ToString("P0") + ")"))
                yield break;
            yield return 120;
            TakeHelmetAway(Character);
            Assign("Duty", CrewRole.Security);
            yield return 300;
            Events.Clear();
            Station.Grid.RazeBlock(BreachCell);
            foreach (var w in Walk(() => Has(SurvivalRules.NoAirStandbyEvent), 1500))
                yield return w;
            Log("reports: " + Reports() + "; air " + RoomAir().ToString("P0"));
            Check(Has("short-of-air"), "the breach left it short of air, and it said so");
            Check(!Has("sealing"), "with no door to shut it sealed nothing");
            Check(Has(SurvivalRules.NoAirStandbyEvent), "with nowhere to breathe it asked to stand by");
        }
    }

    /// <summary>
    /// Group 2: kits known by what they do. "Aloe Vera Farming and Build Anti-Radiation Medkits" (3845997406) adds
    /// Radiation Relief Tablets: radiation -112%, food +15%, so their main benefit makes them a radiation kit, not food.
    /// A guard at critical radiation (the game's damage level) carrying only tablets uses one ("used", not "ate"), and its
    /// radiation falls. Runs in the Content pass; without the mod it passes with a note.
    /// </summary>
    public sealed class CrewUseModdedKits : SurvivalScenario
    {
        private static readonly MyStringHash RadiationStat = MyStringHash.GetOrCompute("Radiation");

        private bool m_radiation;
        private bool m_changed;

        public override int MaxFrames => 3000;

        private double Radiation
        {
            get { return Character.StatComp.TryGetStat(RadiationStat, out var s) ? s.Value / s.MaxValue : -1; }
            set
            {
                if (Character.StatComp.TryGetStat(RadiationStat, out var s))
                    s.Value = (float)value * s.MaxValue;
            }
        }

        public override IEnumerable<int> Run()
        {
            var tablets = Id("RadiationReliefTablets");
            // TryGet: for a missing id the game's GetPhysicalItemDefinition hands back some other item's definition.
            MyPhysicalItemDefinition loaded;
            if (!MyDefinitionManager.Static.TryGetPhysicalItemDefinition(tablets, out loaded))
            {
                Log("Aloe Vera Farming isn't loaded: this scenario runs in Run-Scenarios.ps1's Content pass.");
                yield break;
            }

            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 8800), "HCK"))
                yield return w;
            if (!Ready)
                yield break;
            World(0f, true);
            m_radiation = MySession.Static.Settings.EnableRadiation;
            m_changed = true;
            MySession.Static.Settings.EnableRadiation = true;
            Assign("Duty", CrewRole.Security);
            foreach (var w in Walk(() => Has("at-post"), 1500))
                yield return w;
            if (!Check(Radiation >= 0, "the crew suit has a radiation stat"))
                yield break;
            Give(new MyObjectBuilder_ConsumableItem { SubtypeName = "RadiationReliefTablets" }, 2);
            Events.Clear();
            Radiation = 0.8;
            foreach (var w in Walk(() => Has("used") || Has("ate"), 900))
                yield return w;
            Log("reports: " + Reports());
            Check(Find("used")?.Detail.Contains("Radiation Relief") == true, "it used a tablet as its radiation kit (" + Reports() + ")");
            Check(!Has("ate"), "not as food");
            Check(Count(tablets) == 1, "one of two is gone (" + Count(tablets) + " left)");
            yield return 600;
            Check(Radiation < 0.8, "radiation is falling, " + Radiation.ToString("P0"));
        }

        public override void Cleanup()
        {
            if (MySession.Static != null && m_changed)
                MySession.Static.Settings.EnableRadiation = m_radiation;
            base.Cleanup();
        }
    }

    /// <summary>
    /// Group 3: kitchens by what they make. "DLC Food Block Expansion" (3604417175) turns the kitchen fittings into
    /// assemblers with the Food Processor's ration recipes, among them the Macrowave, whose name doesn't say Kitchen. A
    /// chef posted at it is accepted (an assembler that makes meals is a kitchen) and queues the Fruit Bar the stock
    /// lacks there, as at a Food Processor. Runs in the Content pass; without the mod it passes with a note.
    /// </summary>
    public sealed class ChefUsesConvertedKitchen : ModHookScenario
    {
        private static readonly Vector3I MacrowaveCell = new Vector3I(-3, 1, -3);

        private static readonly MyDefinitionId Macrowave = new MyDefinitionId(typeof(MyObjectBuilder_Assembler), "LargeGridMacrowave");

        public override int MaxFrames => 3000;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            base.AddBlocks(blocks);
            if (MyDefinitionManager.Static.GetCubeBlockDefinition(Macrowave) != null)
                blocks.Add(TestStation.Place(new MyObjectBuilder_Assembler(), Macrowave.SubtypeName, MacrowaveCell));
        }

        public override IEnumerable<int> Run()
        {
            if (MyDefinitionManager.Static.GetCubeBlockDefinition(Macrowave) == null)
            {
                Log("DLC Food Block Expansion isn't loaded: this scenario runs in Run-Scenarios.ps1's Content pass.");
                yield break;
            }

            foreach (var w in SetUpHooked(new Vector3D(5000, 0, 9800), "HCB"))
                yield return w;
            if (!Hooked)
                yield break;
            var macrowave = Station.Grid.GetCubeBlock(MacrowaveCell)?.FatBlock as MyAssembler;
            if (!Check(macrowave != null && macrowave.IsWorking, "the station has a working Macrowave"))
                yield break;
            var cargo = Station.Cargo.GetInventory(0);
            cargo.AddItems(1, new MyObjectBuilder_PhysicalObject { SubtypeName = "Grain" });
            cargo.AddItems(1, new MyObjectBuilder_ConsumableItem { SubtypeName = "Fruit" });

            string chef = Hire(CrewRole.Chef, "Cora Cook");
            Mark();
            Send(new Request { Kind = RequestKind.Assign, CrewId = chef, BlockId = macrowave.EntityId, Watch = DutyWatch() });
            yield return 10;
            if (!Check(!LastReply().Contains("can be posted at"), "the mod took the Macrowave for a kitchen (" + LastReply() + ")"))
                yield break;
            for (int i = 0; i < 2500 && macrowave.Queue.Count() == 0; i += 20)
                yield return 20;
            Log("queue: " + string.Join(", ", macrowave.Queue.Select(q => q.Blueprint.Id.SubtypeName + " x" + q.Amount)));
            Check(macrowave.Queue.Any(q => q.Blueprint.Results.Any(r => r.Id.SubtypeName == "MealPack_FruitBar")), "the chef queued a Fruit Bar at it");
            Check(GameLogLines("[Hired Hands] ERROR").Count == 0, "the mod logged no errors");
        }
    }

    /// <summary>
    /// Group 4: other mods' bots are crewmates. AiEnabled (2596208372, with MES 1521905890) is loaded, and the plugin
    /// must catch its API as the session loads. AiEnabled itself spawns nothing while no player is online (its update
    /// returns at once), and the test server has none, so its own bots, their recognition by its API and the wave back
    /// are on DESIGN's "Untested". The rest is the same for every mod's bots and is tested on a bot the game spawns into
    /// an NPC faction friendly to the station's ("any other bot"): our medic treats it when it is hurt, greets it with an
    /// "othercrew-bot" line, and never greets it as a player. Runs in the OtherCrews pass; without AiEnabled it passes
    /// with a note.
    /// </summary>
    public sealed class OtherCrewsAreCrewmates : StationScenario
    {
        private static readonly MyDefinitionId Medkit = new MyDefinitionId(typeof(MyObjectBuilder_ConsumableItem), "Medkit");

        private MyCharacter m_helper;

        public override int MaxFrames => 6000;

        public override IEnumerable<int> Run()
        {
            var api = AiEnabledApi();
            if (api == null)
            {
                Log("AiEnabled isn't loaded: this scenario runs in Run-Scenarios.ps1's OtherCrews pass.");
                yield break;
            }

            foreach (var w in SetUpOwnedStation(new Vector3D(5000, 0, 10200), "HCC"))
                yield return w;
            if (!Ready)
                yield break;
            Check(GameLogLines("AiEnabled's API arrived").Count > 0, "the plugin caught AiEnabled's API as the session loaded");

            var factions = MyAPIGateway.Session.Factions;
            factions.CreateNPCFaction("HCN", "HH Scenario Helpers", "Scenario helpers", string.Empty);
            yield return 2;
            var helpers = factions.TryGetFactionByTag("HCN");
            var ours = factions.TryGetPlayerFaction(Identity);
            if (!Check(helpers != null && ours != null, "a helper NPC faction"))
                yield break;
            factions.SetReputation(helpers.FactionId, ours.FactionId, 1500);
            factions.SetReputation(ours.FactionId, helpers.FactionId, 1500);
            // Between a player faction and an NPC faction the game reckons each person's own standing with the NPC
            // faction (MyIDModule.GetRelationPlayerPlayer), as a player earns it: the crew member is given it too.
            long crewId = Character.GetPlayerIdentityId();
            factions.SetReputationBetweenPlayerAndFaction(crewId, helpers.FactionId, 1500);
            factions.SetReputationBetweenPlayerAndFaction(Identity, helpers.FactionId, 1500);
            yield return 2;
            Check(factions.GetRelationBetweenFactions(ours.FactionId, helpers.FactionId) == MyRelationsBetweenFactions.Friends, "the helpers are friends of the station's faction");

            MyAPIGateway.Session.TryGetComponentByInterfaceType(out IMyNPCSpawnerSessionComponent spawner);
            MyDefinitionId.TryParse("MyObjectBuilder_HumanoidBot/Astronaut", out var astronaut);
            var matrix = Station.Grid.WorldMatrix;
            long helperCharacter = spawner.SpawnBot(astronaut, Station.FloorSpot(new Vector3I(-2, 1, 0)), matrix.Forward, matrix.Up, "Ally Bot", "HCN", null, null, null, 0);
            yield return 30;
            m_helper = MyEntities.GetEntityById(helperCharacter) as MyCharacter;
            if (!Check(m_helper != null && !m_helper.IsDead, "the game spawned a bot that isn't ours"))
                yield break;
            long helperId = m_helper.GetPlayerIdentityId();
            Check(factions.TryGetPlayerFaction(helperId)?.Tag == "HCN", "in the helpers' faction (" + factions.TryGetPlayerFaction(helperId)?.Tag + ")");
            Check(MyIDModule.GetRelationPlayerPlayer(crewId, helperId) == MyRelationsBetweenPlayers.Allies, "the game calls the crew member and the helper allies");
            var near = PluginSettings.CallWith("Shared.Crew.OtherCrews", "AlliedNear", Character.PositionComp.GetPosition(), 50.0, crewId) as System.Collections.IEnumerable;
            int alliedCount = near == null ? -1 : near.Cast<object>().Count();
            Log("helper: IsBot " + m_helper.IsBot + ", kind " + PluginSettings.CallWith("Shared.Crew.OtherCrews", "Kind", m_helper, helperId) + ", player "
                + PluginSettings.CallWith("Shared.Crew.OtherCrews", "IsPlayer", helperId) + ", allied bots near the crew member " + alliedCount);
            Check(alliedCount > 0, "the plugin sees an allied bot near the crew member");

            Give(new MyObjectBuilder_ConsumableItem { SubtypeName = Medkit.SubtypeName }, 2);
            m_helper.StatComp.DoDamage((float)((m_helper.StatComp.HealthRatio - 0.3) * m_helper.StatComp.Health.MaxValue));
            if (!Check(m_helper.StatComp.HealthRatio < 0.31, "the helper is down to " + m_helper.StatComp.HealthRatio.ToString("P0")))
                yield break;
            var people = PluginSettings.CallWith("Shared.Crew.HiredHandsCrewActions", "People", Station.Grid, crewId) as System.Collections.IEnumerable;
            Log("the medic's people: " + (people == null ? "none" : string.Join(", ", people.Cast<object>())));
            Assign("Duty", CrewRole.Medic);
            for (int i = 0; i < 3000 && !Has("treated"); i += 300)
            {
                foreach (var w in Walk(() => Has("treated"), 300))
                    yield return w;
                Log("frame " + Frame + ": medic at cell " + Station.Grid.WorldToGridInteger(Character.PositionComp.GetPosition()) + ", helper at cell "
                    + Station.Grid.WorldToGridInteger(m_helper.PositionComp.GetPosition()) + ", " + Vector3D.Distance(Character.PositionComp.GetPosition(), m_helper.PositionComp.GetPosition()).ToString("0.0")
                    + " m apart, helper health " + m_helper.StatComp.HealthRatio.ToString("P0") + (m_helper.IsDead ? " dead" : string.Empty)
                    + (m_helper.Parent != null ? ", in " + m_helper.Parent.GetType().Name : string.Empty));
            }

            Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
            Check(Find("treated")?.Detail.Contains("Ally Bot") == true, "the medic treated the other mod's bot (frame " + Frame + ")");

            // The game's own Astronaut bot lies down in the station's bed (in a cryopod nobody sees it): it is got out and
            // set down 3 m from the medic, in sight, for the greeting.
            // Greetings come from an idle crew member, so first it settles back at its post.
            yield return 600;
            var m = Station.Grid.WorldMatrix;
            var spot = Station.FloorSpot(Station.Grid.WorldToGridInteger(Character.PositionComp.GetPosition())) + (m.Right * 3);
            for (int i = 0; i < 1500 && !Has(OtherCrewRules.BotEvent); i += 60)
            {
                // It goes back to bed now and then: out again, and beside the medic.
                if (m_helper.Parent is MyCockpit bed)
                {
                    bed.RemovePilot();
                    yield return 10;
                }

                if (Vector3D.Distance(m_helper.PositionComp.GetPosition(), spot) > 1)
                {
                    m_helper.Teleport(MatrixD.CreateWorld(spot, -m.Right, m.Up));
                    Log("helper set down " + Vector3D.Distance(Character.PositionComp.GetPosition(), m_helper.PositionComp.GetPosition()).ToString("0.0") + " m from the medic");
                }

                foreach (var w in Walk(() => Has(OtherCrewRules.BotEvent), 60))
                    yield return w;
            }

            Check(Has(OtherCrewRules.BotEvent), "it greeted the bot with an other-bot line (" + Find(OtherCrewRules.BotEvent)?.Detail + ")");
            Check(!Events.Exists(e => e.EventName == "greeted" && e.Detail.Contains("Ally Bot")), "never as a player");
            Check(GameLogLines("[Hired Hands] ERROR").Count == 0, "the mod logged no errors");
        }

        public override void Cleanup()
        {
            if (m_helper != null && !m_helper.MarkedForClose)
                m_helper.Close();
            base.Cleanup();
        }

        /// <summary>AiEnabled's API as it hands it to other mods (its session's LocalBotAPI), or null without it.</summary>
        private static Dictionary<string, Delegate> AiEnabledApi()
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var session = assembly.GetType("AiEnabled.AiSession", false);
                var instance = session?.GetField("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                var local = instance == null ? null : session.GetField("LocalBotAPI", BindingFlags.Public | BindingFlags.Instance)?.GetValue(instance);
                if (local != null)
                    return local.GetType().GetMethod("BuildMethodDictionary")?.Invoke(local, null) as Dictionary<string, Delegate>;
            }

            return null;
        }
    }

    /// <summary>
    /// Group 5: iSurvival (3362875472). Its stats reach the crew suit (crew stats follow the player's), the mod lists the
    /// deployed body on iSurvival's NEEDS channel (its log names it), and the crew member sees to thirst, its lowest
    /// food group and fatigue as a player would: drinks what it carries, eats for the low group, sleeps in the bed.
    /// Runs in the ISurvival pass; without the mod it passes with a note.
    /// </summary>
    public sealed class CrewLiveUnderISurvival : SurvivalScenario
    {
        public override int MaxFrames => 9000;

        private double Stat(string name)
        {
            return Character.StatComp.TryGetStat(MyStringHash.GetOrCompute(name), out var s) && s.MaxValue > 0 ? s.Value / s.MaxValue : -1;
        }

        private void SetStat(string name, double share)
        {
            if (Character.StatComp.TryGetStat(MyStringHash.GetOrCompute(name), out var s))
                s.Value = (float)share * s.MaxValue;
        }

        /// <summary>The loaded consumable that adds most to a stat and hurts nothing, as iSurvival left it.</summary>
        private static MyConsumableItemDefinition Best(string stat)
        {
            return MyDefinitionManager.Static.GetAllDefinitions().OfType<MyConsumableItemDefinition>()
                .Where(d => d.Stats != null && d.Stats.Any(s => s.Name == stat && s.Value * s.Time > 0) && !d.Stats.Any(s => s.Name == "Health" && s.Value < 0))
                .OrderByDescending(d => d.Stats.Where(s => s.Name == stat).Sum(s => s.Value * s.Time))
                .FirstOrDefault();
        }

        public override IEnumerable<int> Run()
        {
            var drink = Best("Water");
            var food = Best("EatProtein");
            if (food == null)
            {
                Log("iSurvival isn't loaded: this scenario runs in Run-Scenarios.ps1's ISurvival pass.");
                yield break;
            }

            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 9600), "HCI"))
                yield return w;
            if (!Ready)
                yield break;
            World(1f, true);
            Assign("Duty", CrewRole.Security);
            foreach (var w in Walk(() => Has("at-post"), 1500))
                yield return w;
            if (!Check(Stat("Water") >= 0 && Stat("Protein") >= 0 && Stat("Fatigue") >= 0, "the crew suit has iSurvival's stats (" + Character.Definition.Id.SubtypeName + ")"))
                yield break;
            string id = Character.EntityId.ToString();
            foreach (var w in Walk(() => GameLogLines("[iSurvival/Needs] HiredHands:").Any(l => l.Contains(id)), 900))
                yield return w;
            Check(GameLogLines("[iSurvival/Needs] HiredHands:").Any(l => l.Contains(id)), "iSurvival lists the deployed body");

            // Thirst: a drink it carries. iSurvival itself adds no drink (it turns food into its four groups), and no
            // current mod adds one with a Water effect, so this part runs only when one is loaded (DESIGN "Untested").
            if (drink == null)
            {
                Log("no item with a Water effect is loaded: drinking is on DESIGN.md's Untested list");
            }
            else
            {
                SetStat("Stomach", 0);
                Give(new MyObjectBuilder_ConsumableItem { SubtypeName = drink.Id.SubtypeName }, 2);
                Events.Clear();
                SetStat("Water", 0.1);
                foreach (var w in Walk(() => Has("ate"), 900))
                    yield return w;
                Log("reports: " + Reports());
                Check(Has("thirsty"), "it said it was thirsty");
                Check(Find("ate")?.Detail == drink.DisplayNameText, "it drank " + drink.DisplayNameText + " (" + Reports() + ")");
                yield return 300;
                Check(Stat("Water") > 0.1, "water is up, " + Stat("Water").ToString("P0"));
            }

            // Thirsty again: it says so. Water back above the threshold first, seen by the needs watch, so the plugin's
            // once-per-low-spell warning is due again.
            SetStat("Water", 0.9);
            yield return 120;
            Events.Clear();
            SetStat("Water", 0.2);
            foreach (var w in Walk(() => Has("thirsty"), 600))
                yield return w;
            Check(Has("thirsty"), "low on water, it said it was thirsty");
            SetStat("Water", 0.9);

            // Diet: food for its lowest group.
            Give(new MyObjectBuilder_ConsumableItem { SubtypeName = food.Id.SubtypeName }, 2);
            foreach (var g in new[] { "Carbs", "Vitamins", "Fats" })
                SetStat(g, 0.8);
            SetStat("Water", 0.8);
            SetStat("Stomach", 0);
            Events.Clear();
            SetStat("Protein", 0.1);
            foreach (var w in Walk(() => Has("ate"), 900))
                yield return w;
            Log("reports: " + Reports());
            Check(Has("hungry"), "it said it was hungry");
            Check(Find("ate")?.Detail == food.DisplayNameText, "it ate " + food.DisplayNameText + " for its protein (" + Reports() + ")");
            yield return 600;
            Check(Stat("Protein") > 0.1, "protein is up, " + Stat("Protein").ToString("P0"));

            // Fatigue: the bed.
            Events.Clear();
            SetStat("Fatigue", 0.1);
            foreach (var w in Walk(() => Character.Parent is MyCryoChamber, 1800))
                yield return w;
            Check(Has("tired"), "it said it was tired");
            Check(Character.Parent is MyCryoChamber, "it went to bed (" + (Character.Parent?.DisplayName ?? "on foot") + ")");
            Check(GameLogLines("[Hired Hands] ERROR").Count == 0, "the mod logged no errors");
        }
    }

    /// <summary>
    /// Group 5: the Water Mod (2200451495). A small Earth-like planet gets the mod's water (its own CreateWater, through
    /// the API the plugin caught as the session loaded). The plugin reads no air at a head under water, air on the dry
    /// shore, and too much pressure far down. A guard without a helmet put under water says it is short of air and
    /// doesn't stay there: its station, with air, is out of reach, so it asks to stand by. Runs in the Water pass;
    /// without the mod it passes with a note.
    /// </summary>
    public sealed class HelmetlessCrewKeepsOutOfWater : AirScenario
    {
        private MyPlanet m_planet;

        public override int MaxFrames => 4000;

        protected override bool WithCockpit => false;

        private static object Water(string method, params object[] args)
        {
            var api = PluginSettings.Get("Shared.Crew.WaterLink", "Api") as Dictionary<string, Delegate>;
            return api != null && api.TryGetValue(method, out var d) ? d.DynamicInvoke(args) : null;
        }

        private static double AirAt(Vector3D at)
        {
            return (double)PluginSettings.CallWith("Shared.Crew.HiredHandsCrewActions", "AirAt", at, null);
        }

        private float Depth(Vector3D at)
        {
            return Water("GetDepth", at, m_planet) as float? ?? float.NaN;
        }

        public override IEnumerable<int> Run()
        {
            if (PluginSettings.Get("Shared.Crew.WaterLink", "Api") == null)
            {
                Log("The Water Mod isn't loaded: this scenario runs in Run-Scenarios.ps1's Water pass.");
                yield break;
            }

            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 10000), "HCW"))
                yield return w;
            if (!Ready)
                yield break;
            World(0f, true);
            Check(GameLogLines("The Water Mod's API arrived").Count > 0, "the plugin caught the Water Mod's API as the session loaded");
            m_planet = MyAPIGateway.Session.VoxelMaps.SpawnPlanet("EarthLike", 19000f, 4243, new Vector3D(-300000, -300000, 300000)) as MyPlanet;
            if (!Check(m_planet != null, "an Earth-like planet was spawned"))
                yield break;
            yield return 30;
            Check(Water("CreateWater", m_planet) as bool? == true, "the Water Mod made water on it");
            yield return 30;

            // Its sea starts below this small planet's lowest ground: raised (its own SetSeaLevel) to 12 m above it.
            var centre = m_planet.PositionComp.WorldAABB.Center;
            double lowestGround = double.MaxValue;
            for (int i = 0; i < 400; i++)
                lowestGround = Math.Min(lowestGround, Vector3D.Distance(centre, m_planet.GetClosestSurfacePointGlobal(centre + (Spiral(i) * 30000))));
            Check(Water("SetSeaLevel", m_planet, lowestGround - m_planet.MinimumRadius + 12.0) as bool? == true, "sea level set 12 m above the lowest ground");
            yield return 60;

            // A shallow spot of sea floor and a spot of dry shore, searched over the planet's surface.
            Vector3D wet = Vector3D.Zero, dry = Vector3D.Zero, wetUp = Vector3D.Zero;
            float lowest = float.MaxValue, highest = float.MinValue;
            for (int i = 0; i < 400 && (wet == Vector3D.Zero || dry == Vector3D.Zero); i++)
            {
                var ground = m_planet.GetClosestSurfacePointGlobal(centre + (Spiral(i) * 30000));
                var up = Vector3D.Normalize(ground - centre);
                float d = Depth(ground + (up * 1.6));
                lowest = Math.Min(lowest, d);
                highest = Math.Max(highest, d);
                if (wet == Vector3D.Zero && d < -4 && d > -30)
                {
                    wet = ground;
                    wetUp = up;
                }

                if (dry == Vector3D.Zero && d > 10)
                    dry = ground + (up * 1.6);
            }

            Log("depths at head height over the surface: " + lowest.ToString("0.0") + " to " + highest.ToString("0.0") + " m (negative: under water); radius "
                + Vector3D.Distance(centre, m_planet.GetClosestSurfacePointGlobal(centre + new Vector3D(0, 30000, 0))).ToString("0"));
            if (!Check(wet != Vector3D.Zero && dry != Vector3D.Zero, "found shallow sea floor and dry shore"))
                yield break;
            Log("sea floor " + Depth(wet + (wetUp * 1.6)).ToString("0.0") + " m under; gravity " + MyGravityProviderSystem.CalculateNaturalGravityInPoint(wet).Length().ToString("0.00"));
            Check(AirAt(wet + (wetUp * 1.6)) == 0, "the plugin reads no air at a head under water");
            Check(AirAt(dry) > 0.5, "and air on the dry shore (" + AirAt(dry).ToString("P0") + ")");
            Check(PluginSettings.CallWith("Shared.Crew.WaterLink", "TooDeep", wet) as bool? == false, "shallow water isn't too deep");
            Check(PluginSettings.CallWith("Shared.Crew.WaterLink", "TooDeep", wet - (wetUp * 400)) as bool? == true, "400 m down is");

            Assign("Duty", CrewRole.Security);
            foreach (var w in Walk(() => Has("at-post"), 1500))
                yield return w;
            TakeHelmetAway(Character);
            Events.Clear();
            Character.Teleport(MatrixD.CreateWorld(wet + (wetUp * 0.5), Vector3D.CalculatePerpendicularVector(wetUp), wetUp));
            if (Character.Physics != null)
                Character.Physics.LinearVelocity = Vector3.Zero;
            foreach (var w in Walk(() => Has(SurvivalRules.NoAirStandbyEvent) || Character.MarkedForClose || Character.IsDead, 1500))
                yield return w;
            Log("reports: " + Reports());
            Check(Has("short-of-air"), "under water it was short of air, and said so");
            Check(Has(SurvivalRules.NoAirStandbyEvent), "with no air in reach it asked to stand by, out of the water");
            Check(GameLogLines("[Hired Hands] ERROR").Count == 0, "the mod logged no errors");
        }

        /// <summary>The i-th of 400 directions spread evenly over a sphere.</summary>
        private static Vector3D Spiral(int i)
        {
            double z = 1 - (2 * (i + 0.5) / 400), r = Math.Sqrt(1 - (z * z)), phi = i * 2.399963;
            return new Vector3D(r * Math.Cos(phi), r * Math.Sin(phi), z);
        }

        public override void Cleanup()
        {
            base.Cleanup();
            if (m_planet != null && !m_planet.MarkedForClose)
                m_planet.Close();
        }
    }
}
