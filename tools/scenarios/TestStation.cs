using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.ObjectBuilders;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// A small static station built from object builders, so scenarios need no blueprint files: a 9x9 large-block
    /// floor at grid y = 0, a charged battery, a gravity generator pulling toward the floor, a button panel at (0,1,3)
    /// facing the centre, a bed at (-2,1,-2), a small cargo container at (4,1,1) and a basic assembler at (-4,1,1).
    /// Grid axes match world axes; cells are 2.5 m.
    /// </summary>
    public sealed class TestStation
    {
        public static readonly Vector3I PanelCell = new Vector3I(0, 1, 3);
        public static readonly Vector3I BedCell = new Vector3I(-2, 1, -2);
        public static readonly Vector3I CargoCell = new Vector3I(4, 1, 1);
        public static readonly Vector3I AssemblerCell = new Vector3I(-4, 1, 1);

        public MyCubeGrid Grid { get; private set; }

        public MyTerminalBlock Panel { get; private set; }

        public MyTerminalBlock Bed { get; private set; }

        /// <summary>An empty small cargo container at the floor's east edge.</summary>
        public MyCargoContainer Cargo { get; private set; }

        /// <summary>A basic assembler at the west edge, powered by the battery, with nothing to build from.</summary>
        public MyAssembler Assembler { get; private set; }

        /// <summary>Builds the station; <paramref name="cage"/>, when given, walls in that cell (eight walls and a roof).</summary>
        public static TestStation Spawn(Vector3D position, Vector3I? cage = null, System.Action<System.Collections.Generic.List<MyObjectBuilder_CubeBlock>> extra = null)
        {
            var grid = new MyObjectBuilder_CubeGrid
            {
                GridSizeEnum = MyCubeSize.Large,
                IsStatic = true,
                DisplayName = "HH Scenario Station",
                PersistentFlags = MyPersistentEntityFlags2.InScene | MyPersistentEntityFlags2.Enabled,
                PositionAndOrientation = new MyPositionAndOrientation(position, Vector3.Forward, Vector3.Up),
            };
            for (int x = -4; x <= 4; x++)
            {
                for (int z = -4; z <= 4; z++)
                    grid.CubeBlocks.Add(Place(new MyObjectBuilder_CubeBlock(), "LargeBlockArmorBlock", new Vector3I(x, 0, z)));
            }

            grid.CubeBlocks.Add(Place(new MyObjectBuilder_BatteryBlock { CurrentStoredPower = 3f, MaxStoredPower = 3f }, "LargeBlockBatteryBlock", new Vector3I(-4, 1, 4)));
            grid.CubeBlocks.Add(Place(new MyObjectBuilder_GravityGenerator { FieldSize = new SerializableVector3(40f, 20f, 40f) }, string.Empty, new Vector3I(4, 1, -4)));
            grid.CubeBlocks.Add(Place(new MyObjectBuilder_ButtonPanel { Toolbar = new MyObjectBuilder_Toolbar() },"ButtonPanelLarge", PanelCell));
            grid.CubeBlocks.Add(Place(new MyObjectBuilder_CryoChamber(), "LargeBlockBed", BedCell));
            grid.CubeBlocks.Add(Place(new MyObjectBuilder_CargoContainer(), "LargeBlockSmallContainer", CargoCell));
            grid.CubeBlocks.Add(Place(new MyObjectBuilder_Assembler(), "BasicAssembler", AssemblerCell));
            if (cage.HasValue)
            {
                var c = cage.Value;
                for (int x = -1; x <= 1; x++)
                {
                    for (int z = -1; z <= 1; z++)
                    {
                        if (x != 0 || z != 0)
                            grid.CubeBlocks.Add(Place(new MyObjectBuilder_CubeBlock(), "LargeBlockArmorBlock", c + new Vector3I(x, 0, z)));
                    }
                }

                grid.CubeBlocks.Add(Place(new MyObjectBuilder_CubeBlock(), "LargeBlockArmorBlock", c + Vector3I.Up));
            }

            extra?.Invoke(grid.CubeBlocks);

            MyAPIGateway.Entities.RemapObjectBuilder(grid);
            var entity = (MyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(grid);
            return new TestStation
            {
                Grid = entity,
                Panel = entity.GetCubeBlock(PanelCell)?.FatBlock as MyTerminalBlock,
                Bed = entity.GetCubeBlock(BedCell)?.FatBlock as MyTerminalBlock,
                Cargo = entity.GetCubeBlock(CargoCell)?.FatBlock as MyCargoContainer,
                Assembler = entity.GetCubeBlock(AssemblerCell)?.FatBlock as MyAssembler,
            };
        }

        /// <summary>Where a character stands on the floor at this cell (feet on the floor's top face).</summary>
        public Vector3D FloorSpot(Vector3I cell)
        {
            return Grid.GridIntegerToWorld(new Vector3I(cell.X, 0, cell.Z)) + Grid.WorldMatrix.Up * (Grid.GridSize / 2 + 0.05);
        }

        public void Close()
        {
            if (Grid != null && !Grid.MarkedForClose)
                Grid.Close();
        }

        public static MyObjectBuilder_CubeBlock Place(MyObjectBuilder_CubeBlock block, string subtype, Vector3I cell)
        {
            block.SubtypeName = subtype;
            block.Min = cell;
            block.BlockOrientation = new SerializableBlockOrientation(Base6Directions.Direction.Forward, Base6Directions.Direction.Up);
            return block;
        }
    }
}
