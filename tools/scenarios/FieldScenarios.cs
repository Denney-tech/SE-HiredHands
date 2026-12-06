using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// Field jobs on a moon spawned for the test (Phase 10; user decisions 2026-11-28), with the large Workshop rover
    /// (<see cref="WorkshopVehicle.LargeRover"/>: a refinery, a survival kit, two connectors) as the base or the leader's
    /// vehicle. Ore is painted into the moon's rock (iron, the planetary Iron_02) where the test wants it.
    /// </summary>
    public abstract class FieldScenario : MoonScenario
    {
        protected static readonly MyDefinitionId IronOre = new MyDefinitionId(typeof(MyObjectBuilder_Ore), "Iron");

        public override int MaxFrames => 14400;

        protected override bool Working() => Ship.Cockpit != null && Ship.Kit != null && Ship.Kit.IsWorking;

        /// <summary>A point on the ground <paramref name="side"/> m to the rover's right (left when negative) and
        /// <paramref name="ahead"/> m ahead of it.</summary>
        protected Vector3D Ground(double side, double ahead)
        {
            var forward = Vector3D.Normalize(Vector3D.Reject(Ship.Cockpit.WorldMatrix.Forward, Sky));
            var right = Vector3D.Cross(forward, Sky);
            return Moon.GetClosestSurfacePointGlobal(Ship.Position + (right * side) + (forward * ahead));
        }

        /// <summary>The middle of the iron <see cref="PaintIron"/> painted, once it is iron, else null.</summary>
        protected Vector3D? Iron { get; private set; }

        /// <summary>Paints iron into the rock in a ball of <paramref name="radius"/> m whose middle is <paramref name="depth"/>
        /// m under <paramref name="ground"/> (the paint is a request the game carries out later), then checks it: the
        /// middle in <see cref="Iron"/>.</summary>
        protected IEnumerable<int> PaintIron(Vector3D ground, double depth, double radius)
        {
            Iron = null;
            var material = MyDefinitionManager.Static.GetVoxelMaterialDefinition("Iron_02");
            if (material == null)
                yield break;
            var centre = ground - (Sky * depth);
            var before = Moon.GetMaterialAt(ref centre);
            var shape = MyAPIGateway.Session.VoxelMaps.GetSphereVoxelHand();
            shape.Center = centre;
            shape.Radius = (float)radius;

            // The game drops a voxel request while the moon is still busy with another change: ask again until it takes.
            for (int i = 0; i < 240 && Moon.GetMaterialAt(ref centre)?.MinedOre != "Iron"; i += 30)
            {
                MyAPIGateway.Session.VoxelMaps.PaintInShape(Moon, shape, material.Index);
                yield return 30;
            }

            var found = Moon.GetMaterialAt(ref centre);
            Log("painted iron " + radius.ToString("0.0") + " m round a point " + depth.ToString("0.0") + " m down: the rock there was " + (before?.Id.SubtypeName ?? "nothing") +
                ", is " + (found?.Id.SubtypeName ?? "nothing"));
            if (found?.MinedOre == "Iron")
                Iron = centre;
        }

        protected static int Carried(IMyCharacter body, MyDefinitionId item)
        {
            return body == null ? 0 : (int)body.GetInventory().GetItemAmount(item);
        }

        /// <summary>What the rover's stores (its connectors) hold of the item.</summary>
        protected int InRover(MyDefinitionId item)
        {
            return Ship.Grids.SelectMany(g => g.GetFatBlocks()).OfType<IMyShipConnector>().Sum(c => (int)c.GetInventory(0).GetItemAmount(item));
        }

        protected List<PluginMessage> EventsOf(IMyCharacter body)
        {
            long identity = body != null ? IdentityOf(body.EntityId) : 0;
            return Events.Where(e => e.IdentityId == identity).ToList();
        }

        /// <summary>Where the crew member is, for the results: metres from the point, height above the ground.</summary>
        protected void LogWhere(string name, Vector3D point)
        {
            var b = Crew(name);
            if (b == null)
            {
                Log(name + ": no body");
                return;
            }

            var at = b.GetPosition();
            double height = Vector3D.Dot(at - Moon.GetClosestSurfacePointGlobal(at), Sky);
            Log(name + ": " + Vector3D.Distance(at, point).ToString("0.0") + " m from the point, " + height.ToString("0.0") + " m above the ground, holding " +
                (b.EquippedTool?.DisplayName ?? "nothing") + ", carrying " + Carried(b, IronOre) + " kg iron, frame " + Frame);
        }
    }

    /// <summary>
    /// A Prospector posted at the rover's refinery, set to iron, finds a patch 12 m off within its ore detector's 20 m,
    /// digs down to it with its own hand drill, picks up what falls and hauls it to the rover's connectors once the
    /// patch near is dug out.
    /// </summary>
    public sealed class PostedMinerMinesAndHauls : FieldScenario
    {
        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOnMoon("HFA", new Vector3D(-5000, 0, 10200), new Vector3D(520000, 0, 0), WorkshopVehicle.LargeRover))
                yield return w;
            if (!Hooked || Ship == null || !Working())
                yield break;
            var refinery = Ship.Main.GetFatBlocks().OfType<IMyRefinery>().FirstOrDefault();
            if (!Check(refinery != null, "the rover has a refinery"))
                yield break;
            // Moon ground isn't rock everywhere a few metres down (ice, loose fill): the first spot that takes the paint.
            foreach (var spot in new[] { new Vector3D(-14, 6, 2.5), new Vector3D(-14, 6, 4), new Vector3D(-12, -8, 3), new Vector3D(14, 8, 3) })
            {
                foreach (var w in PaintIron(Ground(spot.X, spot.Y), spot.Z, 1.2))
                    yield return w;
                if (Iron.HasValue)
                    break;
            }

            var patch = Iron;
            if (!Check(patch.HasValue, "iron was painted into the moon about 15 m from the rover"))
                yield break;

            string id = Hire(CrewRole.Miner, "Mo Miner", 0);
            if (!Check(id != null, "a Prospector was hired"))
                yield break;
            Mark();
            Send(new Request { Kind = RequestKind.Assign, CrewId = id, BlockId = refinery.EntityId, Watch = DutyWatch() });
            yield return 30;
            Check(LastReply().Contains("Mo Miner reports for duty at"), "posted at the rover's refinery (" + LastReply() + ")");
            // "/hh mine nickel" aimed at the rover (no squad): its posted miner's ore, as the Ore button sets it.
            Send(new Request { Kind = RequestKind.SquadOrder, Order = SquadOrder.Mine, Name = "nickel", BlockId = refinery.EntityId });
            yield return 10;
            Check(LastReply().Contains("Mo Miner mines nickel now."), "/hh mine aimed at its grid sets the post's ore (" + LastReply() + ")");
            Send(new Request { Kind = RequestKind.SetOre, CrewId = id, Name = "iron" });
            yield return 10;
            Check(LastReply().Contains("Mo Miner mines iron now."), "set to iron (" + LastReply() + ")");
            yield return 30;
            var body = Crew("Mo Miner");
            if (!Check(body != null, "with a body"))
                yield break;
            var told = Told(IdentityOf(body.EntityId));
            Check(told != null && told.Ore == "Iron" && told.WorkRadius == FieldRules.MinerAreaMeters && told.HaulGridId == Ship.Main.EntityId && told.Tool == "HandDrillItem",
                "the plugin was told: iron, 100 m round its post, haul to the rover, the basic drill");
            Check(Carried(body, new MyDefinitionId(typeof(MyObjectBuilder_PhysicalGunObject), "HandDrillItem")) == 1, "it carries its own hand drill");

            int mined = 0;
            for (int i = 0; i < 10800 && InRover(IronOre) == 0; i += 60)
            {
                yield return 60;
                mined = System.Math.Max(mined, Carried(Crew("Mo Miner"), IronOre));
                if (i % 600 == 0)
                    LogWhere("Mo Miner", patch.Value);
            }

            LogWhere("Mo Miner", patch.Value);
            Log("events: " + string.Join(", ", EventsOf(Crew("Mo Miner")).Select(e => e.EventName + (string.IsNullOrEmpty(e.Detail) ? string.Empty : " (" + e.Detail + ")"))));
            Check(mined > 0 || InRover(IronOre) > 0, "it mined iron with its hand drill (carried up to " + mined + " kg)");
            Check(InRover(IronOre) > 0, "and hauled it to the rover's connectors (" + InRover(IronOre) + " kg)");
            Check(EventsOf(Crew("Mo Miner")).Any(e => e.EventName == FieldRules.HauledEvent && e.Detail.Contains("Iron")), "it said what it hauled");
        }
    }

    /// <summary>
    /// A squad on the moon with its leader beside the rover: a miner, an engineer and a guard. Salvage is refused for the
    /// leader's own rover and for a neutral NPC faction's grid; Explore marks the painted iron and an unowned Workshop
    /// wreck for the leader; Salvage grinds the wreck with the engineer's own grinder; Mine digs the iron where the
    /// leader aims.
    /// </summary>
    public sealed class SquadFieldJobsOnMoon : FieldScenario
    {
        private WorkshopVehicle m_wreck;

        public override int MaxFrames => 16800;

        public override void Cleanup()
        {
            base.Cleanup();
            m_wreck?.Close();
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOnMoon("HFB", new Vector3D(-5000, 0, 10800), new Vector3D(560000, 0, 0), WorkshopVehicle.LargeRover))
                yield return w;
            if (!Hooked || Ship == null || !Working())
                yield break;
            long leader = Identity;
            var stand = Ground(-8, 0);
            Character.Teleport(MatrixD.CreateWorld(stand + (Sky * 0.5), Vector3D.Normalize(Vector3D.Reject(Ship.Cockpit.WorldMatrix.Forward, Sky)), Sky));
            // As for the posted miner: the first spot near the leader whose rock takes the paint (a run on 2026-12-03 hit
            // ground at the first spot that didn't).
            foreach (var spot in new[] { new Vector3D(-14, 6, 2.0), new Vector3D(-14, 6, 3.0), new Vector3D(-14, -6, 2.5), new Vector3D(-4, 9, 2.5) })
            {
                foreach (var w in PaintIron(Ground(spot.X, spot.Y), spot.Z, 1.2))
                    yield return w;
                if (Iron.HasValue)
                    break;
            }

            var patch = Iron;
            if (!Check(patch.HasValue, "iron was painted into the moon near the leader"))
                yield break;
            string problem;
            m_wreck = WorkshopVehicle.Spawn(WorkshopVehicle.SmallShip, Ground(-30, 30), Sky, Vector3D.Forward, 0, "HH Wreck HFB", out problem);
            if (!Check(m_wreck != null, "an unowned Workshop ship lies 40 m off as a wreck" + (problem == null ? string.Empty : " (" + problem + ")")))
                yield break;
            yield return 120;

            string miner = Hire(CrewRole.Miner, "Mia Miner", 1);
            string engineer = Hire(CrewRole.Engineer, "Ed Salvager", 1);
            string guard = Hire(CrewRole.Security, "Gus Guard", 0);
            if (!Check(miner != null && engineer != null && guard != null, "a Driller, a Technician and a Guard were hired"))
                yield break;
            // One at a time: the kit takes a new arrival only once the last one has stepped out.
            foreach (var pair in new[] { new[] { miner, "Mia Miner" }, new[] { engineer, "Ed Salvager" }, new[] { guard, "Gus Guard" } })
            {
                for (int i = 0; i < 900 && Crew(pair[1]) == null; i += 60)
                {
                    SendAs(leader, new Request { Kind = RequestKind.JoinSquad, CrewId = pair[0] });
                    yield return 60;
                }
            }

            Check(Crew("Mia Miner") != null && Crew("Ed Salvager") != null && Crew("Gus Guard") != null, "all three appeared near the leader (" + LastReply() + ")");

            // Salvage refusals: the faction's own rover, then the wreck while a neutral NPC faction owns it.
            Mark();
            SendAs(leader, new Request { Kind = RequestKind.SquadOrder, Order = SquadOrder.Salvage, BlockId = Ship.Main.EntityId });
            yield return 5;
            Check(LastReply().Contains("is your faction's"), "the leader's own rover is no wreck (" + LastReply() + ")");
            var factions = MyAPIGateway.Session.Factions;
            factions.CreateNPCFaction("HFN", "HFB Traders", "A neutral NPC faction for the salvage test", string.Empty);
            yield return 5;
            var npc = factions.TryGetFactionByTag("HFN");
            if (npc != null)
            {
                factions.AddNewNPCToFaction(npc.FactionId);
                yield return 5;
                var mine = factions.TryGetPlayerFaction(leader);
                if (mine != null)
                    factions.SetReputation(mine.FactionId, npc.FactionId, 0);
                long owner = npc.Members.Keys.FirstOrDefault();
                ((IMyCubeGrid)m_wreck.Main).ChangeGridOwnership(owner, MyOwnershipShareModeEnum.None);
                yield return 5;
                SendAs(leader, new Request { Kind = RequestKind.SquadOrder, Order = SquadOrder.Salvage, BlockId = m_wreck.Main.EntityId });
                yield return 5;
                Check(LastReply().Contains("belongs to a faction you're not at war with"), "a neutral faction's grid is refused (" + LastReply() + ")");
                ((IMyCubeGrid)m_wreck.Main).ChangeGridOwnership(0, MyOwnershipShareModeEnum.None);
                yield return 5;
            }
            else
            {
                Check(false, "an NPC faction was made for the refusal");
            }

            // Explore: the iron and the wreck are marked for the leader.
            Mark();
            SendAs(leader, new Request { Kind = RequestKind.SquadOrder, Order = SquadOrder.Explore });
            yield return 10;
            Check(LastReply().Contains("Squad (3): scouting around you."), "Explore is taken (" + LastReply() + ")");
            bool ore = false;
            bool wreck = false;
            for (int i = 0; i < 1800 && !(ore && wreck); i += 60)
            {
                yield return 60;
                var markers = MyAPIGateway.Session.GPS.GetGpsList(leader).Select(g => g.Name).ToList();
                ore = markers.Contains("HH: Iron ore");
                wreck = markers.Contains("HH: HH Wreck HFB");
            }

            Log("leader's markers: " + string.Join(", ", MyAPIGateway.Session.GPS.GetGpsList(leader).Select(g => g.Name)));
            Check(ore, "a scout marked the iron");
            Check(wreck, "a scout marked the wreck");

            // Salvage the unowned wreck.
            int blocks = m_wreck.Main.BlocksCount;
            Mark();
            SendAs(leader, new Request { Kind = RequestKind.SquadOrder, Order = SquadOrder.Salvage, BlockId = m_wreck.Main.EntityId });
            yield return 10;
            Check(LastReply().Contains("Squad (3): salvaging HH Wreck HFB."), "Salvage is taken (" + LastReply() + ")");
            var ed = Crew("Ed Salvager");
            var told = ed != null ? Told(IdentityOf(ed.EntityId)) : null;
            Check(told != null && told.TargetEntityId == m_wreck.Main.EntityId && told.FieldTool == "AngleGrinder2Item", "the engineer was told the wreck and its grinder");
            for (int i = 0; i < 3000 && !m_wreck.Main.MarkedForClose && m_wreck.Main.BlocksCount >= blocks; i += 60)
            {
                yield return 60;
                if (i % 600 == 0)
                    LogWhere("Ed Salvager", m_wreck.Main.PositionComp.WorldAABB.Center);
            }

            Log("wreck: " + blocks + " blocks at the order, " + (m_wreck.Main.MarkedForClose ? 0 : m_wreck.Main.BlocksCount) + " now; Ed's events: " +
                string.Join(", ", EventsOf(Crew("Ed Salvager")).Select(e => e.EventName)));
            Check(m_wreck.Main.MarkedForClose || m_wreck.Main.BlocksCount < blocks, "the engineer ground blocks off the wreck");

            // Mine where the leader aims, iron named.
            Mark();
            SendAs(leader, new Request { Kind = RequestKind.SquadOrder, Order = SquadOrder.Mine, Name = "iron", Flag = true, X = patch.Value.X, Y = patch.Value.Y, Z = patch.Value.Z });
            yield return 10;
            Check(LastReply().Contains("Squad (3): mining iron here."), "Mine is taken (" + LastReply() + ")");
            var mia = Crew("Mia Miner");
            told = mia != null ? Told(IdentityOf(mia.EntityId)) : null;
            Check(told != null && told.Order == SquadOrder.Mine && told.Ore == "Iron" && told.HaulGridId == 0 && told.Tool == "HandDrill3Item",
                "the miner was told: iron, its Proficient drill (the leader walked here, so no vehicle to haul to)");
            int dug = 0;
            for (int i = 0; i < 8400 && dug == 0; i += 60)
            {
                yield return 60;
                dug = Carried(Crew("Mia Miner"), IronOre) + InRover(IronOre);
                if (i % 600 == 0)
                    LogWhere("Mia Miner", patch.Value);
            }

            Log("Mia's events: " + string.Join(", ", EventsOf(Crew("Mia Miner")).Select(e => e.EventName + (string.IsNullOrEmpty(e.Detail) ? string.Empty : " (" + e.Detail + ")"))));
            Check(dug > 0, "the miner dug iron (" + dug + " kg)");
            var gus = Crew("Gus Guard");
            Check(gus != null && Told(IdentityOf(gus.EntityId))?.Order == SquadOrder.Mine && Vector3D.Distance(gus.GetPosition(), patch.Value) < 40, "the guard stays by the work");
        }
    }
}
