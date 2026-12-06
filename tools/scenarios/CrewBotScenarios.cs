using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.ModAPI;
using SEOfflineServer;
using VRage.Game;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// A HiredHandsCrew bot (the mod's HH_Crew, tree HHCrew) runs the plugin's actions on the server:
    /// without an assignment it reports "no-assignment"; after an Engineer assignment arrives over the protocol it
    /// reports "role-engineer". Both reports travel back to the mod's channel as Event messages.
    /// </summary>
    public sealed class CrewBotRunsPluginActions : Scenario
    {
        private readonly List<PluginMessage> m_events = new List<PluginMessage>();

        private long m_characterId;

        private bool m_registered;

        public override int MaxFrames => 2400;

        public override IEnumerable<int> Run()
        {
            MyAPIGateway.Utilities.RegisterMessageHandler(PluginProtocol.ToModChannel, OnToMod);
            m_registered = true;

            IMyNPCSpawnerSessionComponent spawner;
            MyAPIGateway.Session.TryGetComponentByInterfaceType(out spawner);
            MyDefinitionId id;
            MyDefinitionId.TryParse("MyObjectBuilder_HumanoidBot/HH_Crew", out id);
            m_characterId = spawner.SpawnBot(id, new Vector3D(0, 20, 3000), Vector3D.Forward, Vector3D.Up, "Scenario Crew", null, "NpcCombatWeaponsMedium", null, null, 0);
            if (!Check(m_characterId != 0, "SpawnBot returned an HH_Crew character"))
            {
                foreach (var line in GameLogLines("SpawnBot:"))
                    Log(line.Trim());
                yield break;
            }

            yield return 1;
            var bot = MercenaryBotLives.FindBot(m_characterId);
            if (!Check(bot != null, "a bot drives it"))
                yield break;
            Check(bot.BotDefinition.BehaviorType == "HiredHandsCrew", "behaviour type " + bot.BotDefinition.BehaviorType);
            Check(bot.BotActions != null && bot.BotActions.GetType().Name == "HiredHandsCrewActions", "actions class " + bot.BotActions?.GetType().Name);
            Check(bot.BehaviorSubtypeName == "HHCrew", "tree " + bot.BehaviorSubtypeName);
            long identity = bot.Player.Identity.IdentityId;

            foreach (var wait in WaitForEvent(identity, "no-assignment", 600))
                yield return wait;
            Check(Has(identity, "no-assignment"), "the tree reported no-assignment");

            var assignment = new Assignment { IdentityId = identity, CrewId = "scenario", Role = CrewRole.Engineer, Tier = 0 };
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(assignment));
            foreach (var wait in WaitForEvent(identity, "role-engineer", 600))
                yield return wait;
            Check(Has(identity, "role-engineer"), "after an Engineer assignment the tree reported role-engineer");

            yield return 120;
            int reports = m_events.FindAll(e => e.IdentityId == identity && e.EventName == "role-engineer").Count;
            Check(reports == 1, "role-engineer was reported once, not every tick (" + reports + ")");

            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Forget(identity));
        }

        public override void Cleanup()
        {
            if (m_registered)
                MyAPIGateway.Utilities.UnregisterMessageHandler(PluginProtocol.ToModChannel, OnToMod);
            MercenaryBotLives.Despawn(m_characterId);
        }

        private IEnumerable<int> WaitForEvent(long identity, string name, int frames)
        {
            for (int i = 0; i < frames && !Has(identity, name); i += 10)
                yield return 10;
        }

        private bool Has(long identity, string name)
        {
            return m_events.Exists(e => e.IdentityId == identity && e.EventName == name);
        }

        private void OnToMod(object payload)
        {
            var message = PluginProtocol.Parse(payload);
            if (message.Kind == PluginMessageKind.Event)
                m_events.Add(message);
        }
    }
}
