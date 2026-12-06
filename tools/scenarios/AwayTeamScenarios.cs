using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Utils;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// A Medic in a squad told to attack: support roles don't go on the attack (user, 2026-11-27), so it keeps
    /// following its leader and leaves the target alone. The target is neutral, so nothing but the order would send a
    /// bot after it.
    /// </summary>
    public sealed class SupportSquadKeepsFollowing : SquadScenario
    {
        public override int MaxFrames => 3000;

        public override IEnumerable<int> Run()
        {
            var factions = MyAPIGateway.Session.Factions;
            var founder = Sandbox.Game.World.MySession.Static.Players.CreateNewIdentity("HH Test Neutral");
            factions.CreateFaction(founder.IdentityId, "HSY", "HH Faction HSY", string.Empty, string.Empty, MyFactionTypes.PlayerMade);
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 5600), "HSH"))
                yield return w;
            if (!Ready)
                yield break;
            foreach (var w in SpawnLeader(new Vector3I(-3, 1, 0), "HSH"))
                yield return w;
            long targetCharacter = SpawnCrew(new Vector3I(3, 1, -3), "Scenario Bystander", "HSY");
            yield return 2;
            var target = MyEntities.GetEntityById(targetCharacter) as MyCharacter;
            if (!Check(Leader != null && target != null, "a neutral character stands 7 m away"))
                yield break;
            KeepStandIn(IdentityOf(targetCharacter));
            MoveLeader(new Vector3I(-3, 1, 0));
            var members = new[] { Identity };
            AssignSquad(Identity, LeaderIdentity, SquadOrder.Attack, target: targetCharacter, resume: SquadOrder.Follow, role: CrewRole.Medic);
            yield return 300;
            MoveLeader(new Vector3I(0, 1, -4));
            foreach (var w in Walk(() => Distance(Character, SlotOf(Identity, members)) <= 2, 1500))
                yield return w;
            Check(Distance(Character, SlotOf(Identity, members)) <= 2, "the medic followed its leader into its slot instead (frame " + Frame + ", " +
                Distance(Character, SlotOf(Identity, members)).ToString("0.0") + " m off)");
            Check(!target.IsDead && target.StatComp.HealthRatio >= 0.999f && !Has("target-down"), "and left the target alone (" + target.StatComp.HealthRatio.ToString("P0") + ")");
        }
    }

    /// <summary>
    /// An Engineer in a squad on the leader's grid (the grid the mod publishes for it) repairs a damaged block near the
    /// leader with its own welder and parts, then falls in behind the leader again.
    /// </summary>
    public sealed class AwayTeamEngineerRepairs : SquadScenario
    {
        private static readonly Vector3I DamagedCell = new Vector3I(2, 0, 1);

        public override int MaxFrames => 5000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 6000), "HSF"))
                yield return w;
            if (!Ready)
                yield break;
            foreach (var w in SpawnLeader(new Vector3I(1, 1, 1), "HSF"))
                yield return w;
            if (Leader == null)
                yield break;
            MoveLeader(new Vector3I(1, 1, 1));
            Give(new MyObjectBuilder_PhysicalGunObject { SubtypeName = "WelderItem" }, 1);
            Give(new MyObjectBuilder_Component { SubtypeName = "SteelPlate" }, 20);
            var block = Station.Grid.GetCubeBlock(DamagedCell);
            block.DoDamage(block.MaxIntegrity * 0.7f, MyStringHash.GetOrCompute("Bullet"), true, null, 0);
            yield return 1;
            if (!Check(!block.IsFullIntegrity, "a floor block 1 m from the leader is damaged"))
                yield break;

            var members = new[] { Identity };
            AssignSquad(Identity, LeaderIdentity, SquadOrder.Follow, role: CrewRole.Engineer, grid: Station.Grid.EntityId);
            foreach (var w in Walk(() => Has("repaired"), 3000))
                yield return w;
            Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
            if (!Check(Has("repaired") && block.IsFullIntegrity, "the away-team engineer repaired it (frame " + Frame + ")"))
                yield break;
            MoveLeader(new Vector3I(0, 1, -4));
            foreach (var w in Walk(() => Distance(Character, SlotOf(Identity, members)) <= 2, 1500))
                yield return w;
            if (!Check(Distance(Character, SlotOf(Identity, members)) <= 2, "then followed its leader again (frame " + Frame + ", " +
                Distance(Character, SlotOf(Identity, members)).ToString("0.0") + " m off its slot)"))
                Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)) + "; holding " +
                    (Character.CurrentWeapon?.DefinitionId.SubtypeName ?? "nothing") + "; at " + Station.Grid.WorldToGridInteger(Character.PositionComp.GetPosition()) +
                    ", leader at " + Station.Grid.WorldToGridInteger(Leader.PositionComp.GetPosition()));
        }
    }

    /// <summary>
    /// A Medic in a squad treats its injured leader with one of its own medkits, without a grid to work on (the mod
    /// publishes none while the leader is off any faction grid).
    /// </summary>
    public sealed class AwayTeamMedicTreatsLeader : SquadScenario
    {
        public override int MaxFrames => 4000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 6400), "HSG"))
                yield return w;
            if (!Ready)
                yield break;
            foreach (var w in SpawnLeader(new Vector3I(-2, 1, 1), "HSG"))
                yield return w;
            if (Leader == null)
                yield break;
            MoveLeader(new Vector3I(-2, 1, 1));
            Give(new MyObjectBuilder_ConsumableItem { SubtypeName = "Medkit" }, 2);
            Leader.StatComp.DoDamage((float)((Leader.StatComp.HealthRatio - 0.3) * Leader.StatComp.Health.MaxValue));
            if (!Check(Leader.StatComp.HealthRatio < 0.31, "the leader is down to " + Leader.StatComp.HealthRatio.ToString("P0")))
                yield break;

            AssignSquad(Identity, LeaderIdentity, SquadOrder.Follow, role: CrewRole.Medic);
            foreach (var w in Walk(() => Has("treated"), 3000))
                yield return w;
            Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
            Check(Find("treated")?.Detail.Contains("Scenario Leader") == true, "the medic treated its leader (frame " + Frame + ")");
            Check(Distance(Character, Leader.PositionComp.GetPosition()) <= 2.5, "from beside it");
            Check(Count(new MyDefinitionId(typeof(MyObjectBuilder_ConsumableItem), "Medkit")) == 1, "using one of its own medkits");
        }
    }
}
