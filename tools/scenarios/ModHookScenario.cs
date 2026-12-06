using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Common.ObjectBuilders;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// Scenarios that drive the mod's own server through its scenario hook (<see cref="TestHooks"/>, switched on by
    /// Run-Scenarios.ps1's Settings.xml): hire, send requests as the station's founder, read the mod's log, and see
    /// what the mod tells the plugin (it listens on the plugin's channel too). The station gets a survival kit.
    /// </summary>
    public abstract class ModHookScenario : StationScenario
    {
        protected static readonly Vector3I KitCell = new Vector3I(2, 1, 3);

        /// <summary>What the mod last told the plugin about each identity.</summary>
        private readonly Dictionary<long, Assignment> m_told = new Dictionary<long, Assignment>();

        private readonly List<string> m_hired = new List<string>();

        private bool m_listening;

        private int m_logMark;

        /// <summary>Identities the mod told the plugin to forget.</summary>
        protected HashSet<long> Forgotten { get; } = new HashSet<long>();

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_SurvivalKit(), "SurvivalKitLarge", KitCell));
        }

        /// <summary>The owned station with its survival kit working, the hook on, and listening to the plugin channel.</summary>
        protected IEnumerable<int> SetUpHooked(Vector3D at, string tag)
        {
            foreach (var w in SetUpOwnedStation(at, tag))
                yield return w;
            if (!Ready)
                yield break;
            if (!Check(GameLogLines("[Hired Hands] Scenario hooks are on").Count > 0, "the mod's server accepts scenario hooks (Run-Scenarios' Settings.xml reached its world storage)"))
                yield break;

            if (!Check(Kit != null && Kit.IsWorking, "the survival kit works"))
                yield break;

            MyAPIGateway.Utilities.RegisterMessageHandler(PluginProtocol.ToPluginChannel, OnToPlugin);
            m_listening = true;
            Hooked = true;
        }

        /// <summary>Whether <see cref="SetUpHooked"/> got everything ready.</summary>
        protected bool Hooked { get; private set; }

        protected IMyFunctionalBlock Kit => Station.Grid.GetCubeBlock(KitCell)?.FatBlock as IMyFunctionalBlock;

        public override void Cleanup()
        {
            if (m_listening)
                MyAPIGateway.Utilities.UnregisterMessageHandler(PluginProtocol.ToPluginChannel, OnToPlugin);
            foreach (var name in m_hired)
            {
                var b = Body(name);
                if (b != null)
                    MercenaryBotLives.Despawn(b.EntityId);
            }

            base.Cleanup();
        }

        protected Assignment Told(long identity)
        {
            Assignment a;
            return m_told.TryGetValue(identity, out a) ? a : null;
        }

        protected static double DayNow()
        {
            double minutes = MyAPIGateway.Session.SessionSettings.SunRotationIntervalMinutes;
            return Routine.DayFraction(MyAPIGateway.Session.ElapsedPlayTime.TotalSeconds, minutes > 0 ? minutes : 120);
        }

        /// <summary>A watch that is on Duty now.</summary>
        protected static int DutyWatch()
        {
            for (int w = 0; w < Routine.Watches; w++)
            {
                if (Routine.ActivityAt(DayNow(), w) == Routine.Duty)
                    return w;
            }

            return 0;
        }

        protected static IMyCharacter Body(string name)
        {
            var found = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(found, e => e is IMyCharacter && !e.MarkedForClose && e.DisplayName == name && !((IMyCharacter)e).IsDead);
            return found.FirstOrDefault() as IMyCharacter;
        }

        protected void Send(Request q)
        {
            SendAs(Founder.IdentityId, q);
        }

        /// <summary>A request as another faction member, such as the station bot standing in for a squad leader.</summary>
        protected void SendAs(long identity, Request q)
        {
            MyAPIGateway.Utilities.SendModMessage(TestHooks.Channel, TestHooks.AsPlayer(identity, q));
        }

        /// <summary>Hires for the founder through the hook; the crew id from the mod's log, or null.</summary>
        protected string Hire(CrewRole role, string name, int tier = 0)
        {
            MyAPIGateway.Utilities.SendModMessage(TestHooks.Channel, TestHooks.Hire(Founder.IdentityId, role, tier, name));
            m_hired.Add(name);
            string prefix = "Hook: hired " + name + " as ";
            var line = GameLogLines(prefix).LastOrDefault();
            if (line == null)
            {
                Log("hire of " + name + ": " + string.Join(" | ", GameLogLines("Hook: hire")));
                return null;
            }

            string id = line.Substring(line.IndexOf(prefix, System.StringComparison.Ordinal) + prefix.Length).TrimEnd('.', ' ');
            Log("hired " + name + " as " + id);
            return id;
        }

        protected void Mark()
        {
            m_logMark = GameLogLines("[Hired Hands]").Count;
        }

        /// <summary>Whether a Hired Hands line since the last <see cref="Mark"/> contains the text.</summary>
        protected bool Logged(string text)
        {
            return GameLogLines("[Hired Hands]").Skip(m_logMark).Any(l => l.Contains(text));
        }

        protected static string LastReply()
        {
            return GameLogLines("[Hired Hands] Reply: ").LastOrDefault()?.Trim() ?? "no reply";
        }

        protected IEnumerable<int> WaitFor(string text, int frames)
        {
            for (int i = 0; i < frames && !Logged(text); i += 20)
                yield return 20;
        }

        private void OnToPlugin(object payload)
        {
            var m = PluginProtocol.Parse(payload);
            if (m.Kind == PluginMessageKind.Assign && m.Assignment != null)
                m_told[m.Assignment.IdentityId] = m.Assignment;
            else if (m.Kind == PluginMessageKind.Forget)
                Forgotten.Add(m.IdentityId);
        }
    }
}
