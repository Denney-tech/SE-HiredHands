using System.Collections.Generic;
using Sandbox.Game.AI;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.ModAPI;
using SEOfflineServer;
using VRage.Game;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// The mod's no-plugin bot definition (HH_Crew_Vanilla, the vanilla combat tree) spawns through the same SpawnBot
    /// call the mod uses (BotFactory.Spawn) and is still alive and driven by a bot 600 frames later.
    /// </summary>
    public sealed class MercenaryBotLives : Scenario
    {
        private long m_characterId;

        public override IEnumerable<int> Run()
        {
            IMyNPCSpawnerSessionComponent spawner;
            if (!Check(MyAPIGateway.Session.TryGetComponentByInterfaceType(out spawner) && spawner != null, "the NPC spawner component exists"))
                yield break;
            MyDefinitionId id;
            Check(MyDefinitionId.TryParse("MyObjectBuilder_HumanoidBot/HH_Crew_Vanilla", out id), "the bot id parses");
            var at = new Vector3D(0, 0, 3000);
            m_characterId = spawner.SpawnBot(id, at, Vector3D.Forward, Vector3D.Up, "Scenario Mercenary", null, "HH_GuardLight", null, null, 0);
            if (!Check(m_characterId != 0, "SpawnBot returned a character"))
            {
                foreach (var line in GameLogLines("SpawnBot:"))
                    Log(line.Trim());
                yield break;
            }

            yield return 600;
            var character = MyEntities.GetEntityById(m_characterId) as MyCharacter;
            if (!Check(character != null && !character.MarkedForClose, "the character still exists after 600 frames"))
                yield break;
            Check(!character.IsDead, "it is alive (health " + (character.StatComp?.Health?.Value ?? -1) + ")");
            var bot = FindBot(m_characterId);
            if (Check(bot != null, "a bot drives it"))
            {
                Check(bot.BotDefinition.Id.SubtypeName == "HH_Crew_Vanilla", "bot definition " + bot.BotDefinition.Id.SubtypeName);
                Log("behaviour " + bot.BotDefinition.BehaviorType + "/" + bot.BehaviorSubtypeName + ", actions " + bot.BotActions?.GetType().Name);
            }
        }

        public override void Cleanup()
        {
            Despawn(m_characterId);
        }

        /// <summary>
        /// Removes a scenario's bot the way vanilla does. Closing only its character leaves a "dead" bot that vanilla
        /// removes later (MyAgentBot.HandleDeadBot), and that removal took a later scenario's bot with it.
        /// </summary>
        internal static void Despawn(long characterId)
        {
            if (characterId == 0)
                return;
            var bot = FindBot(characterId);
            if (bot?.Player != null)
            {
                MyAIComponent.Static.RemoveBot(bot.Player.Id, removeCharacter: true);
                return;
            }

            var character = MyEntities.GetEntityById(characterId) as MyCharacter;
            if (character != null && !character.MarkedForClose)
                character.Close();
        }

        internal static MyAgentBot FindBot(long characterId)
        {
            foreach (var pair in MyAIComponent.Static.Bots.GetAllBots())
            {
                var agent = pair.Value as MyAgentBot;
                if (agent?.AgentEntity != null && agent.AgentEntity.EntityId == characterId)
                    return agent;
            }

            return null;
        }
    }
}
