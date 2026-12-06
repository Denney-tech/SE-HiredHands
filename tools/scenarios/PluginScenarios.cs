using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HiredHands.Core;
using Sandbox.Game.AI;
using Sandbox.ModAPI;
using SEOfflineServer;

namespace HiredHands.Scenarios
{
    /// <summary>The plugin's behaviour is registered with the server's own bot factory (Magnetar, not SE Offline).</summary>
    public sealed class PluginRegistersBehaviour : Scenario
    {
        public const string BehaviourType = "HiredHandsCrew";

        public override IEnumerable<int> Run()
        {
            var factory = MyAIComponent.BotFactory;
            if (!Check(factory != null, "the session has a bot factory"))
                yield break;
            var field = typeof(MyBotFactoryBase).GetField("m_botDataByBehaviorType", BindingFlags.Instance | BindingFlags.NonPublic);
            var byType = (IDictionary)field.GetValue(factory);
            Check(byType.Contains(BehaviourType), "behaviour type " + BehaviourType + " is registered (" + factory.GetType().Name + ")");
            Check(GameLogLines("Registered the " + BehaviourType + " bot behaviour").Count == 1, "the plugin registered it once");
        }
    }

    /// <summary>
    /// Both halves of the mod/plugin handshake on the real server: the mod logged that it found the plugin, and the
    /// plugin answers a fresh Hello with a matching Ack.
    /// </summary>
    public sealed class PluginHandshake : Scenario
    {
        private readonly List<PluginMessage> m_acks = new List<PluginMessage>();

        private bool m_registered;

        public override int MaxFrames => 1800;

        public override IEnumerable<int> Run()
        {
            List<string> found = null;
            while (Frame < 1200)
            {
                found = GameLogLines("[Hired Hands] Server plugin found:");
                if (found.Count > 0)
                    break;
                yield return 30;
            }

            if (Check(found != null && found.Count > 0, "the mod found the plugin"))
            {
                Log(found[0].Trim());
                Check(found[0].Contains("protocol " + PluginProtocol.Version + ","), "it reports protocol " + PluginProtocol.Version);
            }

            var errors = GameLogLines("[Hired Hands] ERROR");
            Check(errors.Count == 0, "the mod logged no errors");
            foreach (var line in errors)
                Log(line.Trim());

            MyAPIGateway.Utilities.RegisterMessageHandler(PluginProtocol.ToModChannel, OnToMod);
            m_registered = true;
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Hello());
            int start = Frame;
            while (m_acks.Count == 0 && Frame - start < 60)
                yield return 1;
            if (Check(m_acks.Count > 0, "the plugin answered a Hello within 60 frames"))
            {
                Check(m_acks[0].ProtocolVersion == PluginProtocol.Version, "Ack protocol " + m_acks[0].ProtocolVersion);
                Check(!string.IsNullOrEmpty(m_acks[0].PluginVersion), "Ack names plugin version " + m_acks[0].PluginVersion);
            }
        }

        public override void Cleanup()
        {
            if (m_registered)
                MyAPIGateway.Utilities.UnregisterMessageHandler(PluginProtocol.ToModChannel, OnToMod);
        }

        private void OnToMod(object payload)
        {
            var message = PluginProtocol.Parse(payload);
            if (message.Kind == PluginMessageKind.Ack)
                m_acks.Add(message);
        }
    }
}
