using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>Pilot scenarios (Phase 8): a Workshop ship (<see cref="WorkshopVehicle.LargeShip"/>, or with the AI blocks
    /// <see cref="WorkshopVehicle.AiShip"/>) beside the station, owned by the founder and shared with the faction, and a
    /// Navigator (60 m/s) posted at its cockpit, out of the ship's own survival kit or medical room.</summary>
    public abstract class PilotScenario : ModHookScenario
    {
        protected WorkshopVehicle Ship { get; set; }

        /// <summary>The seat the pilot is posted at and flies from.</summary>
        protected virtual MyCockpit HelmSeat => Ship.Cockpit;

        /// <summary>The ship is all there and working: its cockpit, a spawn point, thrust.</summary>
        protected bool ShipWorks => Ship != null && Ship.Cockpit != null && Ship.SpawnPoint != null && Ship.SpawnPoint.IsWorking
            && Ship.Main.GetFatBlocks().OfType<IMyThrust>().Any(t => t.IsWorking);

        public override void Cleanup()
        {
            base.Cleanup();
            Ship?.Close();
        }

        /// <summary>The station, then the ship <paramref name="offset"/> from it, facing -Z, with its blocks working.</summary>
        protected IEnumerable<int> SetUpShip(Vector3D at, string tag, Vector3D offset, bool aiBlocks)
        {
            foreach (var w in SetUpHooked(at, tag))
                yield return w;
            if (!Hooked)
                yield break;
            string problem;
            Ship = WorkshopVehicle.Spawn(aiBlocks ? WorkshopVehicle.AiShip : WorkshopVehicle.LargeShip, Station.Grid.WorldMatrix.Translation + offset, Vector3D.Up, Vector3D.Forward,
                Founder.IdentityId, "HH Pilot Ship " + tag, out problem);
            if (!Check(Ship != null, "the Workshop ship spawned" + (problem == null ? string.Empty : " (" + problem + ")")))
                yield break;
            Ship.Ready();
            for (int i = 0; i < 180 && !ShipWorks; i += 10)
                yield return 10;
            if (!Check(ShipWorks, "the Workshop ship is complete and powered (cockpit, spawn point, thrust)"))
                Log("cockpit " + (Ship.Cockpit != null) + ", spawn point " + (Ship.SpawnPoint?.BlockDefinition.SubtypeName ?? "none") + " working " + (Ship.SpawnPoint?.IsWorking ?? false)
                    + ", thrusters working " + Ship.Main.GetFatBlocks().OfType<IMyThrust>().Count(t => t.IsWorking) + "/" + Ship.Main.GetFatBlocks().OfType<IMyThrust>().Count()
                    + ", physics " + (Ship.Main.Physics != null));
        }

        /// <summary>Hires a Navigator and posts it at the ship's cockpit on a watch that is on duty; its body, or null.</summary>
        protected IEnumerable<int> PostPilot(string name)
        {
            string id = Hire(CrewRole.Pilot, name, 1);
            PilotId = id;
            if (!Check(id != null, "a Navigator was hired"))
                yield break;
            Mark();
            Send(new Request { Kind = RequestKind.Assign, CrewId = id, BlockId = HelmSeat.EntityId, Watch = DutyWatch() });
            yield return 30;
            Check(LastReply().Contains(name + " reports for duty at"), "posted at the ship's cockpit (" + LastReply() + ")");
        }

        protected string PilotId { get; private set; }

        private readonly Dictionary<string, long> m_bodies = new Dictionary<string, long>();

        /// <summary>The named crew member's body, seated or not (a seated character isn't a top-level entity, so
        /// <see cref="ModHookScenario.Body"/> misses it): found once by name, then by its entity id.</summary>
        protected IMyCharacter Crew(string name)
        {
            long id;
            if (m_bodies.TryGetValue(name, out id))
            {
                var c = MyAPIGateway.Entities.GetEntityById(id) as IMyCharacter;
                if (c != null && !c.MarkedForClose && !c.IsDead)
                    return c;
            }

            var found = Body(name);
            if (found != null)
                m_bodies[name] = found.EntityId;
            return found;
        }

        /// <summary>Waits until <paramref name="name"/> sits in the cockpit; true when it does.</summary>
        protected IEnumerable<int> UntilSeated(string name, int frames)
        {
            for (int i = 0; i < frames; i += 20)
            {
                var b = Crew(name);
                if (b != null && b.Parent == HelmSeat)
                    yield break;
                if (i % 120 == 0)
                    Log(name + ": " + (b == null ? "no body" : Vector3D.Distance(b.GetPosition(), HelmSeat.PositionComp.GetPosition()).ToString("0.0") + " m from the cockpit, seat " + (b.Parent?.DisplayName ?? "none")) +
                        ", ship " + (HelmSeat.CubeGrid.Physics?.LinearVelocity.Length().ToString("0.0") ?? "-") + " m/s");
                yield return 20;
            }
        }

        protected bool Seated(string name)
        {
            var b = Crew(name);
            return b != null && b.Parent == HelmSeat;
        }

        /// <summary>A point straight ahead of the ship (-Z), away from the station.</summary>
        protected Vector3D Ahead(double meters) => Ship.Position + new Vector3D(0, 0, -meters);
    }

    /// <summary>
    /// The plan's scenario: a posted pilot is sent to a GPS point, walks to its helm and sits, and the ship's Remote Control
    /// flies it there with the pilot seated; arrival is reported and the order is gone.
    /// </summary>
    public sealed class PilotFliesRemoteControl : PilotScenario
    {
        public override int MaxFrames => 4800;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpShip(new Vector3D(-5000, 0, 6000), "HPA", new Vector3D(150, 0, 0), false))
                yield return w;
            if (!Hooked || !ShipWorks)
                yield break;
            foreach (var w in PostPilot("Pia Pilot"))
                yield return w;
            foreach (var w in UntilSeated("Pia Pilot", 900))
                yield return w;
            Check(Seated("Pia Pilot"), "on duty, the pilot sits at its helm");

            var target = Ahead(400);
            Mark();
            Send(new Request { Kind = RequestKind.Fly, CrewId = PilotId, X = target.X, Y = target.Y, Z = target.Z, Name = "Scenario Point", Speed = 40 });
            yield return 30;
            Check(LastReply().Contains("Pia Pilot flies HH Pilot Ship HPA to Scenario Point") && LastReply().Contains("at up to 40 m/s"), "the order is taken (" + LastReply() + ")");
            Check(Logged("(RemoteControl)"), "with the Remote Control");
            var told = Told(IdentityOf(Crew("Pia Pilot").EntityId));
            Check(told != null && told.AtHelm && told.Activity == Routine.Duty, "the plugin was told to keep the helm");
            double start = Vector3D.Distance(Ship.Position, target);
            foreach (var w in WaitFor("Pia Pilot arrived at Scenario Point.", 3000))
                yield return w;
            double end = Vector3D.Distance(Ship.Position, target);
            Log("ship " + start.ToString("0") + " m from the point at the order, " + end.ToString("0") + " m at the end, frame " + Frame);
            Check(Logged("Pia Pilot arrived at Scenario Point."), "it arrived");
            Check(end <= HelmRules.ArriveShipMeters + 5, "the ship is at the point");
            Check(Seated("Pia Pilot"), "with the pilot still at the helm");
            yield return 130;
            told = Told(IdentityOf(Crew("Pia Pilot").EntityId));
            Check(told != null && !told.AtHelm, "the order is gone");
            Check(Ship.Main.Physics == null || Ship.Main.Physics.LinearVelocity.Length() < 3, "and the ship stopped (" + (Ship.Main.Physics?.LinearVelocity.Length().ToString("0.0") ?? "-") + " m/s)");
        }
    }

    /// <summary>
    /// The AI Flight and Task blocks fly the ship; the pilot's body is removed in mid-flight (standby) and the flight goes
    /// on to arrival, reported from the helm (user, 2026-11-27).
    /// </summary>
    public sealed class PilotFlightGoesOnInStandby : PilotScenario
    {
        public override int MaxFrames => 4800;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpShip(new Vector3D(-5000, 0, 6600), "HPB", new Vector3D(150, 0, 0), true))
                yield return w;
            if (!Hooked || !ShipWorks)
                yield break;
            foreach (var w in PostPilot("Abe Autopilot"))
                yield return w;
            foreach (var w in UntilSeated("Abe Autopilot", 900))
                yield return w;
            if (!Check(Seated("Abe Autopilot"), "on duty, the pilot sits at its helm"))
                yield break;

            var target = Ahead(400);
            Mark();
            Send(new Request { Kind = RequestKind.Fly, CrewId = PilotId, X = target.X, Y = target.Y, Z = target.Z, Name = "Far Point", Speed = 40 });
            yield return 30;
            Check(Logged("(AiBlocks)"), "with the AI blocks (" + LastReply() + ")");
            var from = Ship.Position;
            for (int i = 0; i < 900 && Vector3D.Distance(Ship.Position, from) < 30; i += 20)
                yield return 20;
            if (!Check(Vector3D.Distance(Ship.Position, from) >= 30, "the AI blocks fly it (" + Vector3D.Distance(Ship.Position, from).ToString("0") + " m)"))
                yield break;

            ExpectRemoval = true;
            MercenaryBotLives.Despawn(Crew("Abe Autopilot").EntityId);
            foreach (var w in WaitFor("Abe Autopilot lost their body", 400))
                yield return w;
            Check(Logged("Abe Autopilot lost their body"), "the pilot went to standby in mid-flight");
            int said = GameLogLines("Abe Autopilot: ").Count;
            foreach (var w in WaitFor("Abe Autopilot arrived at Far Point.", 3000))
                yield return w;
            Check(Logged("Abe Autopilot arrived at Far Point."), "the flight went on and arrived");
            Check(Vector3D.Distance(Ship.Position, target) <= HelmRules.ArriveShipMeters + 5, "at the point (" + Vector3D.Distance(Ship.Position, target).ToString("0") + " m)");
            var lines = GameLogLines("Abe Autopilot: ");
            Check(lines.Count > said && lines.Last().Contains("Far Point"), "and said so from the helm (" + (lines.Count > said ? lines.Last().Trim() : "nothing") + ")");
        }
    }

    /// <summary>
    /// A squad pilot boards the leader's ship at its helm when the leader takes a passenger seat, flies it on the leader's
    /// /hh fly, stays aboard when the leader gets out, and gets out on /hh disembark (user, 2026-11-27).
    /// </summary>
    public sealed class SquadPilotFliesLeadersShip : PilotScenario
    {
        public override int MaxFrames => 5400;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpShip(new Vector3D(-5000, 0, 7200), "HPC", new Vector3D(150, 0, 0), false))
                yield return w;
            if (!Hooked || !ShipWorks)
                yield break;
            long leader = Identity;
            if (!Check(Ship.Passenger != null, "the ship has a passenger seat"))
                yield break;
            Character.Teleport(Ship.Passenger.WorldMatrix);
            // Teleported in, so no way out is recorded (a seat puts a bot back where it sat down from, unchecked: here
            // inside the seat block); the game finds one when it gets up, as for crew the plugin seats by teleport.
            Ship.Passenger.AttachPilot(Character, 0, storeOriginalPilotWorld: false);
            yield return 30;
            if (!Check(Character.Parent == Ship.Passenger, "the leader sits in the passenger seat"))
                yield break;
            string sam = Hire(CrewRole.Pilot, "Sam Squadpilot", 1);
            if (!Check(sam != null, "a pilot was hired"))
                yield break;
            Mark();
            SendAs(leader, new Request { Kind = RequestKind.JoinSquad, CrewId = sam });
            yield return 60;
            Check(Logged("Sam Squadpilot appeared at"), "it joined the squad aboard the ship (" + LastReply() + ")");
            foreach (var w in UntilSeated("Sam Squadpilot", 1800))
                yield return w;
            if (!Check(Seated("Sam Squadpilot"), "the squad pilot took the helm"))
                yield break;

            var target = Ahead(300);
            Mark();
            SendAs(leader, new Request { Kind = RequestKind.Fly, X = target.X, Y = target.Y, Z = target.Z, Name = "Leader Point" });
            yield return 30;
            Check(LastReply().Contains("Sam Squadpilot flies HH Pilot Ship HPC to Leader Point"), "/hh fly aboard picks the squad pilot (" + LastReply() + ")");
            foreach (var w in WaitFor("Sam Squadpilot arrived at Leader Point.", 3000))
                yield return w;
            Check(Logged("Sam Squadpilot arrived at Leader Point."), "it flew the leader there");

            // Out only once the ship has stopped, as a player would (arrival is 25 m out, still braking).
            for (int i = 0; i < 600 && Ship.Speed > 0.3; i += 20)
                yield return 20;
            Log("the ship stopped at " + Ship.Speed.ToString("0.00") + " m/s, frame " + Frame);
            Ship.Passenger.RemovePilot();
            yield return 240;
            Check(!Character.IsDead && Character.StatComp != null && Character.StatComp.HealthRatio > 0.99f, "the leader got out unhurt (the game found it a way out)");
            Check(Seated("Sam Squadpilot"), "the leader got out; the pilot stays at the helm");
            Mark();
            SendAs(leader, new Request { Kind = RequestKind.Disembark });
            yield return 30;
            Check(LastReply().Contains("Sam Squadpilot gets out."), "/hh disembark (" + LastReply() + ")");
            yield return 60;
            Check(!Seated("Sam Squadpilot") && Crew("Sam Squadpilot") != null, "and it is out of the seat");
        }
    }

    /// <summary>
    /// A posted pilot crews its ship in the VIP's escort: with the VIP staying put the ship holds a position covering them
    /// (half its 200 m ring out); when the VIP moves it patrols the wide ring (user, 2026-11-27).
    /// </summary>
    public sealed class EscortVehicleCoversAndPatrols : PilotScenario
    {
        public override int MaxFrames => 6600;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpShip(new Vector3D(-5000, 0, 7800), "HPD", new Vector3D(150, 0, 0), false))
                yield return w;
            if (!Hooked || !ShipWorks)
                yield break;
            long vip = Identity;
            string lea = Hire(CrewRole.Security, "Lex Leader", 1);
            if (!Check(lea != null, "a Sergeant was hired"))
                yield break;
            SendAs(vip, new Request { Kind = RequestKind.Escort, CrewId = lea });
            yield return 30;
            Check(LastReply().Contains("Lex Leader leads your escort"), "the Sergeant leads the escort (" + LastReply() + ")");
            foreach (var w in PostPilot("Vic Vehicle"))
                yield return w;
            foreach (var w in UntilSeated("Vic Vehicle", 900))
                yield return w;

            Mark();
            SendAs(vip, new Request { Kind = RequestKind.EscortVehicle, CrewId = PilotId });
            yield return 30;
            Check(LastReply().Contains("Vic Vehicle brings HH Pilot Ship HPD into your escort") && LastReply().Contains("patrolling 200 m out"), "the ship joins the escort (" + LastReply() + ")");
            Check(Seated("Vic Vehicle"), "its pilot is at the helm");

            Vector3D Vip() => Character.PositionComp.GetPosition();
            double Off() => Vector3D.Distance(Ship.Position, Vip());
            for (int i = 0; i < 2400 && System.Math.Abs(Off() - HelmRules.CoverMeters(false)) > HelmRules.ArriveShipMeters; i += 30)
                yield return 30;
            Log("covering " + Off().ToString("0") + " m from the VIP at frame " + Frame);
            Check(System.Math.Abs(Off() - HelmRules.CoverMeters(false)) <= HelmRules.ArriveShipMeters + 5, "with the VIP staying put, it covers them from half its ring");

            // The VIP walks off (moved 1 m a frame, 60 m/s... a step every second keeps it "moving").
            double farthest = 0;
            var home = Character.WorldMatrix;
            for (int i = 0; i < 1800; i += 60)
            {
                var m = Character.WorldMatrix;
                m.Translation += new Vector3D(-12, 0, 0);
                Character.Teleport(m);
                yield return 60;
                farthest = System.Math.Max(farthest, Off());
            }

            Log("patrolling: farthest " + farthest.ToString("0") + " m from the moving VIP");
            Check(farthest >= HelmRules.ShipRingMeters * 0.75, "with the VIP moving, it patrols the wide ring");
            Character.Teleport(home);
        }
    }

    /// <summary>
    /// Pilots on a moon spawned for the test, with Workshop vehicles (user, 2026-11-27: Workshop blueprints, small and
    /// large grid). The pilot is posted at the vehicle's cockpit, gets to it (out of the vehicle's survival kit across
    /// its deck, or from the ground beside it), and is sent to a point 150 m ahead and 40 m to the side.
    /// </summary>
    public abstract class MoonScenario : PilotScenario
    {
        private const float PlanetSize = 19000f;

        private MyPlanet m_planet;

        public override int MaxFrames => 6600;

        protected Vector3D Sky { get; private set; }

        /// <summary>The moon spawned for the test (field jobs paint ore into it).</summary>
        protected MyPlanet Moon => m_planet;

        public override void Cleanup()
        {
            base.Cleanup();
            if (m_planet != null && !m_planet.MarkedForClose)
                m_planet.Close();
        }

        /// <summary>The station (in space, far off), a moon at <paramref name="corner"/> (its own, far from every other
        /// scenario's gravity), and the blueprint standing on top of it, settled.</summary>
        protected IEnumerable<int> SetUpOnMoon(string tag, Vector3D station, Vector3D corner, string blueprint)
        {
            foreach (var w in SetUpHooked(station, tag))
                yield return w;
            if (!Hooked)
                yield break;
            m_planet = MyAPIGateway.Session.VoxelMaps.SpawnPlanet("Moon", PlanetSize, 4242, corner) as MyPlanet;
            if (!Check(m_planet != null, "a moon was spawned"))
                yield break;
            yield return 30;
            Vector3D ground;
            Vector3D heading;
            double rough = FlatSpot(out ground, out heading);
            Log("flattest spot found: " + rough.ToString("0.00") + " m of unevenness at the start, steepest " + RouteSlope(ground, heading).ToString("0.0") + " deg on the way");
            string problem;
            Ship = WorkshopVehicle.Spawn(blueprint, ground, Sky, heading, Founder.IdentityId, out problem);
            if (!Check(Ship != null, "Workshop blueprint " + blueprint + " spawned" + (problem == null ? string.Empty : " (" + problem + ")")))
                yield break;
            yield return 1;
            LogWheels();
            for (int i = 0; i < 300 && !Working(); i += 10)
                yield return 10;
            LogGrids();
            if (!Check(Working(), Ship.Main.DisplayName + " is complete and powered"))
                yield break;
            for (int i = 0; i < 900 && (i < 240 || Ship.Speed > 0.3); i += 20)
                yield return 20;
            LogWheels();
            Log(Ship.Main.DisplayName + " (" + Ship.Main.GridSizeEnum + " grid, " + Ship.Grids.Count + " grids) settled at " + Ship.Speed.ToString("0.00") +
                " m/s, tilt " + Tilt().ToString("0") + " deg, frame " + Frame);
            Check(Ship.Speed < 0.5 && Tilt() < 25, "it stands on the moon");
        }

        /// <summary>Each spawned grid for the results: blocks, physics, and every suspension's state.</summary>
        private void LogGrids()
        {
            foreach (var g in Ship.Grids)
                Log("  grid " + g.DisplayName + ": " + g.BlocksCount + " blocks, " + (g.Physics == null ? "NO PHYSICS" : "physics") + (g.IsStatic ? ", static" : string.Empty));
            foreach (var w in Ship.Main.GetFatBlocks().OfType<IMyMotorSuspension>())
                Log("  suspension " + w.Position + ": " + (w.IsFunctional ? "functional" : "not functional") + ", " + (w.IsWorking ? "working" : "not working") + ", " + (w.IsAttached ? "attached" : "no wheel") + ", enabled " + w.Enabled);
        }

        /// <summary>How high each wheel's centre is above the moon's surface against its radius (less than the radius:
        /// it sits in the ground).</summary>
        private void LogWheels()
        {
            foreach (var w in Ship.Main.GetFatBlocks().OfType<IMyMotorSuspension>())
            {
                if (w.TopGrid == null)
                    continue;
                var c = w.TopGrid.PositionComp.WorldAABB.Center;
                double height = Vector3D.Dot(c - m_planet.GetClosestSurfacePointGlobal(c), Sky);
                double radius = w.TopGrid.PositionComp.LocalAABB.HalfExtents.Max();
                var cell = Vector3D.Transform(c, Ship.Main.PositionComp.WorldMatrixNormalizedInv) / Ship.Main.GridSize;
                Log("  wheel at " + w.Position + ": centre " + height.ToString("0.00") + " m above the surface, radius about " + radius.ToString("0.00") + " m, in hull cells " +
                    cell.X.ToString("0.0") + "," + cell.Y.ToString("0.0") + "," + cell.Z.ToString("0.0"));
            }

            var box = Ship.Main.PositionComp.WorldAABB;
            Log("  hull box centre " + Vector3D.Dot(box.Center - m_planet.GetClosestSurfacePointGlobal(box.Center), Sky).ToString("0.00") + " m above the surface");
        }

        /// <summary>Metres from the moon's centre to its surface toward <paramref name="point"/>.</summary>
        private double Radius(Vector3D point) => Vector3D.Distance(m_planet.GetClosestSurfacePointGlobal(point), m_planet.PositionComp.WorldAABB.Center);

        /// <summary>
        /// A level place to stand the vehicle with a level way to the travel point (<see cref="Travel"/>: 150 m ahead and
        /// 40 m right): moon terrain is cratered, and a rover set on a ridge hangs its wheels in the air. Searches points
        /// up to about 1 km around the top and four headings each, and keeps the one with the least unevenness within 20
        /// m of the start and grade on the way. Sets <see cref="Sky"/> there; returns the unevenness.
        /// </summary>
        private double FlatSpot(out Vector3D ground, out Vector3D heading)
        {
            var centre = m_planet.PositionComp.WorldAABB.Center;
            double best = double.MaxValue;
            double bestUneven = 0;
            ground = Vector3D.Zero;
            heading = Vector3D.Forward;
            var sky = Vector3D.Up;
            for (int i = -5; i <= 5; i++)
            {
                for (int j = -5; j <= 5; j++)
                {
                    var dir = Vector3D.Normalize(Vector3D.Up + new Vector3D(i * 0.02, 0, j * 0.02));
                    var at = m_planet.GetClosestSurfacePointGlobal(centre + (dir * PlanetSize));
                    var up = Vector3D.Normalize(at - centre);
                    var north = Vector3D.Normalize(Vector3D.Reject(Vector3D.Forward, up));
                    double here = Radius(at);
                    double uneven = 0;
                    for (int k = 0; k < 8; k++)
                    {
                        var a = k * System.Math.PI / 4;
                        var side = Vector3D.Cross(north, up);
                        uneven = System.Math.Max(uneven, System.Math.Abs(Radius(at + (((north * System.Math.Cos(a)) + (side * System.Math.Sin(a))) * 20)) - here));
                    }

                    for (int h = 0; h < 4; h++)
                    {
                        var f = Vector3D.Transform(north, MatrixD.CreateFromAxisAngle(up, h * System.Math.PI / 2));
                        Sky = up;
                        double score = uneven + (RouteSlope(at, f) / 5); // a metre of bumps weighs as 5 degrees of grade
                        if (score < best)
                        {
                            best = score;
                            bestUneven = uneven;
                            ground = at;
                            heading = f;
                            sky = up;
                        }
                    }
                }
            }

            Sky = sky;
            return bestUneven;
        }

        /// <summary>The steepest grade, in degrees, every 10 m along the way from <paramref name="start"/> to the travel
        /// point (150 m along <paramref name="forward"/>, 40 m to its right), on a 12 m wide track.</summary>
        private double RouteSlope(Vector3D start, Vector3D forward)
        {
            var right = Vector3D.Cross(forward, Sky);
            var to = (forward * 150) + (right * 40);
            var across = Vector3D.Normalize(Vector3D.Cross(Vector3D.Normalize(to), Sky));
            double steepest = 0;
            for (int lane = -1; lane <= 1; lane++)
            {
                double last = Radius(start + (across * (lane * 6)));
                for (int n = 1; n <= 17; n++)
                {
                    double r = Radius(start + (to * (n / 16.0)) + (across * (lane * 6)));
                    steepest = System.Math.Max(steepest, System.Math.Atan(System.Math.Abs(r - last) / (to.Length() / 16)) * 180 / System.Math.PI);
                    last = r;
                }
            }

            return steepest;
        }

        /// <summary>What the vehicle needs before the test goes on.</summary>
        protected abstract bool Working();

        protected double Tilt() => System.Math.Acos(System.Math.Min(1, Vector3D.Dot(Ship.Up, Sky))) * 180 / System.Math.PI;

        /// <summary>Posts the pilot and waits until it sits at the cockpit.</summary>
        protected IEnumerable<int> Board(string name, int frames)
        {
            foreach (var w in PostPilot(name))
                yield return w;
            foreach (var w in UntilSeated(name, frames))
                yield return w;
            Check(Seated(name), "on duty, the pilot gets to the cockpit and sits");
        }

        /// <summary>Sends the pilot to a point ahead and to the side and waits for arrival; checks it got there seated,
        /// within the speed it was given, and stopped. <paramref name="lift"/> raises the point above the ground (a ship).</summary>
        protected IEnumerable<int> Travel(string name, string verb, int speed, double lift, double arrive)
        {
            var m = Ship.Cockpit.WorldMatrix;
            var forward = Vector3D.Normalize(Vector3D.Reject(m.Forward, Sky));
            var right = Vector3D.Cross(forward, Sky);
            var target = m_planet.GetClosestSurfacePointGlobal(Ship.Position + (forward * 150) + (right * 40)) + (Sky * lift);
            Mark();
            Send(new Request { Kind = RequestKind.Fly, CrewId = PilotId, X = target.X, Y = target.Y, Z = target.Z, Name = "Moon Point", Speed = speed });
            yield return 30;
            Check(LastReply().Contains(name + verb + Ship.Main.DisplayName + " to Moon Point"), "the order is taken (" + LastReply() + ")");
            double start = Vector3D.Distance(Ship.Position, target);
            double fastest = 0;
            for (int i = 0; i < 3600 && !Logged(name + " arrived at Moon Point.") && !Logged(name + " can't get through"); i += 60)
            {
                yield return 60;
                fastest = System.Math.Max(fastest, Ship.Speed);
                if (i % 300 == 0)
                    LogDrive(target);
            }

            // A rover's cockpit may ride metres above the ground point: along the ground, as the pilot measures it.
            double end = lift > 0 ? Vector3D.Distance(Ship.Position, target) : Vector3D.Reject(target - Ship.Position, Sky).Length();
            Log(Ship.Main.DisplayName + " " + start.ToString("0") + " m from the point at the order, " + end.ToString("0") + " m at the end, fastest " + fastest.ToString("0.0") + " m/s");
            Check(Logged(name + " arrived at Moon Point."), "it arrived");
            Check(end <= arrive + 5, "at the point");
            Check(fastest <= speed + 3, "within the ordered speed");
            Check(Seated(name), "with the pilot still in the seat");
            yield return 130;
            Check(Ship.Speed < 1, "and it stopped (" + Ship.Speed.ToString("0.0") + " m/s)");
        }

        /// <summary>The vehicle's state for the results: distance and bearing to the point, speed along its nose and the
        /// seat's controls (steer x, throttle -z).</summary>
        private void LogDrive(Vector3D target)
        {
            var seat = (IMyShipController)Ship.Cockpit;
            var m = seat.WorldMatrix;
            var forward = Vector3D.Normalize(Vector3D.Reject(m.Forward, Sky));
            var right = Vector3D.Cross(forward, Sky);
            var to = Vector3D.Reject(target - Ship.Position, Sky);
            double bearing = System.Math.Atan2(Vector3D.Dot(to, right), Vector3D.Dot(to, forward)) * 180 / System.Math.PI;
            var velocity = Ship.Main.Physics != null ? (Vector3D)Ship.Main.Physics.LinearVelocity : Vector3D.Zero;
            Log(Ship.Main.DisplayName + " " + to.Length().ToString("0") + " m from the point, bearing " + bearing.ToString("0") + " deg, nose speed " +
                Vector3D.Dot(velocity, forward).ToString("0.0") + " m/s, controls " + seat.MoveIndicator.X.ToString("0.0") + "/" + seat.MoveIndicator.Z.ToString("0.0") +
                ", handbrake " + seat.HandBrake + ", tilt " + Tilt().ToString("0") + " deg, frame " + Frame);
        }
    }

    /// <summary>
    /// A large-grid rover (<see cref="WorkshopVehicle.LargeRover"/>): the pilot comes out of its survival kit, walks over
    /// its deck to the cockpit (the deck walk: the game has no paths on moving grids near planets) and drives it with
    /// the rover driver (the game's autopilot never drives wheels; straight with look-ahead, user 2026-11-27).
    /// </summary>
    public sealed class PilotDrivesRover : MoonScenario
    {
        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOnMoon("HPE", new Vector3D(-5000, 0, 8400), new Vector3D(400000, 0, 0), WorkshopVehicle.LargeRover))
                yield return w;
            if (!Hooked || Ship == null || !Working())
                yield break;
            foreach (var w in Board("Rhea Rover", 1800))
                yield return w;
            if (!Seated("Rhea Rover"))
                yield break;
            foreach (var w in Travel("Rhea Rover", " drives ", 12, 0, HelmRules.ArriveRoverMeters))
                yield return w;
            Check(Logged("(Rover)"), "with the rover driver");
        }

        protected override bool Working() => Ship.Cockpit != null && Ship.Kit != null && Ship.Kit.IsWorking
            && Ship.Main.GetFatBlocks().OfType<IMyMotorSuspension>().Count(s => s.IsWorking && s.IsAttached) == 4;
    }

    /// <summary>A small-grid rover (<see cref="WorkshopVehicle.SmallRover"/>), driven the same way.</summary>
    public sealed class PilotDrivesSmallRover : MoonScenario
    {
        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOnMoon("HPF", new Vector3D(-5000, 0, 9000), new Vector3D(440000, 0, 0), WorkshopVehicle.SmallRover))
                yield return w;
            if (!Hooked || Ship == null || !Working())
                yield break;
            foreach (var w in Board("Sid Smallrover", 1800))
                yield return w;
            if (!Seated("Sid Smallrover"))
                yield break;
            foreach (var w in Travel("Sid Smallrover", " drives ", 12, 0, HelmRules.ArriveRoverMeters))
                yield return w;
            Check(Logged("(Rover)"), "with the rover driver");
        }

        protected override bool Working() => Ship.Cockpit != null
            && Ship.Main.GetFatBlocks().OfType<IMyMotorSuspension>().Count(s => s.IsWorking && s.IsAttached) == 6;
    }

    /// <summary>A small-grid fighter (<see cref="WorkshopVehicle.SmallShip"/>) landed on the moon: the pilot boards it
    /// and flies it with its Remote Control to a point 30 m up.</summary>
    public sealed class PilotFliesSmallShip : MoonScenario
    {
        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOnMoon("HPG", new Vector3D(-5000, 0, 9600), new Vector3D(480000, 0, 0), WorkshopVehicle.SmallShip))
                yield return w;
            if (!Hooked || Ship == null || !Working())
                yield break;
            foreach (var w in Board("Fay Fighter", 1800))
                yield return w;
            if (!Seated("Fay Fighter"))
                yield break;
            foreach (var w in Travel("Fay Fighter", " flies ", 20, 30, HelmRules.ArriveShipMeters))
                yield return w;
            Check(Logged("(RemoteControl)"), "with the Remote Control");
        }

        protected override bool Working() => Ship.Cockpit != null && Ship.Main.GetFatBlocks().OfType<IMyThrust>().Any(t => t.IsWorking);
    }
}
