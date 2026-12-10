using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using VRage.Game;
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
            if (MyDefinitionManager.Static.GetPhysicalItemDefinition(tablets) == null)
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
}
