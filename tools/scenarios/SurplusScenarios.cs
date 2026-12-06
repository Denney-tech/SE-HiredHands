using System.Collections.Generic;
using System.Reflection;
using Sandbox;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.GameSystems;
using VRage.Game;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// Surplus before standby: what a crew member picked up after it spawned goes back to the grid's stores, never
    /// its spawn kit. The test server has nobody online, so with KeepCrewWhenNobodyOnline off the next removal pass
    /// would take every bot: that is the pre-standby state.
    /// </summary>
    public abstract class SurplusScenario : StationScenario
    {
        protected static readonly MyDefinitionId SteelPlate = new MyDefinitionId(typeof(MyObjectBuilder_Component), "SteelPlate");

        /// <summary>Gives the game's 2-minute removal pass a fresh start, so it can't fire during the scenario.</summary>
        protected static void PostponeRemovalPass()
        {
            var lastTick = typeof(MyEnvironmentBotSpawningSystem).GetField("m_lastSpawnEventTimeInMs", BindingFlags.Instance | BindingFlags.NonPublic);
            lastTick?.SetValue(MyEnvironmentBotSpawningSystem.Static, MySandboxGame.TotalGamePlayTimeInMilliseconds);
        }

        protected Dictionary<MyDefinitionId, int> Contents()
        {
            var result = new Dictionary<MyDefinitionId, int>();
            foreach (var item in Character.GetInventory().GetItems())
            {
                var id = item.Content.GetId();
                int n;
                result.TryGetValue(id, out n);
                result[id] = n + (int)item.Amount;
            }

            return result;
        }

        /// <summary>Whether the bot still carries every item of <paramref name="kit"/> in full.</summary>
        protected bool Keeps(Dictionary<MyDefinitionId, int> kit)
        {
            var now = Contents();
            foreach (var kv in kit)
            {
                int n;
                if (!now.TryGetValue(kv.Key, out n) || n < kv.Value)
                    return false;
            }

            return true;
        }

        protected int CargoKinds()
        {
            return Station.Cargo.GetInventory(0).GetItems().Count;
        }
    }

    /// <summary>
    /// Pre-standby: a crew member at its post that picked up 10 steel plates walks them to the cargo and puts them in
    /// from within reach ("deposited"), keeps its kit, and goes back to its post once crew are kept again.
    /// </summary>
    public sealed class CrewDepositsSurplus : SurplusScenario
    {
        public override int MaxFrames => 4000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUp(new Vector3D(5000, 0, 1600), new Vector3I(0, 1, -3)))
                yield return w;
            if (!Ready)
                yield break;

            Assign("Duty");
            foreach (var w in Walk(() => Has("at-post"), 1500))
                yield return w;
            if (!Check(Has("at-post"), "the crew member is at its post"))
                yield break;
            var kit = Contents();
            Character.GetInventory().AddItems(10, new MyObjectBuilder_Component { SubtypeName = SteelPlate.SubtypeName });

            PostponeRemovalPass();
            PluginSettings.Set("KeepCrewWhenNobodyOnline", false);
            foreach (var w in Walk(() => Has("deposited"), 1500))
                yield return w;
            var deposited = Find("deposited");
            if (!Check(deposited != null, "before standby it put its surplus away (frame " + Frame + ")"))
            {
                Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
                PluginSettings.Set("KeepCrewWhenNobodyOnline", true);
                yield break;
            }

            Check(deposited.Detail.Contains("SteelPlate x10") && deposited.Detail.Contains(Station.Cargo.DisplayNameText), "the 10 plates, in the cargo: " + deposited.Detail);
            Check(CargoCount(SteelPlate) == 10 && Count(SteelPlate) == 0, "the cargo holds them now and the bot none");
            Check(CargoKinds() == 1, "nothing of its kit went in (" + CargoKinds() + " kinds of item in the cargo)");
            Check(Keeps(kit), "it keeps its whole kit");
            Check(!Has("surplus-stored"), "it walked them there: nothing was moved without walking");

            PluginSettings.Set("KeepCrewWhenNobodyOnline", true);
            foreach (var w in Walk(() => DistanceToPanel() < 3.5, 900))
                yield return w;
            Check(DistanceToPanel() < 3.5, "with crew kept again it went back to its post (" + DistanceToPanel().ToString("0.0") + " m)");
            Check(LargestStep < 1.0, "it moved on foot: largest jump between samples " + LargestStep.ToString("0.00") + " m");
            Check(!Has("teleported"), "it was never teleported");
        }
    }

    /// <summary>
    /// The removal pass catches a crew member before it could walk its surplus away: the plugin moves the surplus into
    /// the cargo just before the bot is removed ("surplus-stored"), and none of its kit.
    /// </summary>
    public sealed class SurplusIsStoredWhenRemoved : SurplusScenario
    {
        public override int MaxFrames => 1200;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUp(new Vector3D(5000, 0, 1800), new Vector3I(0, 1, -3)))
                yield return w;
            if (!Ready)
                yield break;

            Assign("Duty");
            yield return 90; // the plugin counts the kit on its next watch
            Character.GetInventory().AddItems(5, new MyObjectBuilder_Component { SubtypeName = SteelPlate.SubtypeName });

            ExpectRemoval = true;
            PluginSettings.Set("KeepCrewWhenNobodyOnline", false);
            MyEnvironmentBotSpawningSystem.Static.RemoveDistantBots();
            PluginSettings.Set("KeepCrewWhenNobodyOnline", true);
            yield return 5;

            var character = MyEntities.GetEntityById(Character.EntityId) as MyCharacter;
            Check(character == null || character.MarkedForClose, "the game removed the crew member");
            Check(Has("surplus-stored"), "the plugin reported storing its surplus (" + (Find("surplus-stored")?.Detail ?? "no report") + ")");
            Check(CargoCount(SteelPlate) == 5, "the 5 plates are in the cargo (" + CargoCount(SteelPlate) + ")");
            Check(CargoKinds() == 1, "and nothing of its kit (" + CargoKinds() + " kinds of item in the cargo)");
        }
    }
}
