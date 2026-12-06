using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.GameSystems;
using Sandbox.ModAPI;
using VRage.Game;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// The game's distant-bot pass (MyEnvironmentBotSpawningSystem.RemoveDistantBots, every 2 minutes) on a server
    /// with nobody online removes every bot. With the plugin's KeepCrewWhenNobodyOnline, Hired Hands crew stay and
    /// other bots still go; with the default (off), crew go too, as the game does. Also: both removal patches applied
    /// and the plugin told the mod its range (the game's 400 m by default).
    /// </summary>
    public sealed class FarBotRemoval : StationScenario
    {
        public override int MaxFrames => 900;

        private long m_otherId;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUp(new Vector3D(5000, 0, 1000), new Vector3I(0, 1, -3)))
                yield return w;
            if (!Ready)
                yield break;

            Check(!GameLog().Contains("changed in a game update"), "both removal patches applied");
            Check(GameLog().Contains("bots removed beyond 400 m"), "the plugin told the mod its range: the game's 400 m by default");

            Assign("Duty");
            m_otherId = SpawnOther();
            if (!Check(m_otherId != 0, "a second bot, not crew, spawned"))
                yield break;
            yield return 30;

            MyEnvironmentBotSpawningSystem.Static.RemoveDistantBots();
            yield return 5;
            Check(Alive(Character.EntityId), "with KeepCrewWhenNobodyOnline the crew member stays");
            Check(!Alive(m_otherId), "and the other bot is removed, as the game does");

            ExpectRemoval = true;
            PluginSettings.Set("KeepCrewWhenNobodyOnline", false);
            MyEnvironmentBotSpawningSystem.Static.RemoveDistantBots();
            yield return 5;
            Check(!Alive(Character.EntityId), "with the default (off) crew are removed too, as the game does");
            PluginSettings.Set("KeepCrewWhenNobodyOnline", true);
        }

        public override void Cleanup()
        {
            MercenaryBotLives.Despawn(m_otherId);
            base.Cleanup();
        }

        private long SpawnOther()
        {
            IMyNPCSpawnerSessionComponent spawner;
            MyAPIGateway.Session.TryGetComponentByInterfaceType(out spawner);
            MyDefinitionId id;
            MyDefinitionId.TryParse("MyObjectBuilder_HumanoidBot/HH_Crew", out id);
            var matrix = Station.Grid.WorldMatrix;
            return spawner.SpawnBot(id, Station.FloorSpot(new Vector3I(-3, 1, 0)), matrix.Forward, matrix.Up, "Other Bot", null, "NpcCombatWeaponsMedium", null, null, 0);
        }

        private static bool Alive(long characterId)
        {
            var character = MyEntities.GetEntityById(characterId) as MyCharacter;
            return character != null && !character.MarkedForClose && !character.IsDead;
        }
    }
}
