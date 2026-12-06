using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using VRage.Game;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// A medic with two medkits and a guard shot down to 30 % health: the medic walks over and gives it one medkit (to
    /// 55 %, above the threshold, so no second). Hurt itself, it treats itself on the spot. With no medkits left and
    /// the guard hurt again, it takes two from the cargo and treats the guard.
    /// </summary>
    public sealed class MedicTreatsCrew : StationScenario
    {
        private static readonly MyDefinitionId Medkit = new MyDefinitionId(typeof(MyObjectBuilder_ConsumableItem), "Medkit");

        public override int MaxFrames => 9000;

        private static double Health(MyCharacter c) => c.StatComp.HealthRatio;

        private static void Hurt(MyCharacter c, double toRatio)
        {
            c.StatComp.DoDamage((float)((c.StatComp.HealthRatio - toRatio) * c.StatComp.Health.MaxValue));
        }

        private int Treated() => Events.Count(e => e.EventName == "treated");

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 1600), "HMA"))
                yield return w;
            if (!Ready)
                yield break;
            long guardCharacter = SpawnCrew(new Vector3I(-2, 1, 0), "Scenario Guard", "HMA");
            yield return 2;
            long guard = IdentityOf(guardCharacter);
            var body = MyEntities.GetEntityById(guardCharacter) as MyCharacter;
            if (!Check(guard != 0 && body?.StatComp != null, "a second crew member spawned"))
                yield break;
            AssignCrew(guard, "Duty", CrewRole.Security, Station.Panel.EntityId);
            Give(new MyObjectBuilder_ConsumableItem { SubtypeName = Medkit.SubtypeName }, 2);
            Hurt(body, 0.3);
            if (!Check(Health(body) < 0.31, "the guard is down to " + Health(body).ToString("P0")))
                yield break;

            Assign("Duty", CrewRole.Medic);
            foreach (var w in Walk(() => Treated() >= 1, 3000))
                yield return w;
            Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
            if (!Check(Find("treated")?.Detail.Contains("Scenario Guard") == true, "the medic treated the guard (frame " + Frame + ")"))
                yield break;
            Check(Vector3D.Distance(Character.PositionComp.GetPosition(), body.PositionComp.GetPosition()) <= 2.5, "from beside it");
            Check(Count(Medkit) == 1, "using one of its two medkits");
            yield return 700; // the medkit works over 10 s
            Check(Health(body) >= 0.5 && Health(body) < 0.6, "the guard is above the threshold, " + Health(body).ToString("P0"));
            Check(Treated() == 1, "so it got no second medkit");

            Hurt(Character, 0.3);
            foreach (var w in Walk(() => Treated() >= 2, 600))
                yield return w;
            Check(Events.Where(e => e.EventName == "treated").Skip(1).FirstOrDefault()?.Detail.Contains("itself") == true && Count(Medkit) == 0,
                "hurt, it treated itself with its last medkit");

            Station.Cargo.GetInventory(0).AddItems(5, new MyObjectBuilder_ConsumableItem { SubtypeName = Medkit.SubtypeName });
            yield return 700;
            Hurt(body, 0.3);
            foreach (var w in Walk(() => Treated() >= 3, 3000))
                yield return w;
            Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
            var fetched = Find("fetched");
            Check(fetched != null && fetched.Detail.Contains("Medkit x2"), "out of medkits, it took its tier's two from the cargo (" + (fetched?.Detail ?? "nothing") + ")");
            Check(Treated() >= 3 && Count(Medkit) == 1, "and treated the guard again (frame " + Frame + ")");
            Check(!Has("teleported"), "it was never teleported");
        }
    }

    /// <summary>
    /// A guard shot down to 15 % (critical: the world's free regeneration in breathable air would see to a lighter
    /// wound, Phase 11) with no medic and no medkit: it walks to the station's survival kit, uses it until fully healed
    /// ("healed"), and goes back to its post.
    /// </summary>
    public sealed class InjuredCrewHeals : StationScenario
    {
        private static readonly Vector3I KitCell = new Vector3I(2, 1, -2);

        public override int MaxFrames => 6000;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_SurvivalKit(), "SurvivalKitLarge", KitCell));
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 2000), "HMB"))
                yield return w;
            if (!Ready)
                yield break;
            var kit = Station.Grid.GetCubeBlock(KitCell)?.FatBlock as Sandbox.ModAPI.IMyTerminalBlock;
            if (!Check(kit != null && kit.IsWorking, "the station has a working survival kit"))
                yield break;

            Assign("Duty", CrewRole.Security);
            foreach (var w in Walk(() => Has("at-post"), 1500))
                yield return w;
            Events.Clear();
            Character.StatComp.DoDamage(85);
            Check(Character.StatComp.HealthRatio < 0.16, "the guard is down to " + Character.StatComp.HealthRatio.ToString("P0"));
            foreach (var w in Walk(() => Has("healed"), 4000))
                yield return w;
            Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
            if (!Check(Has("healed"), "it healed at the survival kit (frame " + Frame + ", health " + Character.StatComp.HealthRatio.ToString("P0") +
                ", " + Vector3D.Distance(Character.PositionComp.GetPosition(), kit.GetPosition()).ToString("0.0") + " m from it)"))
                yield break;
            Check(Character.StatComp.HealthRatio >= 0.99, "all the way, " + Character.StatComp.HealthRatio.ToString("P0"));
            foreach (var w in Walk(() => DistanceToPanel() < 3, 1200))
                yield return w;
            Check(DistanceToPanel() < 3, "then went back to its post");
            Check(LargestStep < 1.0, "on foot: largest jump between samples " + LargestStep.ToString("0.00") + " m");
            Check(!Has("teleported"), "it was never teleported");
        }
    }
}
