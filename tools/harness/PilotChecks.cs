using System;
using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using HiredHands.Core.Ui;

namespace HiredHands.Harness
{
    /// <summary>Phase 8, pilots: the driver choice, speed caps, the vehicle's goal (posted, squad and escort), the rover's
    /// controls, being stuck, the rules for orders, escort vehicles and the wire formats (user decisions 2026-11-27).</summary>
    public static class PilotChecks
    {
        public static void Run()
        {
            Drivers();
            Goals();
            Rover();
            Stuck();
            Deck();
            Orders();
            EscortVehicles();
            Wire();
            Screen();
        }

        private static Request Click(CrewScreenModel m, Rect r, float now)
        {
            m.HandleInput(r.CenterX, r.CenterY, true, false, false, 0, now);
            return m.HandleInput(r.CenterX, r.CenterY, true, true, true, 0, now);
        }

        private static void Screen()
        {
            Check.Section("pilot screen");
            float t = 10;
            var p = Pilot("p");
            var v = new RosterView { FactionId = 1, BlockId = 501, CanManage = true, FactionCap = 8, GridCap = 4, ViewerIdentityId = 50, MaxSquad = 4 };
            v.Records.Add(p);
            v.Titles["p"] = "Navigator Pilot";
            var m = new CrewScreenModel(new Rect(0.1f, 0.08f, 0.8f, 0.84f), new[] { "Default_Astronaut" });
            m.SetView(v, t);
            Click(m, m.RowRect(0), t);
            Check.That(m.SelectedIsPilot(), "a pilot shows the pilot controls");
            Check.Equal("You have no GPS markers to send P to.", m.FlyProblem(), "no markers, nowhere to fly");
            m.Markers.Add(new ScreenMarker { Name = "Base", X = 1, Y = 2, Z = 3 });
            m.Markers.Add(new ScreenMarker { Name = "Mine", X = 4, Y = 5, Z = 6 });
            Click(m, m.MarkerButton, t);
            var q = Click(m, m.FlyButton, t);
            Check.That(q != null && q.Kind == RequestKind.Fly && q.CrewId == "p" && q.Name == "Mine" && q.X == 4 && q.Z == 6, "Fly there sends the chosen marker");
            p.Flying = true;
            p.FlyName = "Mine";
            m.SetView(v, t + 1);
            Click(m, m.RowRect(0), t + 1);
            q = Click(m, m.FlyButton, t + 1);
            Check.That(q != null && q.Kind == RequestKind.StopFlight && q.CrewId == "p", "a flying pilot's button stops it");
            m.SetView(v, t + 2);
            Click(m, m.RowRect(0), t + 2);
            Check.Equal("You have no escort yet: have a Security or Mercenary leader escort you first.", m.EscortProblem(), "Crew my escort needs an escort");
            var leader = new CrewRecord { Id = "l", Name = "L", FactionId = 1, Role = CrewRole.Security, Tier = 1, State = CrewState.Deployed };
            EscortRules.Start(leader, 50);
            v.Records.Add(leader);
            m.SetView(v, t + 3);
            Click(m, m.RowRect(0), t + 3);
            q = Click(m, m.EscortButton, t + 3);
            Check.That(q != null && q.Kind == RequestKind.EscortVehicle && q.CrewId == "p", "Crew my escort brings the pilot's vehicle in");
        }

        private static CrewRecord Pilot(string id, CrewState state = CrewState.Deployed)
        {
            return new CrewRecord { Id = id, Name = id.ToUpperInvariant(), FactionId = 1, Role = CrewRole.Pilot, Tier = 1, State = state, PostId = 9, GridId = 8, GridName = "Skiff" };
        }

        private static void Drivers()
        {
            Check.Section("pilot drivers");
            Check.Equal(HelmDriver.AiBlocks, HelmRules.Driver(true, true, false, false, false), "AI blocks before a Remote Control");
            Check.Equal(HelmDriver.RemoteControl, HelmRules.Driver(false, true, false, true, true), "a Remote Control without AI blocks");
            Check.Equal(HelmDriver.Rover, HelmRules.Driver(true, true, true, true, false), "wheels on a planet without lift: a rover, whatever else it has");
            Check.Equal(HelmDriver.AiBlocks, HelmRules.Driver(true, false, true, true, true), "a ship with landing wheels that can hover flies");
            Check.Equal(HelmDriver.Rover, HelmRules.Driver(false, false, true, true, true), "a hovering rover with nothing else still drives");
            Check.Equal(HelmDriver.None, HelmRules.Driver(false, false, true, false, false), "wheels in space drive nothing");
            Check.Equal(HelmDriver.None, HelmRules.Driver(false, false, false, true, false), "nothing to drive with");
            Check.Equal(60, HelmRules.Speed(0, 60), "no speed asked: the tier's limit");
            Check.Equal(40, HelmRules.Speed(40, 60), "a slower speed is kept");
            Check.Equal(60, HelmRules.Speed(100, 60), "never above the tier's limit");
        }

        private static void Goals()
        {
            Check.Section("pilot goals");
            Check.Equal(VehicleGoal.GoTo, HelmRules.Goal(new HelmSituation { Flying = true }), "a posted pilot with an order flies it");
            Check.Equal(VehicleGoal.Stop, HelmRules.Goal(new HelmSituation()), "and without one stays put");
            var squad = new HelmSituation { InSquad = true, Order = SquadOrder.Follow };
            Check.Equal(VehicleGoal.Follow, HelmRules.Goal(squad), "a squad vehicle follows its player");
            squad.Order = SquadOrder.Regroup;
            Check.Equal(VehicleGoal.Follow, HelmRules.Goal(squad), "and comes to them on Regroup");
            squad.Order = SquadOrder.Hold;
            Check.Equal(VehicleGoal.Stop, HelmRules.Goal(squad), "Hold holds its position (user)");
            squad.Order = SquadOrder.Attack;
            Check.Equal(VehicleGoal.Follow, HelmRules.Goal(squad), "Attack with the target down: back to following");
            squad.Threat = true;
            Check.Equal(VehicleGoal.Rush, HelmRules.Goal(squad), "Attack closes in on the target");
            squad.LeaderAboard = true;
            Check.Equal(VehicleGoal.Stop, HelmRules.Goal(squad), "with the leader aboard, the squad order doesn't move it");
            squad.Flying = true;
            Check.Equal(VehicleGoal.GoTo, HelmRules.Goal(squad), "it flies the leader's /hh fly order instead");

            var escort = new HelmSituation { EscortVehicle = true, Flying = true };
            Check.Equal(VehicleGoal.Cover, HelmRules.Goal(escort), "an escort vehicle covers a VIP who stays put (leader's call)");
            escort.VipMoving = true;
            Check.Equal(VehicleGoal.Patrol, HelmRules.Goal(escort), "and patrols the wide ring while the VIP moves");
            escort.Threat = true;
            Check.Equal(VehicleGoal.Rush, HelmRules.Goal(escort), "and rushes a threat");

            Check.Equal(100.0, HelmRules.RingMeters(true), "rover ring 100 m (user)");
            Check.Equal(200.0, HelmRules.RingMeters(false), "ship ring 200 m (user)");
            Check.Equal(50.0, HelmRules.CoverMeters(true), "a rover covers from half its ring");
            Check.Near(0f, (float)HelmRules.RingAngle(0, 2, 0), 1e-6f, "the first vehicle starts at angle 0");
            Check.Near((float)Math.PI, (float)HelmRules.RingAngle(1, 2, 0), 1e-5f, "two vehicles start opposite each other");
            Check.Near((float)(Math.PI / 4), (float)HelmRules.RingAngle(0, 1, 1), 1e-5f, "each step is an eighth of the ring");
            Check.Equal(0, HelmRules.NextStep(HelmRules.RingPoints - 1), "the ring wraps round");
            Check.Near(0f, (float)HelmRules.Zigzag(0), 1e-6f, "a rush starts on course");
            Check.Near((float)HelmRules.ZigzagMeters, (float)HelmRules.Zigzag(HelmRules.ZigzagSeconds / 2), 1e-4f, "then swings right");
            Check.Near((float)-HelmRules.ZigzagMeters, (float)HelmRules.Zigzag(HelmRules.ZigzagSeconds * 1.5), 1e-4f, "then left");
        }

        private static void Rover()
        {
            Check.Section("rover controls");
            const double Inf = double.PositiveInfinity;
            var arrived = RoverControl.Drive(0, 5, 3, 30, 8, Inf, 0);
            Check.That(arrived.Brake && arrived.Throttle == 0, "brakes on arrival");
            var go = RoverControl.Drive(0, 500, 0, 30, 8, Inf, 0);
            Check.That(go.Throttle == 1 && !go.Brake && go.Steer == 0, "full throttle straight at a far goal");
            var right = RoverControl.Drive(Math.PI / 12, 500, 10, 30, 8, Inf, 0);
            Check.Near(0.5f, (float)right.Steer, 1e-4f, "steers right in proportion (15° is half lock)");
            var hard = RoverControl.Drive(-Math.PI / 2, 500, 10, 30, 8, Inf, 0);
            Check.That(hard.Steer == -1 && hard.Throttle == 0, "full lock left in a sharp turn, off the throttle above turning speed");
            var block = RoverControl.Drive(0, 500, 10, 30, 8, 20, 0);
            Check.That(block.Brake && block.Throttle == 0, "brakes for something ahead within stopping distance (25 m plus 5 at 10 m/s)");
            var clear = RoverControl.Drive(0, 500, 10, 30, 8, 40, 0);
            Check.That(!clear.Brake && clear.Throttle == 1, "drives on when it's beyond stopping distance");
            var steep = RoverControl.Drive(0, 500, 16, 30, 8, Inf, Math.PI / 6);
            Check.That(steep.Throttle == 0, "half speed up a steep slope (15 m/s)");
            var limit = RoverControl.Drive(0, 500, 36, 30, 8, Inf, 0);
            Check.That(limit.Brake, "brakes well over the limit");
            var coming = RoverControl.Drive(0, 12, 8, 30, 8, Inf, 0);
            Check.That(coming.Throttle == 0, "slows coming in (about 5 m/s, 4 m out)");
        }

        private static void Stuck()
        {
            Check.Section("vehicle stuck");
            var w = new DriveWatch();
            w.Restart(0, 100);
            Check.That(!w.Update(10, 99.5), "half a metre isn't progress, and 10 s isn't stuck");
            Check.That(w.Update(15, 99.5), "15 s without a metre is stuck (user)");
            Check.That(!w.Update(16, 99.5), "reported once");
            Check.That(!w.Update(17, 90), "progress counts again");
            Check.That(!w.Update(31, 90) && w.Update(32, 90), "and it can be stuck again later");
        }

        private static void Deck()
        {
            Check.Section("deck walk");

            // The test rover's deck (y = 1 above a floor at y = 0, x -1..1, z -3..3): the seat at (0,1,-2), the kit
            // at (1,1,1), the battery at (-1,1,2); the pilot starts behind the kit at (1,1,2).
            var blocked = new HashSet<DeckCell> { new DeckCell(0, 1, -2), new DeckCell(1, 1, 1), new DeckCell(-1, 1, 2) };
            Func<DeckCell, bool> walkable = c => c.Y == 1 && c.X >= -1 && c.X <= 1 && c.Z >= -3 && c.Z <= 3 && !blocked.Contains(c);
            var seat = new DeckCell(0, 1, -2);
            Func<DeckCell, bool> besideSeat = c => System.Math.Abs(c.X - seat.X) + System.Math.Abs(c.Z - seat.Z) == 1;
            var down = new DeckCell(0, -1, 0);
            var path = new List<DeckCell>();
            Check.That(DeckPath.Find(new DeckCell(1, 1, 2), down, walkable, besideSeat, path), "a walk from behind the kit to the seat");
            Check.That(path.Count > 0 && besideSeat(path[path.Count - 1]), "it ends beside the seat");
            Check.That(!path.Contains(new DeckCell(1, 1, 1)) && path.All(walkable), "and never goes through a block");
            bool noCorner = true;
            var prev = new DeckCell(1, 1, 2);
            foreach (var c in path)
            {
                var d = c - prev;
                if (d.X != 0 && d.Z != 0 && !(walkable(new DeckCell(prev.X + d.X, 1, prev.Z)) && walkable(new DeckCell(prev.X, 1, prev.Z + d.Z))))
                    noCorner = false;
                prev = c;
            }

            Check.That(noCorner, "no diagonal cuts past a block's corner");
            Check.Equal(4, path.Count, "the shortest way: (1,1,2) to (0,1,-1) is four steps with diagonals");
            Check.That(DeckPath.Find(new DeckCell(0, 1, -1), down, walkable, besideSeat, path) && path.Count == 0, "already beside it: no steps");
            blocked.Add(new DeckCell(0, 1, 0));
            blocked.Add(new DeckCell(-1, 1, 0));
            blocked.Add(new DeckCell(1, 1, 0));
            Check.That(!DeckPath.Find(new DeckCell(1, 1, 2), down, walkable, besideSeat, path), "a wall across the deck: no walk");
            var sides = DeckPath.Sides(new DeckCell(1, 0, 0));
            Check.That(sides.All(c => c.X == 0) && sides.Distinct().Count() == 8, "on a wall-mounted deck (down along x) moves stay square to x");
        }

        private static void Orders()
        {
            Check.Section("pilot orders");
            var p = Pilot("p");
            Check.Equal(null, Rules.FlyProblem(p, 1, true, 50, null, "Skiff", false, HelmDriver.RemoteControl), "a posted pilot flies on a manager's order");
            Check.Equal("Skiff is a station; it can't fly.", Rules.FlyProblem(p, 1, true, 50, null, "Skiff", true, HelmDriver.RemoteControl), "not a station");
            Check.That(Rules.FlyProblem(p, 1, true, 50, null, "Skiff", false, HelmDriver.None).Contains("nothing P can fly it with"), "needs something to drive with");
            Check.That(Rules.FlyProblem(p, 1, false, 50, null, "Skiff", false, HelmDriver.RemoteControl) != null, "a non-manager may not send a posted pilot");
            Check.Equal("P has no helm: post them at a cockpit or remote control first.", Rules.FlyProblem(Pilot("p", CrewState.Reserve), 1, true, 50, null, "Skiff", false, HelmDriver.RemoteControl), "a pilot in reserve has no helm");
            var medic = Pilot("m");
            medic.Role = CrewRole.Medic;
            Check.Equal("M isn't a pilot.", Rules.FlyProblem(medic, 1, true, 50, null, "Skiff", false, HelmDriver.RemoteControl), "only pilots fly");
            Check.Equal("That crew member works for another faction.", Rules.FlyProblem(p, 2, true, 50, null, "Skiff", false, HelmDriver.RemoteControl), "own faction only");

            SquadRules.Join(p, 50);
            Check.Equal(null, Rules.FlyProblem(p, 1, false, 50, null, "Skiff", false, HelmDriver.Rover), "a squad pilot flies on its leader's order, manager or not");
            Check.Equal("P is in Dee's squad.", Rules.FlyProblem(p, 1, true, 60, "Dee", "Skiff", false, HelmDriver.Rover), "but nobody else's");
            Check.Equal(null, Rules.StopFlightProblem(p, 1, false, 50, null), "the leader may stop it");

            var v = Pilot("v");
            EscortRules.JoinVehicle(v, 50);
            Check.Equal("V crews your escort's vehicle; the escort's leader decides where it goes.", Rules.FlyProblem(v, 1, true, 50, null, "Skiff", false, HelmDriver.AiBlocks), "an escort vehicle goes where the leader decides");
            Check.Equal("V is escorting Bo.", Rules.StopFlightProblem(v, 1, true, 60, "Bo"), "someone else's escort vehicle");

            var r = Pilot("f");
            r.Flying = true;
            r.FlyName = "Base";
            r.FlySpeed = 40;
            r.Land();
            Check.That(!r.Flying && r.FlyName.Length == 0 && r.FlySpeed == 0, "landing clears the order");

            string marker;
            int speed;
            Check.That(ChatCommands.TryParseFly("fly home base 40", out marker, out speed) && marker == "home base" && speed == 40, "/hh fly takes a marker and a speed");
            Check.That(ChatCommands.TryParseFly("fly home base", out marker, out speed) && marker == "home base" && speed == 0, "the speed is optional");
            Check.That(ChatCommands.TryParseFly("fly 7", out marker, out speed) && marker == "7" && speed == 0, "a marker named by a number alone is a name");
            Check.That(!ChatCommands.TryParseFly("fly ", out marker, out speed) && !ChatCommands.TryParseFly("stop", out marker, out speed), "fly needs a marker");
            string command;
            Check.That(ChatCommands.TryParse("/hh Disembark", out command) && command == ChatCommands.Disembark, "/hh disembark");
        }

        private static void EscortVehicles()
        {
            Check.Section("escort vehicles");
            var p = Pilot("p");
            Check.Equal(null, Rules.EscortVehicleProblem(p, 1, true, 50, null, true, true, 0, "Skiff", false, HelmDriver.AiBlocks), "a posted pilot crews its vehicle in an escort");
            Check.Equal("P needs a post at a vehicle's helm first.", Rules.EscortVehicleProblem(p, 1, true, 50, null, false, true, 0, "Skiff", false, HelmDriver.AiBlocks), "it needs a helm post");
            Check.Equal("You have no escort yet: have a Security or Mercenary leader escort you first.", Rules.EscortVehicleProblem(p, 1, true, 50, null, true, false, 0, "Skiff", false, HelmDriver.AiBlocks), "it needs an escort with a leader");
            Check.Equal("Your escort already has 2 vehicles.", Rules.EscortVehicleProblem(p, 1, true, 50, null, true, true, 2, "Skiff", false, HelmDriver.AiBlocks), "at most two vehicles");
            Check.Equal("Skiff is a station; it can't escort you.", Rules.EscortVehicleProblem(p, 1, true, 50, null, true, true, 0, "Skiff", true, HelmDriver.AiBlocks), "not a station");
            var g = Pilot("g");
            g.Role = CrewRole.Security;
            Check.Equal("Only pilots crew escort vehicles; G isn't one.", Rules.EscortVehicleProblem(g, 1, true, 50, null, true, true, 0, "Skiff", false, HelmDriver.AiBlocks), "only pilots");

            EscortRules.JoinVehicle(p, 50);
            Check.That(p.InEscort && p.IsEscortVehicle && p.Patrol == EscortPatrol.Vehicle && p.PostId == 9, "it joins the VIP's escort and keeps its post");
            Check.Equal("P is already in your escort.", Rules.EscortVehicleProblem(p, 1, true, 50, null, true, true, 1, "Skiff", false, HelmDriver.AiBlocks), "once");

            var leader = new CrewRecord { Id = "l", Name = "L", FactionId = 1, Role = CrewRole.Security, Tier = 1, State = CrewState.Deployed };
            EscortRules.Start(leader, 50);
            var m = new CrewRecord { Id = "m", Name = "M", FactionId = 1, Role = CrewRole.Mercenary, Tier = 0, State = CrewState.Deployed };
            EscortRules.Enlist(m, leader);
            var all = new List<CrewRecord> { leader, m, p };
            Check.That(!EscortRules.MembersOf(all, leader).Contains(p), "a vehicle isn't among the leader's foot members");
            EscortRules.Split(leader, EscortRules.MembersOf(all, leader));
            Check.Equal(EscortPatrol.Vehicle, p.Patrol, "the foot split leaves it alone");
            Check.That(!EscortRules.Candidates(all, 1, leader).Contains(p), "the leader doesn't recruit it");
            var p2 = Pilot("o");
            EscortRules.JoinVehicle(p2, 50);
            var vehicles = new List<CrewRecord> { p2, p };
            Check.That(EscortRules.PlaceVehicles(vehicles) && vehicles[0] == p2 && p2.PatrolIndex == 0 && p.PatrolIndex == 1 && p.PatrolCount == 2, "vehicles are spaced around the ring by id");
            Check.That(!EscortRules.PlaceVehicles(vehicles), "and placing them again changes nothing");

            leader.EscortRank = EscortRank.None;
            leader.VipIdentityId = 0;
            var escort = new List<CrewRecord> { m, p };
            var standDown = new List<CrewRecord>();
            Check.Equal(null, EscortRules.Repair(escort, e => 4, standDown), "with nobody who can lead");
            Check.That(standDown.Contains(p) && standDown.Contains(m), "the vehicles stand down with the escort");

            var a = CrewAssignment.From(p, Settings.Defaults(), Routine.Sleep, 77);
            Check.That(a.AtHelm && a.PostId == 9 && a.GridId == 8 && a.Activity == Routine.Duty, "an escort vehicle's pilot is told to keep its helm, on duty, at its own grid");
            var posted = Pilot("q");
            posted.Flying = true;
            a = CrewAssignment.From(posted, Settings.Defaults(), Routine.Lounge, 0);
            Check.That(a.AtHelm && a.Activity == Routine.Duty, "a flying pilot keeps its helm through free time");
            posted.Land();
            a = CrewAssignment.From(posted, Settings.Defaults(), Routine.Lounge, 0);
            Check.That(!a.AtHelm && a.Activity == Routine.Lounge, "and landed it has its free time again");
        }

        private static void Wire()
        {
            Check.Section("pilot wire");
            var r = Pilot("w");
            r.Flying = true;
            r.FlyX = 1234567.5;
            r.FlyY = -2.25;
            r.FlyZ = 1e-3;
            r.FlyName = "Home\tbase";
            r.FlySpeed = 55;
            r.IdentityId = 4242;
            EscortRules.JoinVehicle(r, 50);
            var back = RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { r })).Single();
            foreach (var f in typeof(CrewRecord).GetFields())
                Check.Equal(f.GetValue(r), f.GetValue(back), "record field " + f.Name + " round trips");

            var a = CrewAssignment.From(r, Settings.Defaults(), Routine.Duty, 0);
            var msg = PluginProtocol.Parse(PluginProtocol.Assign(a));
            Check.That(msg.Assignment != null && msg.Assignment.AtHelm && msg.Assignment.Patrol == EscortPatrol.Vehicle && msg.Assignment.EscortRank == EscortRank.Vehicle, "the assignment carries AtHelm and the vehicle patrol");

            var q = new Request { Kind = RequestKind.Fly, CrewId = "w", X = 1.5, Y = -2, Z = 3e6, Name = "Base", Speed = 40 };
            var qb = MessageCodec.Decode(MessageCodec.EncodeRequest(q)) as Request;
            Check.That(qb != null && qb.Kind == RequestKind.Fly && qb.X == 1.5 && qb.Y == -2 && qb.Z == 3e6 && qb.Name == "Base" && qb.Speed == 40, "a fly request round trips");
            foreach (var k in new[] { RequestKind.StopFlight, RequestKind.Disembark, RequestKind.EscortVehicle })
                Check.That((MessageCodec.Decode(MessageCodec.EncodeRequest(new Request { Kind = k })) as Request)?.Kind == k, k + " round trips");
        }
    }
}
