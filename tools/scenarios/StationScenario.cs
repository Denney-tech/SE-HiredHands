using System;
using System.Collections.Generic;
using System.Reflection;
using HiredHands.Core;
using Sandbox.Game.AI;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.GameSystems;
using Sandbox.Game.SessionComponents;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using SEOfflineServer;
using VRage.Game;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// Shared set-up for scenarios on the test station: one HH_Crew bot, its assignment (the station's button panel
    /// as post, its bed as bed), and the plugin's Event reports. <see cref="Walk"/> samples the bot's position so a
    /// scenario can tell walking from teleporting.
    /// </summary>
    public abstract class StationScenario : Scenario
    {
        protected readonly List<PluginMessage> Events = new List<PluginMessage>();

        private bool m_registered;

        private long m_characterId;

        private Vector3D m_lastPosition;

        protected TestStation Station { get; private set; }

        protected MyCharacter Character { get; private set; }

        protected MyAgentBot Bot { get; private set; }

        protected long Identity { get; private set; }

        /// <summary>Largest move between two 5-frame samples, ignoring getting into or out of a seat.</summary>
        protected double LargestStep { get; private set; }

        /// <summary>The test player who owns the station (<see cref="SetUpOwnedStation"/>), or null.</summary>
        protected IMyIdentity Founder { get; private set; }

        /// <summary>
        /// A player's faction (tag <paramref name="tag"/>), the station owned by its founder with faction share and the
        /// bot a member, spawned at (0,1,-3). The founder can have all research.
        /// </summary>
        protected IEnumerable<int> SetUpOwnedStation(Vector3D at, string tag, bool allResearch = false)
        {
            Founder = MySession.Static.Players.CreateNewIdentity("HH Test Player " + tag);
            if (allResearch)
                MySessionComponentResearch.Static.DebugUnlockAllResearch(Founder.IdentityId);
            // Faction names must be unique in the world, like tags.
            MyAPIGateway.Session.Factions.CreateFaction(Founder.IdentityId, tag, "HH Faction " + tag, string.Empty, string.Empty, MyFactionTypes.PlayerMade);
            yield return 10;
            foreach (var w in SetUp(at, new Vector3I(0, 1, -3), factionTag: tag))
                yield return w;
            if (!Ready)
                yield break;
            ((IMyCubeGrid)Station.Grid).ChangeGridOwnership(Founder.IdentityId, MyOwnershipShareModeEnum.Faction);
            yield return 5;
        }

        /// <summary>Spawns the station at <paramref name="at"/> and the bot standing on <paramref name="spawnCell"/>'s floor.</summary>
        protected IEnumerable<int> SetUp(Vector3D at, Vector3I spawnCell, Vector3I? cage = null, string factionTag = null)
        {
            MyAPIGateway.Utilities.RegisterMessageHandler(PluginProtocol.ToModChannel, OnToMod);
            m_registered = true;

            // The test server has no players, so the game removes every bot every 2 minutes; keep crew through it.
            if (!Check(PluginSettings.Set("KeepCrewWhenNobodyOnline", true), "the plugin keeps crew on a server with nobody online"))
                yield break;
            Station = TestStation.Spawn(at, cage, AddBlocks);
            if (!Check(Station.Panel != null && Station.Bed != null, "the test station has its button panel and bed"))
                yield break;
            yield return 30;
            for (int i = 0; i < 120 && !Station.Assembler.IsWorking; i += 10)
                yield return 10;
            if (!Check(Station.Assembler.IsWorking, "the station is powered (its assembler works)"))
                yield break;

            IMyNPCSpawnerSessionComponent spawner;
            MyAPIGateway.Session.TryGetComponentByInterfaceType(out spawner);
            MyDefinitionId id;
            MyDefinitionId.TryParse("MyObjectBuilder_HumanoidBot/HH_Crew", out id);
            var matrix = Station.Grid.WorldMatrix;
            m_characterId = spawner.SpawnBot(id, Station.FloorSpot(spawnCell), matrix.Forward, matrix.Up, "Scenario Crew", factionTag, "NpcCombatWeaponsMedium", null, null, 0);
            if (!Check(m_characterId != 0, "the crew bot spawned on the station floor"))
                yield break;
            yield return 1;
            Bot = MercenaryBotLives.FindBot(m_characterId);
            Character = MyEntities.GetEntityById(m_characterId) as MyCharacter;
            if (!Check(Bot != null && Character != null, "a bot drives it"))
                yield break;
            Identity = Bot.Player.Identity.IdentityId;

            // Until the scenario assigns it, an idle assignment keeps the bot through the game's 2-minute removal pass.
            KeepStandIn(Identity);
            m_lastPosition = Character.PositionComp.GetPosition();
            Current = this;
            Character.OnMarkForClose += OnCharacterClosing;
            if (!s_damageHooked)
            {
                s_damageHooked = true;
                MyAPIGateway.Session.DamageSystem.RegisterBeforeDamageHandler(0, OnDamage);
            }
        }

        /// <summary>The running station scenario, for the damage log (the damage system has no unregister).</summary>
        private static StationScenario Current;

        private static bool s_damageHooked;

        /// <summary>Logs every hit on the scenario's bot, so a death has a cause in the results.</summary>
        private static void OnDamage(object target, ref MyDamageInformation info)
        {
            var scenario = Current;
            if (scenario == null || scenario.m_characterId == 0 || !(target is IMyCharacter c) || c.EntityId != scenario.m_characterId)
                return;
            var attacker = MyEntities.GetEntityById(info.AttackerId);
            scenario.Log("the bot took " + info.Amount.ToString("0.0") + " " + info.Type + " damage from " +
                (attacker == null ? info.AttackerId.ToString() : attacker.GetType().Name + " " + attacker.DisplayName) + " at frame " + scenario.Frame);
        }

        protected bool Ready => Character != null && Identity != 0;

        /// <summary>Blocks a scenario adds to the test station before it spawns.</summary>
        protected virtual void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
        }

        private bool m_cleaningUp;

        /// <summary>Set by a scenario that has the game remove its bot, so the close isn't logged as unexpected.</summary>
        protected bool ExpectRemoval { get; set; }

        /// <summary>Logs who closes the bot when the scenario didn't, so an unexpected removal has a cause.</summary>
        private void OnCharacterClosing(VRage.Game.Entity.MyEntity entity)
        {
            if (m_cleaningUp || ExpectRemoval)
                return;
            Log("the bot's character was closed at frame " + Frame + " by:" + Environment.NewLine + Environment.StackTrace);
            var lastTick = typeof(MyEnvironmentBotSpawningSystem).GetField("m_lastSpawnEventTimeInMs", BindingFlags.Instance | BindingFlags.NonPublic);
            if (MyEnvironmentBotSpawningSystem.Static != null && lastTick != null)
                Log("MyEnvironmentBotSpawningSystem last removed distant bots " +
                    (Sandbox.MySandboxGame.TotalGamePlayTimeInMilliseconds - (int)lastTick.GetValue(MyEnvironmentBotSpawningSystem.Static)) + " ms ago");
        }

        public override void Cleanup()
        {
            m_cleaningUp = true;
            if (Current == this)
                Current = null;
            if (m_registered)
                MyAPIGateway.Utilities.UnregisterMessageHandler(PluginProtocol.ToModChannel, OnToMod);
            MercenaryBotLives.Despawn(m_characterId);
            foreach (var id in m_extraCrew)
                MercenaryBotLives.Despawn(id);
            Station?.Close();
        }

        private readonly List<long> m_extraCrew = new List<long>();

        /// <summary>Spawns another HH_Crew bot on <paramref name="spawnCell"/>'s floor (cleaned up with the
        /// scenario); its character id, or 0. Its bot exists a frame later (<see cref="IdentityOf"/>).</summary>
        protected long SpawnCrew(Vector3I spawnCell, string name, string factionTag = null)
        {
            IMyNPCSpawnerSessionComponent spawner;
            MyAPIGateway.Session.TryGetComponentByInterfaceType(out spawner);
            MyDefinitionId id;
            MyDefinitionId.TryParse("MyObjectBuilder_HumanoidBot/HH_Crew", out id);
            var matrix = Station.Grid.WorldMatrix;
            long characterId = spawner.SpawnBot(id, Station.FloorSpot(spawnCell), matrix.Forward, matrix.Up, name, factionTag, "NpcCombatWeaponsMedium", null, null, 0);
            if (characterId != 0)
                m_extraCrew.Add(characterId);
            return characterId;
        }

        /// <summary>
        /// Gives a bot an assignment no tree branch acts on (no grid, activity "Off"), so it idles, and the game's
        /// 2-minute pass on this player-less server keeps it as crew. Station bots get one at spawn, stand-ins for a
        /// player (a leader, a foe) too.
        /// </summary>
        internal static void KeepStandIn(long identity)
        {
            var a = new Assignment { IdentityId = identity, CrewId = "stand-in-" + identity, Role = CrewRole.Security, Activity = "Off" };
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));
        }

        /// <summary>The identity of the bot driving a character, or 0.</summary>
        protected static long IdentityOf(long characterId)
        {
            return MercenaryBotLives.FindBot(characterId)?.Player?.Identity?.IdentityId ?? 0;
        }

        /// <summary>Assigns another crew member (its events land in <see cref="Events"/> too).</summary>
        protected void AssignCrew(long identity, string activity, CrewRole role, long postId, int tier = 0)
        {
            var a = new Assignment
            {
                IdentityId = identity, CrewId = "scenario-" + identity, Role = role, Tier = tier, GridId = Station.Grid.EntityId, Activity = activity,
                PostId = postId, BedId = Station.Bed.EntityId,
            };
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));
        }

        /// <summary>Puts a crew member in <paramref name="leader"/>'s squad with an order (no post or bed; the grid is the
        /// leader's, as the mod publishes it, or none).</summary>
        protected void AssignSquad(long identity, long leader, SquadOrder order, Vector3D hold = default(Vector3D), long target = 0,
            SquadOrder resume = SquadOrder.None, CrewRole role = CrewRole.Mercenary, long grid = 0)
        {
            if (identity == Identity)
                Events.Clear();
            var a = new Assignment
            {
                IdentityId = identity, CrewId = "scenario-" + identity, Role = role, LeaderIdentityId = leader, Order = order,
                HoldX = hold.X, HoldY = hold.Y, HoldZ = hold.Z, TargetEntityId = target, ResumeOrder = resume, GridId = grid,
            };
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));
        }

        protected void Assign(string activity, CrewRole role = CrewRole.Security, int tier = 0)
        {
            Events.Clear();
            var a = new Assignment
            {
                IdentityId = Identity, CrewId = "scenario", Role = role, Tier = tier, GridId = Station.Grid.EntityId, Activity = activity,
                PostId = Station.Panel.EntityId, BedId = Station.Bed.EntityId,
            };
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));
        }

        /// <summary>Waits until <paramref name="done"/> or <paramref name="frames"/> pass, sampling every 5 frames.</summary>
        protected IEnumerable<int> Walk(Func<bool> done, int frames)
        {
            bool seated = Character.Parent != null;
            if (Frame - m_lastSampleFrame > 5)
                m_lastPosition = Character.PositionComp.GetPosition(); // the scenario waited in between: not one step
            for (int i = 0; i < frames && !done(); i += 5)
            {
                yield return 5;
                m_lastSampleFrame = Frame;
                var position = Character.PositionComp.GetPosition();
                bool nowSeated = Character.Parent != null;
                double step = Vector3D.Distance(position, m_lastPosition);
                if (nowSeated == seated)
                    LargestStep = Math.Max(LargestStep, step);
                if (step > 1.0 && m_jumpsLogged++ < 3)
                    Log("jump of " + step.ToString("0.00") + " m at frame " + Frame + " from " + Format(m_lastPosition) + " to " + Format(position) +
                        (nowSeated == seated ? "" : " (seat change)") + ", parent " + (Character.Parent?.DisplayName ?? "none"));
                seated = nowSeated;
                m_lastPosition = position;
            }
        }

        private int m_jumpsLogged;

        private int m_lastSampleFrame;

        private static string Format(Vector3D v)
        {
            return "(" + v.X.ToString("0.0") + ", " + v.Y.ToString("0.0") + ", " + v.Z.ToString("0.0") + ")";
        }

        /// <summary>Forgets the last position, after the scenario itself moved the bot or its grid.</summary>
        protected void ResetSampling()
        {
            m_lastPosition = Character.PositionComp.GetPosition();
        }

        /// <summary>Puts items into the bot's own inventory, as the mod will at spawn.</summary>
        protected void Give(MyObjectBuilder_PhysicalObject item, int amount)
        {
            Character.GetInventory().AddItems(amount, item);
        }

        protected int Count(MyDefinitionId item)
        {
            return (int)Character.GetInventory().GetItemAmount(item);
        }

        protected int CargoCount(MyDefinitionId item)
        {
            return (int)Station.Cargo.GetInventory(0).GetItemAmount(item);
        }

        protected bool Has(string name)
        {
            return Events.Exists(e => e.IdentityId == Identity && e.EventName == name);
        }

        protected PluginMessage Find(string name)
        {
            return Events.Find(e => e.IdentityId == Identity && e.EventName == name);
        }

        protected double DistanceToPanel()
        {
            return Vector3D.Distance(Character.PositionComp.GetPosition(), Station.Panel.PositionComp.WorldAABB.Center);
        }

        private void OnToMod(object payload)
        {
            var message = PluginProtocol.Parse(payload);
            if (message.Kind == PluginMessageKind.Event)
                Events.Add(message);
        }
    }
}
