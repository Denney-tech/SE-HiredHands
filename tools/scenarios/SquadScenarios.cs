using System;
using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.ObjectBuilders;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>Shared set-up for squads: a leader (an unassigned bot the scenario moves about) and squad helpers.</summary>
    public abstract class SquadScenario : StationScenario
    {
        protected MyCharacter Leader { get; private set; }

        protected long LeaderIdentity { get; private set; }

        /// <summary>Spawns the leader on <paramref name="cell"/>'s floor, in the station's faction.</summary>
        protected IEnumerable<int> SpawnLeader(Vector3I cell, string tag)
        {
            long id = SpawnCrew(cell, "Scenario Leader", tag);
            yield return 2;
            LeaderIdentity = IdentityOf(id);
            Leader = MyEntities.GetEntityById(id) as MyCharacter;
            if (Check(Leader != null && LeaderIdentity != 0, "the leader spawned"))
                KeepStandIn(LeaderIdentity);
        }

        /// <summary>Moves the leader onto <paramref name="cell"/>'s floor, facing the station's forward (-Z).</summary>
        protected void MoveLeader(Vector3I cell)
        {
            var m = Station.Grid.WorldMatrix;
            Leader.Teleport(MatrixD.CreateWorld(Station.FloorSpot(cell), m.Forward, m.Up));
        }

        /// <summary>Where <paramref name="identity"/>'s wedge slot behind the leader is, as the plugin computes it.</summary>
        protected Vector3D SlotOf(long identity, IEnumerable<long> members)
        {
            SquadRules.Slot(SquadRules.SlotIndex(identity, members), out double right, out double back);
            var m = Leader.WorldMatrix;
            var forward = Vector3D.Normalize(Vector3D.Reject(m.Forward, m.Up));
            var side = Vector3D.Cross(forward, m.Up);
            return m.Translation + (side * right) - (forward * back);
        }

        protected static double Distance(MyCharacter a, Vector3D b) => Vector3D.Distance(a.PositionComp.GetPosition(), b);

        protected bool HasFor(long identity, string name) => Events.Exists(e => e.IdentityId == identity && e.EventName == name);
    }

    /// <summary>
    /// Two Mercenaries follow a leader in the wedge: behind it, one to each side, 4 to 8 m away. When the leader moves
    /// 7.5 m on they walk after it into their new slots, never teleported. Ordered to regroup, they report "regrouped".
    /// </summary>
    public sealed class SquadFollowsLeader : SquadScenario
    {
        public override int MaxFrames => 5000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 2400), "HSA"))
                yield return w;
            if (!Ready)
                yield break;
            foreach (var w in SpawnLeader(new Vector3I(0, 1, -1), "HSA"))
                yield return w;
            long otherCharacter = SpawnCrew(new Vector3I(2, 1, -3), "Scenario Second", "HSA");
            yield return 2;
            long other = IdentityOf(otherCharacter);
            var second = MyEntities.GetEntityById(otherCharacter) as MyCharacter;
            if (!Check(Leader != null && other != 0 && second != null, "the leader and a second member spawned"))
                yield break;
            MoveLeader(new Vector3I(0, 1, -1));
            var members = new[] { Identity, other };
            AssignSquad(Identity, LeaderIdentity, SquadOrder.Follow);
            AssignSquad(other, LeaderIdentity, SquadOrder.Follow);

            Func<bool> inSlots = () => Distance(Character, SlotOf(Identity, members)) <= 2 && Distance(second, SlotOf(other, members)) <= 2;
            foreach (var w in Walk(inSlots, 1500))
                yield return w;
            yield return 60;
            if (!Check(inSlots(), "both walked into their wedge slots (frame " + Frame + "; " + Distance(Character, SlotOf(Identity, members)).ToString("0.0") +
                " and " + Distance(second, SlotOf(other, members)).ToString("0.0") + " m off)"))
                yield break;
            var leaderAt = Leader.PositionComp.GetPosition();
            var back = -Vector3D.Normalize(Vector3D.Reject(Leader.WorldMatrix.Forward, Leader.WorldMatrix.Up));
            var right = Vector3D.Cross(-back, Leader.WorldMatrix.Up);
            var mine = Character.PositionComp.GetPosition() - leaderAt;
            var theirs = second.PositionComp.GetPosition() - leaderAt;
            Check(Vector3D.Dot(mine, back) > 2 && Vector3D.Dot(theirs, back) > 2, "behind the leader");
            Check(Math.Sign(Vector3D.Dot(mine, right)) != Math.Sign(Vector3D.Dot(theirs, right)), "one to each side");
            double d1 = mine.Length(), d2 = theirs.Length();
            Check(d1 >= 3.5 && d1 <= 8.5 && d2 >= 3.5 && d2 <= 8.5, "4 to 8 m away (" + d1.ToString("0.0") + " and " + d2.ToString("0.0") + " m)");

            MoveLeader(new Vector3I(0, 1, -4));
            foreach (var w in Walk(inSlots, 1500))
                yield return w;
            Check(inSlots(), "the leader moved 7.5 m on, and they followed into their new slots (frame " + Frame + ")");
            Check(LargestStep < 1.0, "on foot: largest jump between samples " + LargestStep.ToString("0.00") + " m");

            AssignSquad(Identity, LeaderIdentity, SquadOrder.Regroup);
            foreach (var w in Walk(() => Has("regrouped"), 300))
                yield return w;
            Check(Has("regrouped"), "ordered to regroup, it reports regrouped");
            Check(!Has("teleported"), "it was never teleported");
        }
    }

    /// <summary>
    /// A Mercenary ordered to hold walks to the hold point and stays there when the leader walks off. Put 15 m away
    /// (beyond the 10 m it may go to fight), it walks back.
    /// </summary>
    public sealed class SquadHoldsPoint : SquadScenario
    {
        public override int MaxFrames => 4000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 2800), "HSB"))
                yield return w;
            if (!Ready)
                yield break;
            foreach (var w in SpawnLeader(new Vector3I(0, 1, 0), "HSB"))
                yield return w;
            if (Leader == null)
                yield break;
            var hold = Station.FloorSpot(new Vector3I(-2, 1, 2));
            AssignSquad(Identity, LeaderIdentity, SquadOrder.Hold, hold);
            foreach (var w in Walk(() => Distance(Character, hold) <= 1.2, 1200))
                yield return w;
            if (!Check(Distance(Character, hold) <= 1.2, "it walked to the hold point (frame " + Frame + ")"))
                yield break;

            MoveLeader(new Vector3I(3, 1, -4));
            yield return 600;
            Check(Distance(Character, hold) <= 1.5, "and stays there when the leader walks off (" + Distance(Character, hold).ToString("0.0") + " m off)");

            var m = Station.Grid.WorldMatrix;
            Character.Teleport(MatrixD.CreateWorld(Station.FloorSpot(new Vector3I(4, 1, -3)), m.Forward, m.Up));
            ResetSampling();
            yield return 5;
            Check(Distance(Character, hold) > SquadRules.HoldLeashMeters, "put " + Distance(Character, hold).ToString("0.0") + " m away");
            foreach (var w in Walk(() => Distance(Character, hold) <= 1.2, 1500))
                yield return w;
            Check(Distance(Character, hold) <= 1.2, "it walked back to the hold point (frame " + Frame + ")");
        }
    }

    /// <summary>
    /// A following Mercenary ordered to attack a hostile character shoots it down with its own rifle, reports
    /// "target-down" and goes back to following, into its slot.
    /// </summary>
    public sealed class SquadAttacksTarget : SquadScenario
    {
        public override int MaxFrames => 4000;

        private string VanillaState(string field)
        {
            var f = typeof(SpaceEngineers.Game.AI.MyCombatAstronautActions).GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            return f?.GetValue(Bot.BotActions) as string ?? "?";
        }

        /// <summary>How far <paramref name="p"/> is from the segment <paramref name="a"/>-<paramref name="b"/>.</summary>
        private static double LineGap(Vector3D a, Vector3D b, Vector3D p)
        {
            var ab = b - a;
            double t = MathHelper.Clamp(Vector3D.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
            return Vector3D.Distance(p, a + (ab * t));
        }

        public override IEnumerable<int> Run()
        {
            var foe = MyAPIGateway.Session.Factions;
            var founder = Sandbox.Game.World.MySession.Static.Players.CreateNewIdentity("HH Test Foe");
            foe.CreateFaction(founder.IdentityId, "HSX", "HH Faction HSX", string.Empty, string.Empty, MyFactionTypes.PlayerMade);
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 3200), "HSC"))
                yield return w;
            if (!Ready)
                yield break;
            var ours = foe.TryGetFactionByTag("HSC");
            var theirs = foe.TryGetFactionByTag("HSX");
            if (!Check(ours != null && theirs != null, "two factions"))
                yield break;
            foe.DeclareWar(ours.FactionId, theirs.FactionId);
            foreach (var w in SpawnLeader(new Vector3I(-3, 1, 0), "HSC"))
                yield return w;
            long targetCharacter = SpawnCrew(new Vector3I(3, 1, -3), "Scenario Foe", "HSX");
            yield return 2;
            var target = MyEntities.GetEntityById(targetCharacter) as MyCharacter;
            if (!Check(Leader != null && target != null, "a hostile character stands 7 m away"))
                yield break;
            KeepStandIn(IdentityOf(targetCharacter));
            MoveLeader(new Vector3I(-3, 1, 0));
            var members = new[] { Identity };
            AssignSquad(Identity, LeaderIdentity, SquadOrder.Follow);
            yield return 60;

            // The spawn kit is random; a pistol takes too long here, so the member carries a rifle.
            var inventory = Character.GetInventory();
            foreach (var item in inventory.GetItems().ToList())
            {
                if (item.Content.SubtypeName.StartsWith("FullAutoPistol") || item.Content.SubtypeName.StartsWith("SemiAutoPistol") || item.Content.SubtypeName.StartsWith("ElitePistol"))
                    inventory.RemoveItems(item.ItemId);
            }

            Give(new MyObjectBuilder_PhysicalGunObject { SubtypeName = "AutomaticRifleItem" }, 1);
            Give(new MyObjectBuilder_AmmoMagazine { SubtypeName = "NATO_5p56x45mm" }, 4);
            yield return 10;
            AssignSquad(Identity, LeaderIdentity, SquadOrder.Attack, target: targetCharacter, resume: SquadOrder.Follow);
            foreach (var w in Walk(() => Has("target-down"), 2400))
                yield return w;
            Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
            if (!Has("target-down"))
                Log("member " + (Character.IsDead ? "dead" : Character.StatComp.HealthRatio.ToString("P0")) + ", holding " + (Character.CurrentWeapon?.DefinitionId.ToString() ?? "nothing") +
                    ", " + Distance(Character, target.PositionComp.GetPosition()).ToString("0.0") + " m from the target; carries " +
                    string.Join(", ", Character.GetInventory().GetItems().Select(i => i.Content.SubtypeName + " x" + i.Amount)) +
                    "; vanilla state '" + VanillaState("m_dbgState") + "', shoot '" + VanillaState("m_dbgShootState") + "'; leader " +
                    LineGap(Character.GetHeadMatrix(true).Translation, target.PositionComp.WorldAABB.Center, Leader.PositionComp.WorldAABB.Center).ToString("0.0") +
                    " m off the line of fire");
            if (!Check(Has("target-down") && target.IsDead, "it shot the target down and reported it (frame " + Frame + ", target " +
                (target.IsDead ? "dead" : target.StatComp.HealthRatio.ToString("P0")) + ")"))
                yield break;
            Check(Find("target-down").Detail.Contains("Scenario Foe"), "naming it");
            foreach (var w in Walk(() => Distance(Character, SlotOf(Identity, members)) <= 2, 1200))
                yield return w;
            Check(Distance(Character, SlotOf(Identity, members)) <= 2, "then went back to following, in its slot (frame " + Frame + ")");
        }
    }

    /// <summary>
    /// Two Mercenaries board with their leader: the leader sits in the station's cockpit seat, and they take free
    /// seats that aren't control seats (a passenger seat and the bed), one each. When the leader gets up, so do they,
    /// and they fall in behind it.
    /// </summary>
    public sealed class SquadBoardsWithLeader : SquadScenario
    {
        private static readonly Vector3I CockpitCell = new Vector3I(2, 1, -1);
        private static readonly Vector3I SeatCell = new Vector3I(-2, 1, 1);

        public override int MaxFrames => 5000;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_Cockpit(), "LargeBlockCockpitSeat", CockpitCell));
            blocks.Add(TestStation.Place(new MyObjectBuilder_Cockpit(), "PassengerSeatLarge", SeatCell));
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 3600), "HSD"))
                yield return w;
            if (!Ready)
                yield break;
            var cockpit = Station.Grid.GetCubeBlock(CockpitCell)?.FatBlock as MyCockpit;
            var passenger = Station.Grid.GetCubeBlock(SeatCell)?.FatBlock as MyCockpit;
            foreach (var w in SpawnLeader(new Vector3I(2, 1, 1), "HSD"))
                yield return w;
            long otherCharacter = SpawnCrew(new Vector3I(-1, 1, -3), "Scenario Second", "HSD");
            yield return 2;
            long other = IdentityOf(otherCharacter);
            var second = MyEntities.GetEntityById(otherCharacter) as MyCharacter;
            if (!Check(cockpit != null && passenger != null && Leader != null && second != null, "the station has a cockpit seat and a passenger seat"))
                yield break;
            AssignSquad(Identity, LeaderIdentity, SquadOrder.Follow);
            AssignSquad(other, LeaderIdentity, SquadOrder.Follow);
            yield return 30;

            cockpit.AttachPilot(Leader, 0);
            yield return 5;
            if (!Check(Leader.Parent == cockpit, "the leader sits in the cockpit seat"))
                yield break;
            Func<bool> seated = () => Character.Parent is MyCockpit && second.Parent is MyCockpit;
            foreach (var w in Walk(seated, 2500))
                yield return w;
            var mine = Character.Parent as MyCockpit;
            var theirs = second.Parent as MyCockpit;
            if (!seated())
                Log("leader in " + (Leader.Parent?.DisplayName ?? "nothing") + ", member in " + (Character.Parent?.DisplayName ?? "nothing") + ", second in " +
                    (second.Parent?.DisplayName ?? "nothing") + "; reports: " + string.Join(", ", Events.ConvertAll(e => e.IdentityId + " " + e.EventName + " " + e.Detail)));
            if (!Check(seated(), "both walked to a seat and sat down (frame " + Frame + ")"))
                yield break;
            Check(mine != theirs && !mine.EnableShipControl && !theirs.EnableShipControl,
                "different seats, neither a control seat (" + mine.DisplayNameText + ", " + theirs.DisplayNameText + ")");
            Check(LargestStep < 1.0, "on foot: largest jump between samples " + LargestStep.ToString("0.00") + " m");

            cockpit.RemovePilot();
            foreach (var w in Walk(() => Character.Parent == null && second.Parent == null, 300))
                yield return w;
            Check(Character.Parent == null && second.Parent == null, "when the leader got up, so did they (frame " + Frame + ")");
            var members = new[] { Identity, other };
            foreach (var w in Walk(() => Distance(Character, SlotOf(Identity, members)) <= 2, 1500))
                yield return w;
            Check(Distance(Character, SlotOf(Identity, members)) <= 2, "and fell in behind it");
            Check(!Has("teleported"), "it was never teleported");
        }
    }

    /// <summary>
    /// A leader sits in a ship's cockpit and the ship jumps 500 m away with the Mercenary still on the station: it is
    /// put into the ship's passenger seat, once.
    /// </summary>
    public sealed class SquadLeftBehindBoards : SquadScenario
    {
        public override int MaxFrames => 1500;

        private MyCubeGrid m_ship;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(6000, 0, 4000), "HSE"))
                yield return w;
            if (!Ready)
                yield break;
            m_ship = SpawnShip(Station.Grid.WorldMatrix.Translation + new Vector3D(0, 0, 40));
            yield return 10;
            var cockpit = m_ship?.GetFatBlocks().OfType<MyCockpit>().FirstOrDefault(c => c.EnableShipControl);
            var passenger = m_ship?.GetFatBlocks().OfType<MyCockpit>().FirstOrDefault(c => !c.EnableShipControl);
            if (!Check(cockpit != null && passenger != null, "a ship with a cockpit seat and a passenger seat"))
                yield break;
            ((VRage.Game.ModAPI.IMyCubeGrid)m_ship).ChangeGridOwnership(Founder.IdentityId, MyOwnershipShareModeEnum.Faction);
            foreach (var w in SpawnLeader(new Vector3I(0, 1, 2), "HSE"))
                yield return w;
            if (Leader == null)
                yield break;
            AssignSquad(Identity, LeaderIdentity, SquadOrder.Follow);
            yield return 30;
            cockpit.AttachPilot(Leader, 0);
            var jumped = m_ship.WorldMatrix;
            jumped.Translation += new Vector3D(500, 0, 0);
            m_ship.Teleport(jumped);
            yield return 5;
            if (!Check(Leader.Parent == cockpit, "the leader sits in the ship's cockpit, 500 m away"))
                yield break;
            foreach (var w in Walk(() => Character.Parent != null, 900))
                yield return w;
            Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
            Check(Character.Parent == passenger, "it was put into the passenger seat aboard (frame " + Frame + ")");
            Check(Events.Count(e => e.EventName == "teleported") == 1 && Find("teleported").Detail.StartsWith("LeftBehind"), "once, as left behind");
        }

        public override void Cleanup()
        {
            base.Cleanup();
            if (m_ship != null && !m_ship.MarkedForClose)
                m_ship.Close();
        }

        private static MyCubeGrid SpawnShip(Vector3D at)
        {
            var grid = new MyObjectBuilder_CubeGrid
            {
                GridSizeEnum = MyCubeSize.Large,
                IsStatic = true,
                DisplayName = "HH Scenario Ship",
                PersistentFlags = MyPersistentEntityFlags2.InScene | MyPersistentEntityFlags2.Enabled,
                PositionAndOrientation = new MyPositionAndOrientation(at, Vector3.Forward, Vector3.Up),
            };
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                    grid.CubeBlocks.Add(TestStation.Place(new MyObjectBuilder_CubeBlock(), "LargeBlockArmorBlock", new Vector3I(x, 0, z)));
            }

            grid.CubeBlocks.Add(TestStation.Place(new MyObjectBuilder_Cockpit(), "LargeBlockCockpitSeat", new Vector3I(0, 1, -1)));
            grid.CubeBlocks.Add(TestStation.Place(new MyObjectBuilder_Cockpit(), "PassengerSeatLarge", new Vector3I(0, 1, 1)));
            MyAPIGateway.Entities.RemapObjectBuilder(grid);
            return (MyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(grid);
        }
    }
}
