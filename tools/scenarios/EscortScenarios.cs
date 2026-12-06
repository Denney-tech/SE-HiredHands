using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.Game.ModAPI.Interfaces;
using VRage.Utils;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>Escort helpers: a member's assignment as the mod publishes it.</summary>
    public abstract class EscortScenario : SquadScenario
    {
        protected void AssignEscort(long identity, EscortRank rank, EscortPatrol patrol, int index, int count, CrewRole role = CrewRole.Mercenary)
        {
            if (identity == Identity)
                Events.Clear();
            var a = new Assignment
            {
                IdentityId = identity, CrewId = "escort-" + identity, Role = role, Tier = 1, GridId = Station.Grid.EntityId, VipIdentityId = LeaderIdentity,
                EscortRank = rank, Patrol = patrol, PatrolIndex = index, PatrolCount = count,
            };
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));
        }

        protected void GiveRifle()
        {
            var inventory = Character.GetInventory();
            foreach (var item in inventory.GetItems().ToList())
            {
                if (item.Content.SubtypeName.Contains("Pistol"))
                    inventory.RemoveItems(item.ItemId);
            }

            Give(new MyObjectBuilder_PhysicalGunObject { SubtypeName = "AutomaticRifleItem" }, 1);
            Give(new MyObjectBuilder_AmmoMagazine { SubtypeName = "NATO_5p56x45mm" }, 4);
        }
    }

    /// <summary>
    /// An escort leader on the perimeter walks out to the edge of the VIP's station and on around it; when a hostile
    /// comes near the VIP it calls the contact ("escort-contact", naming it) and rushes it until it is down.
    /// </summary>
    public sealed class EscortPatrolsAndRushes : EscortScenario
    {
        public override int MaxFrames => 5000;

        public override IEnumerable<int> Run()
        {
            var factions = MyAPIGateway.Session.Factions;
            var founder = Sandbox.Game.World.MySession.Static.Players.CreateNewIdentity("HH Test Raider");
            factions.CreateFaction(founder.IdentityId, "HEX", "HH Faction HEX", string.Empty, string.Empty, MyFactionTypes.PlayerMade);
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 6800), "HEB"))
                yield return w;
            if (!Ready)
                yield break;
            var ours = factions.TryGetFactionByTag("HEB");
            var theirs = factions.TryGetFactionByTag("HEX");
            if (!Check(ours != null && theirs != null, "two factions"))
                yield break;
            factions.DeclareWar(ours.FactionId, theirs.FactionId);
            foreach (var w in SpawnLeader(new Vector3I(0, 1, 0), "HEB"))
                yield return w;
            if (Leader == null)
                yield break;
            MoveLeader(new Vector3I(0, 1, 0));
            GiveRifle();
            yield return 10;
            AssignEscort(Identity, EscortRank.Leader, EscortPatrol.Perimeter, 0, 1);

            var vip = Leader.PositionComp.GetPosition();
            foreach (var w in Walk(() => Distance(Character, vip) >= 6, 900))
                yield return w;
            if (!Check(Distance(Character, vip) >= 6, "it walked out to the perimeter (" + Distance(Character, vip).ToString("0.0") + " m from the VIP, frame " + Frame + ")"))
                yield break;
            var first = Character.PositionComp.GetPosition();
            foreach (var w in Walk(() => Distance(Character, first) >= 4 && Distance(Character, vip) >= 5, 1500))
                yield return w;
            Check(Distance(Character, first) >= 4 && Distance(Character, vip) >= 5, "and on around it (" + Distance(Character, first).ToString("0.0") + " m on, frame " + Frame + ")");

            long foeCharacter = SpawnCrew(new Vector3I(-3, 1, -3), "Scenario Raider", "HEX");
            yield return 2;
            var foe = MyEntities.GetEntityById(foeCharacter) as MyCharacter;
            if (!Check(foe != null, "a raider appears 10 m from the VIP"))
                yield break;
            KeepStandIn(IdentityOf(foeCharacter));
            foreach (var w in Walk(() => Has("escort-contact"), 300))
                yield return w;
            Check(Find("escort-contact")?.Detail.Contains("Scenario Raider") == true, "the leader called the contact, naming it (frame " + Frame + ")");
            foreach (var w in Walk(() => foe.IsDead, 2400))
                yield return w;
            Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
            Check(foe.IsDead, "and the raider is down (frame " + Frame + ")");
        }
    }

    /// <summary>The close guard keeps to its spot beside the VIP, and moves with the VIP.</summary>
    public sealed class EscortCloseGuardStays : EscortScenario
    {
        public override int MaxFrames => 3000;

        private Vector3D Spot()
        {
            var m = Leader.WorldMatrix;
            var forward = Vector3D.Normalize(Vector3D.Reject(m.Forward, m.Up));
            var side = Vector3D.Cross(forward, m.Up);
            return m.Translation + (side * 2) - forward;
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 7200), "HEC"))
                yield return w;
            if (!Ready)
                yield break;
            foreach (var w in SpawnLeader(new Vector3I(-2, 1, 0), "HEC"))
                yield return w;
            if (Leader == null)
                yield break;
            MoveLeader(new Vector3I(-2, 1, 0));
            AssignEscort(Identity, EscortRank.Member, EscortPatrol.Close, 0, 1, CrewRole.Security);
            foreach (var w in Walk(() => Distance(Character, Spot()) <= 1.5, 900))
                yield return w;
            Check(Distance(Character, Spot()) <= 1.5, "the close guard stands beside the VIP (" + Distance(Character, Spot()).ToString("0.0") + " m off its spot)");
            MoveLeader(new Vector3I(2, 1, -3));
            foreach (var w in Walk(() => Distance(Character, Spot()) <= 1.5, 900))
                yield return w;
            Check(Distance(Character, Spot()) <= 1.5, "and moved with the VIP (frame " + Frame + ")");
            Check(!Has("teleported"), "on foot");
        }
    }

    /// <summary>A squad medic treats a hurt crew member of an allied faction standing near it, not only its own squad.</summary>
    public sealed class SquadMedicTreatsAlly : EscortScenario
    {
        public override int MaxFrames => 4000;

        public override IEnumerable<int> Run()
        {
            var factions = MyAPIGateway.Session.Factions;
            var founder = Sandbox.Game.World.MySession.Static.Players.CreateNewIdentity("HH Test Ally");
            factions.CreateFaction(founder.IdentityId, "HEY", "HH Faction HEY", string.Empty, string.Empty, MyFactionTypes.PlayerMade);
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 7600), "HED"))
                yield return w;
            if (!Ready)
                yield break;
            var ours = factions.TryGetFactionByTag("HED");
            var theirs = factions.TryGetFactionByTag("HEY");
            if (!Check(ours != null && theirs != null, "two factions"))
                yield break;
            // Allies are the same faction or Friends; peace alone makes factions Neutral. Two player factions compare by
            // their faction relation, which the reputation between them sets (the game's economy: the top is Friends).
            factions.SetReputation(ours.FactionId, theirs.FactionId, 1500);
            yield return 5;
            Check(factions.GetRelationBetweenFactions(ours.FactionId, theirs.FactionId) == MyRelationsBetweenFactions.Friends, "the factions are allied");
            foreach (var w in SpawnLeader(new Vector3I(-2, 1, -2), "HED"))
                yield return w;
            long allyCharacter = SpawnCrew(new Vector3I(2, 1, 1), "Scenario Ally", "HEY");
            yield return 2;
            var ally = MyEntities.GetEntityById(allyCharacter) as MyCharacter;
            if (!Check(Leader != null && ally?.StatComp != null, "an allied crew member stands near the squad"))
                yield break;
            KeepStandIn(IdentityOf(allyCharacter));
            ally.StatComp.DoDamage((float)((ally.StatComp.HealthRatio - 0.3) * ally.StatComp.Health.MaxValue));
            Give(new MyObjectBuilder_ConsumableItem { SubtypeName = "Medkit" }, 2);
            AssignSquad(Identity, LeaderIdentity, SquadOrder.Follow, role: CrewRole.Medic, grid: Station.Grid.EntityId);
            foreach (var w in Walk(() => Has("treated"), 3000))
                yield return w;
            Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
            Check(Find("treated")?.Detail.Contains("Scenario Ally") == true, "the squad medic treated the ally (frame " + Frame + ")");
        }
    }

    /// <summary>
    /// An escort through the mod's server, the station bot standing in for the VIP: a Sergeant leads it and recruits
    /// two fighters from reserve at the kit near the VIP, splits them (one close guard, two on the perimeter), and is
    /// reported by /hh squad. Killed, it is replaced by the other Sergeant; stood down, the escort goes back to reserve.
    /// </summary>
    public sealed class EscortFormsThroughTheMod : ModHookScenario
    {
        public override int MaxFrames => 4000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpHooked(new Vector3D(5000, 0, 5000), "HEA"))
                yield return w;
            if (!Hooked)
                yield break;
            long vip = Identity;
            string lea = Hire(CrewRole.Security, "Lea Sergeant", 1);
            string sid = Hire(CrewRole.Security, "Sid Second", 1);
            string mo = Hire(CrewRole.Mercenary, "Mo Merc", 0);
            if (!Check(lea != null && sid != null && mo != null, "a Sergeant, a second Sergeant and a Mercenary were hired"))
                yield break;

            Mark();
            SendAs(vip, new Request { Kind = RequestKind.Escort, CrewId = lea });
            yield return 30;
            Check(LastReply().Contains("Lea Sergeant leads your escort"), "the Sergeant leads the escort (" + LastReply() + ")");
            foreach (var w in WaitFor("Mo Merc joined Lea Sergeant's escort.", 900))
                yield return w;
            Check(Logged("Sid Second joined Lea Sergeant's escort.") && Logged("Mo Merc joined Lea Sergeant's escort."), "it recruited both from reserve");
            yield return 300;
            var bodies = new[] { "Lea Sergeant", "Sid Second", "Mo Merc" }.Select(Body).ToList();
            if (!Check(bodies.All(b => b != null), "all three are out"))
                yield break;
            var told = bodies.Select(b => Told(IdentityOf(b.EntityId))).ToList();
            Check(told.All(t => t != null && t.VipIdentityId == vip), "the plugin was told whom they escort");
            Check(told.Count(t => t.Patrol == EscortPatrol.Close) == 1 && told.Count(t => t.Patrol == EscortPatrol.Perimeter) == 2,
                "one close guard, two on the perimeter (" + string.Join(", ", told.Select(t => t?.Patrol.ToString() ?? "-")) + ")");
            Check(told[0].EscortRank == EscortRank.Leader && told[1].EscortRank == EscortRank.Member, "the Sergeant leads, the others are members");

            SendAs(vip, new Request { Kind = RequestKind.SquadStatus });
            yield return 5;
            Check(LastReply().Contains("Your escort (Lea Sergeant leading, 3)"), "/hh squad reports the escort (" + LastReply() + ")");

            Mark();
            ((IMyDestroyableObject)bodies[0]).DoDamage(10000, MyStringHash.GetOrCompute("Bullet"), true);
            foreach (var w in WaitFor("Sid Second took over", 600))
                yield return w;
            Check(Logged("Sid Second took over"), "the leader killed, the other Sergeant took over");
            yield return 130;
            Check(Told(IdentityOf(bodies[1].EntityId))?.EscortRank == EscortRank.Leader, "and the plugin was told");

            Mark();
            SendAs(vip, new Request { Kind = RequestKind.StandDownEscort });
            yield return 30;
            Check(LastReply().Contains("Sid Second goes back to reserve.") && LastReply().Contains("Mo Merc goes back to reserve."),
                "stood down, the escort went back to reserve (" + LastReply() + ")");
        }
    }
}
