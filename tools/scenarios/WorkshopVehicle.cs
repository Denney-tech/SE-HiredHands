using System.Collections.Generic;
using System.IO;
using System.Linq;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders.Private;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// A vehicle from a Workshop blueprint, spawned with all its grids (wheels, rotors) as the player built it (user,
    /// 2026-11-27: test with Workshop blueprints, small and large grid, not home-made builds). The blueprint is read from
    /// Steam's Workshop folder (download it with the steam-workshop MCP; Run-Scenarios.ps1 warns when one is missing),
    /// never copied into the repo.
    /// </summary>
    public sealed class WorkshopVehicle
    {
        public const string WorkshopFolder = @"C:\Program Files (x86)\Steam\steamapps\workshop\content\244850";

        /// <summary>"Large Grid Starting Rover" (2025): 210 blocks, a bridge cockpit, a survival kit, a bed, batteries,
        /// four 3x3 offroad wheels; vanilla with DLC blocks, no scripts.</summary>
        public const string LargeRover = "3596799956";

        /// <summary>"Sharlie - Rover" (2024, 4.6k subscribers): small grid, 433 blocks, two cockpits, a survival kit,
        /// a Remote Control, six wheels; no DLC, no mods.</summary>
        public const string SmallRover = "3349457616";

        /// <summary>"V.M.E Vargr Strike Fighter" (22.7k subscribers): small grid, one grid of 868 blocks, a cockpit, a
        /// Remote Control, ion and hydrogen thrusters; no DLC, no mods.</summary>
        public const string SmallShip = "1643843099";

        /// <summary>"SHR-G370 H2 Starter Large Grid Ship" (494 subscribers): large grid, 365 blocks with eight wheel
        /// subgrids, an open cockpit, two passenger seats, a Remote Control, a medical room, a gravity generator,
        /// hydrogen thrust with full tanks; no DLC, no mods.</summary>
        public const string LargeShip = "2874719190";

        /// <summary>"LIM Vyne Mk3 Neburunner" (2025, 2.9k subscribers): large grid starter ship, 709 blocks, the AI Flight
        /// and AI Task blocks (and a Remote Control), a survival kit, a gravity generator, hydrogen thrust; DLC blocks.</summary>
        public const string AiShip = "3537181437";

        private readonly List<MyCubeGrid> m_grids = new List<MyCubeGrid>();

        private Vector3I m_cockpitCell;

        public IReadOnlyList<MyCubeGrid> Grids => m_grids;

        /// <summary>The grid with the most blocks: the hull.</summary>
        public MyCubeGrid Main { get; private set; }

        /// <summary>The hull's first seat that flies or drives it (the one the vehicle was stood upright by).</summary>
        public MyCockpit Cockpit => Main.GetCubeBlock(m_cockpitCell)?.FatBlock as MyCockpit;

        public IMyFunctionalBlock Kit => Main.GetFatBlocks().OfType<IMyFunctionalBlock>().FirstOrDefault(b => b.BlockDefinition.TypeId.ToString().EndsWith("SurvivalKit"));

        /// <summary>Where crew appear aboard: the survival kit, else a medical room.</summary>
        public IMyFunctionalBlock SpawnPoint => Kit ?? Main.GetFatBlocks().OfType<IMyFunctionalBlock>().FirstOrDefault(b => b.BlockDefinition.TypeId.ToString().EndsWith("MedicalRoom"));

        /// <summary>A passenger seat: a seat that doesn't fly the vehicle, not a bed or cryo pod.</summary>
        public MyCockpit Passenger => Main.GetFatBlocks().OfType<MyCockpit>().FirstOrDefault(c => !c.BlockDefinition.EnableShipControl
            && c.BlockDefinition.Id.SubtypeName.Contains("Passenger"));

        public Vector3D Position => Cockpit?.PositionComp.GetPosition() ?? Main.PositionComp.GetPosition();

        public double Speed => Main.Physics?.LinearVelocity.Length() ?? 0;

        /// <summary>The vehicle's own up: its cockpit's.</summary>
        public Vector3D Up => Cockpit?.WorldMatrix.Up ?? Main.WorldMatrix.Up;

        public static string PathOf(string itemId) => Path.Combine(WorkshopFolder, itemId, "bp.sbc");

        /// <summary>
        /// Spawns the blueprint standing on <paramref name="ground"/>: its cockpit upright along <paramref name="up"/>,
        /// its lowest part (wheels included) about a metre above the ground, the cockpit facing as close to
        /// <paramref name="forward"/> as it can. Owned by <paramref name="owner"/>, shared with the faction. Null, with
        /// <paramref name="problem"/>, when the blueprint can't be read or has no seat that controls it.
        /// </summary>
        public static WorkshopVehicle Spawn(string itemId, Vector3D ground, Vector3D up, Vector3D forward, long owner, out string problem)
        {
            return Spawn(itemId, ground, up, forward, owner, null, out problem);
        }

        /// <summary>As <see cref="Spawn(string, Vector3D, Vector3D, Vector3D, long, out string)"/>, the hull renamed
        /// <paramref name="name"/> (scenario names must not repeat in one world).</summary>
        public static WorkshopVehicle Spawn(string itemId, Vector3D ground, Vector3D up, Vector3D forward, long owner, string name, out string problem)
        {
            problem = null;
            string path = PathOf(itemId);
            if (!File.Exists(path))
            {
                problem = "Workshop blueprint " + itemId + " is not downloaded (" + path + ")";
                return null;
            }

            // The game's own serializer, fed from a stream: its path overload allows only the game's mod folders.
            MyObjectBuilder_Definitions definitions;
            bool read;
            using (var stream = File.OpenRead(path))
                read = MyObjectBuilderSerializerKeen.DeserializeXML(stream, out definitions);
            if (!read || definitions?.ShipBlueprints == null || definitions.ShipBlueprints.Length == 0)
            {
                problem = "Workshop blueprint " + itemId + " can't be read";
                return null;
            }

            var grids = definitions.ShipBlueprints[0].CubeGrids.ToList();
            var main = grids.OrderByDescending(g => g.CubeBlocks.Count).First();
            var helm = main.CubeBlocks.OfType<MyObjectBuilder_Cockpit>().FirstOrDefault(b =>
                (MyDefinitionManager.Static.GetCubeBlockDefinition(b.GetId()) as MyCockpitDefinition)?.EnableShipControl == true);
            if (helm == null)
            {
                problem = "Workshop blueprint " + itemId + " has no cockpit that controls it";
                return null;
            }

            // The hull's frame with the cockpit's own axes: the vehicle stands on the cockpit's down.
            var orientation = (MyBlockOrientation)helm.BlockOrientation;
            var upLocal = (Vector3D)Base6Directions.GetVector(orientation.Up);
            var seatFrame = MatrixD.CreateWorld(Vector3D.Zero, (Vector3D)Base6Directions.GetVector(orientation.Forward), upLocal);
            var mainMatrix = main.PositionAndOrientation.Value.GetMatrix();
            var toMain = MatrixD.Invert(mainMatrix);

            // The lowest point along that up, from the hull's origin: its cells (a cell's worth of margin for blocks
            // bigger than one), and every other grid (a wheel) by its centre less two of its cells.
            double size = main.GridSizeEnum == MyCubeSize.Large ? 2.5 : 0.5;
            double bottom = main.CubeBlocks.Min(b => Vector3D.Dot((Vector3I)b.Min * size, upLocal)) - (size * 1.5);
            foreach (var g in grids.Where(g => g != main))
            {
                double gSize = g.GridSizeEnum == MyCubeSize.Large ? 2.5 : 0.5;
                double centre = Vector3D.Dot(Vector3D.Transform(g.PositionAndOrientation.Value.Position, toMain), upLocal);
                bottom = System.Math.Min(bottom, centre - (gSize * 2));
            }

            var level = Vector3D.Reject(forward, up);
            if (level.LengthSquared() < 1e-6)
                level = Vector3D.CalculatePerpendicularVector(up);
            var stand = MatrixD.CreateWorld(ground + (up * (1.0 - bottom)), Vector3D.Normalize(level), up);
            var mainWorld = MatrixD.Invert(seatFrame) * stand;
            foreach (var g in grids)
            {
                var m = g.PositionAndOrientation.Value.GetMatrix() * toMain * mainWorld;
                g.PositionAndOrientation = new MyPositionAndOrientation(m);
                g.IsStatic = false;
                g.CreatePhysics = true; // blueprints may save it off; the game turns it on when a player pastes one
                g.LinearVelocity = Vector3.Zero;
                g.AngularVelocity = Vector3.Zero;
            }

            MyAPIGateway.Entities.RemapObjectBuilderCollection(grids);
            var v = new WorkshopVehicle { m_cockpitCell = helm.Min };
            foreach (var g in grids)
            {
                var entity = (MyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(g);
                ((IMyCubeGrid)entity).ChangeGridOwnership(owner, MyOwnershipShareModeEnum.Faction);
                v.m_grids.Add(entity);
                if (g == main)
                {
                    v.Main = entity;
                    if (name != null)
                        ((IMyCubeGrid)entity).CustomName = name;
                }
            }

            return v;
        }

        /// <summary>The owner readies a ship saved parked before handing it to a pilot: the hull's thrusters and engines
        /// on. Subgrids are left as saved (a docked drone's thrusters stay off).</summary>
        public void Ready()
        {
            foreach (var b in Main.GetFatBlocks().OfType<IMyFunctionalBlock>())
            {
                string type = b.BlockDefinition.TypeId.ToString();
                if (b is IMyThrust || type.EndsWith("HydrogenEngine"))
                    b.Enabled = true;
            }
        }

        public void Close()
        {
            foreach (var g in m_grids)
            {
                if (!g.MarkedForClose)
                    g.Close();
            }
        }
    }
}
