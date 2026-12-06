using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using VRage.Game;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>The station with a kitchen at (0,1,-4), a couch beside it (a mess seat) and one far off (a lounge seat).</summary>
    public abstract class RoutineScenario : StationScenario
    {
        protected static readonly Vector3I KitchenCell = new Vector3I(0, 1, -4);
        protected static readonly Vector3I MessCell = new Vector3I(1, 1, -3);
        protected static readonly Vector3I LoungeCell = new Vector3I(-3, 1, 2);

        protected virtual bool WithLoungeCouch => true;

        protected MyCockpit MessSeat => Station.Grid.GetCubeBlock(MessCell)?.FatBlock as MyCockpit;

        protected MyCockpit LoungeSeat => Station.Grid.GetCubeBlock(LoungeCell)?.FatBlock as MyCockpit;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_Kitchen(), "LargeBlockKitchen", KitchenCell));
            blocks.Add(TestStation.Place(new MyObjectBuilder_Cockpit(), "LargeBlockCouch", MessCell));
            if (WithLoungeCouch)
                blocks.Add(TestStation.Place(new MyObjectBuilder_Cockpit(), "LargeBlockCouch", LoungeCell));
        }

        protected bool HasFor(long identity, string name) => Events.Exists(e => e.IdentityId == identity && e.EventName == name);

        protected string Reports() => string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail));
    }

    /// <summary>
    /// Two crew at lunch with one mess seat: the nearer takes the couch by the kitchen and eats seated; the other stands
    /// at the kitchen and eats there. Neither takes the bed (both crew's) nor the far couch.
    /// </summary>
    public sealed class CrewEatsAtMess : RoutineScenario
    {
        protected override bool WithLoungeCouch => false;

        public override int MaxFrames => 3000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 4400), "HRA"))
                yield return w;
            if (!Ready)
                yield break;
            long otherCharacter = SpawnCrew(new Vector3I(2, 1, 1), "Scenario Second", "HRA");
            yield return 2;
            long other = IdentityOf(otherCharacter);
            var second = MyEntities.GetEntityById(otherCharacter) as MyCharacter;
            if (!Check(other != 0 && second != null && MessSeat != null, "a second crew member, a kitchen and a couch beside it"))
                yield break;
            Assign("Meal");
            AssignCrew(other, "Meal", CrewRole.Security, Station.Panel.EntityId);
            foreach (var w in Walk(() => Events.Count(e => e.EventName.StartsWith("meal-")) >= 2, 2000))
                yield return w;
            Log("reports: " + Reports());
            var seated = Character.Parent == MessSeat ? Character : second.Parent == MessSeat ? second : null;
            var standing = seated == Character ? second : seated == second ? Character : null;
            if (!Check(seated != null, "one sat on the couch by the kitchen (frame " + Frame + ")"))
                yield break;
            long seatedId = seated == Character ? Identity : other;
            long standingId = seated == Character ? other : Identity;
            Check(HasFor(seatedId, "meal-seated"), "and eats there");
            var kitchen = Station.Grid.GetCubeBlock(KitchenCell);
            Vector3D kitchenAt;
            kitchen.ComputeWorldCenter(out kitchenAt);
            double d = Vector3D.Distance(standing.PositionComp.GetPosition(), kitchenAt);
            Check(HasFor(standingId, "meal-standing") && standing.Parent == null && d <= 3.5,
                "the other stands at the kitchen and eats (" + d.ToString("0.0") + " m from it)");
            Check(Character.Parent != Station.Bed && second.Parent != Station.Bed, "nobody took the bed");
            Check(LargestStep < 1.0, "on foot: largest jump between samples " + LargestStep.ToString("0.00") + " m");
        }
    }

    /// <summary>
    /// In free time a crew member passes the mess couch for the lounge couch. A faction player walks up: it greets them
    /// once ("greeted"), and not again within 10 minutes. Back on duty at its post it plays idle emotes ("emoted").
    /// </summary>
    public sealed class CrewLoungesAndGreets : RoutineScenario
    {
        public override int MaxFrames => 4000;

        private MyCharacter m_player;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 4800), "HRB"))
                yield return w;
            if (!Ready)
                yield break;
            if (!Check(MessSeat != null && LoungeSeat != null, "a couch by the kitchen and one far off"))
                yield break;
            Assign("Lounge");
            foreach (var w in Walk(() => Has("lounging"), 1500))
                yield return w;
            if (!Check(Character.Parent == LoungeSeat, "it sat on the lounge couch, not the nearer mess couch (frame " + Frame + ", in " +
                ((Character.Parent as Sandbox.Game.Entities.MyCubeBlock)?.DisplayNameText ?? "nothing") + ")"))
                yield break;

            var m = Station.Grid.WorldMatrix;
            m_player = MyCharacter.CreateCharacter(MatrixD.CreateWorld(Station.FloorSpot(LoungeCell + new Vector3I(1, 0, -1)), m.Forward, m.Up), Vector3.Zero,
                Founder.DisplayName, "Default_Astronaut", null, null, findNearPos: false, identityId: Founder.IdentityId, addDefaultItems: false);
            ((MyIdentity)Founder).ChangeCharacter(m_player);
            if (!Check(m_player != null && !MySession.Static.Players.IdentityIsNpc(Founder.IdentityId), "a faction player stands 3.5 m away"))
                yield break;
            foreach (var w in Walk(() => Has("greeted"), 600))
                yield return w;
            Log("reports: " + Reports());
            Check(Find("greeted")?.Detail == Founder.DisplayName, "it greeted the player (frame " + Frame + ")");
            yield return 600;
            Check(Events.Count(e => e.EventName == "greeted") == 1, "once: not again within 10 minutes");

            Assign("Duty");
            foreach (var w in Walk(() => Has("emoted"), 1500))
                yield return w;
            Log("reports: " + Reports());
            Check(Has("at-post") && Has("emoted"), "on duty at its post it plays idle emotes (" + (Find("emoted")?.Detail ?? "none") + ")");
            Check(!Has("greeted"), "and greets nobody it greeted already");
        }

        public override void Cleanup()
        {
            if (m_player != null && !m_player.MarkedForClose)
                m_player.Close();
            base.Cleanup();
        }
    }

    /// <summary>A crew member without a bed, at sleep time, lies down on the floor at its post and stays there.</summary>
    public sealed class CrewSleepsOnFloor : StationScenario
    {
        public override int MaxFrames => 2500;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 5200), "HRC"))
                yield return w;
            if (!Ready)
                yield break;
            Events.Clear();
            var a = new Assignment
            {
                IdentityId = Identity, CrewId = "scenario", Role = CrewRole.Security, GridId = Station.Grid.EntityId, Activity = "Sleep",
                PostId = Station.Panel.EntityId,
            };
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));
            var start = Character.PositionComp.GetPosition();
            foreach (var w in Walk(() => Has("lying-down"), 1500))
                yield return w;
            Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)) + "; moved " +
                Vector3D.Distance(start, Character.PositionComp.GetPosition()).ToString("0.0") + " m, largest step " + LargestStep.ToString("0.00"));
            if (!Check(Has("lying-down") && DistanceToPanel() < 3, "with no bed it lay down at its post (frame " + Frame + ", " + DistanceToPanel().ToString("0.0") + " m away)"))
                yield break;
            var at = Character.PositionComp.GetPosition();
            yield return 300;
            Check(Vector3D.Distance(at, Character.PositionComp.GetPosition()) < 0.3 && Character.Parent == null, "and stays there, on the floor");
            Check(Character.Parent != Station.Bed, "it never took the station's bed (not its own)");
            Check(!Has("no-pose"), "the lying pose exists for its model");
        }
    }
}
