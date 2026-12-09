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
    /// Phase 16 helpers (user decisions 2026-12-07): a two-cell airtight room on the test station, (2,1,-1) and (3,1,-1),
    /// walled and roofed, with a passenger seat in its east cell, filled with oxygen in code; a large cockpit seat
    /// (pressurized, its tank full) out in the station's vacuum at (0,1,1); an air vent on the open floor, without which
    /// the game works out no rooms; and a body made helmetless, as a model whose
    /// definition sets NeedsOxygen starts (MyCharacterOxygenComponent.NeedsOxygenFromSuit).
    /// </summary>
    public abstract class AirScenario : SurvivalScenario
    {
        protected static readonly Vector3I RoomCell = new Vector3I(2, 1, -1);
        protected static readonly Vector3I RoomSeatCell = new Vector3I(3, 1, -1);
        protected static readonly Vector3I BreachCell = new Vector3I(2, 1, 0);
        protected static readonly Vector3I CockpitCell = new Vector3I(0, 1, 1);

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            foreach (var wall in new[] { new Vector3I(1, 1, -1), new Vector3I(4, 1, -1), new Vector3I(2, 1, -2), new Vector3I(3, 1, -2), new Vector3I(3, 1, 0),
                new Vector3I(2, 2, -1), new Vector3I(3, 2, -1) })
                blocks.Add(TestStation.Place(new MyObjectBuilder_CubeBlock(), "LargeBlockArmorBlock", wall));
            AddDoorway(blocks);
            AddEastCell(blocks);
            if (WithCockpit)
                blocks.Add(TestStation.Place(new MyObjectBuilder_Cockpit { OxygenLevel = 1f }, "LargeBlockCockpitSeat", CockpitCell));

            // The game works out a grid's rooms only once it has a block that can pressurize one (MyGridGasSystem
            // .ShouldPressurize): an air vent, here out on the open floor.
            blocks.Add(TestStation.Place(new MyObjectBuilder_AirVent(), "AirVentFull", new Vector3I(-3, 1, -4)));
        }

        /// <summary>Whether the pressurized cockpit seat is there.</summary>
        protected virtual bool WithCockpit => true;

        /// <summary>The room's south wall cell, (2,1,0): armour, or a door.</summary>
        protected virtual void AddDoorway(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_CubeBlock(), "LargeBlockArmorBlock", BreachCell));
        }

        /// <summary>What stands in the room's east cell, (3,1,-1): a passenger seat.</summary>
        protected virtual void AddEastCell(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_Cockpit(), "PassengerSeatLarge", RoomSeatCell));
        }

        protected MyDoorBase Door => Station.Grid.GetCubeBlock(BreachCell)?.FatBlock as MyDoorBase;

        protected MyCockpit Cockpit => Station.Grid.GetCubeBlock(CockpitCell)?.FatBlock as MyCockpit;

        protected MyCockpit RoomSeat => Station.Grid.GetCubeBlock(RoomSeatCell)?.FatBlock as MyCockpit;

        /// <summary>The room's air now (0 to 1), or -1 when the gas system has no airtight room there.</summary>
        protected double RoomAir()
        {
            var room = Station.Grid.GridSystems.GasSystem?.GetOxygenBlock(Station.Grid.GridIntegerToWorld(RoomCell))?.Room;
            return room != null && room.IsAirtight ? room.OxygenLevel(Station.Grid.GridSize) : -1;
        }

        /// <summary>Waits for the gas system to find the room, then fills it with oxygen.</summary>
        protected IEnumerable<int> FillRoom()
        {
            for (int i = 0; i < 300 && RoomAir() < 0; i += 10)
                yield return 10;
            var room = Station.Grid.GridSystems.GasSystem?.GetOxygenBlock(Station.Grid.GridIntegerToWorld(RoomCell))?.Room;
            if (room != null && room.IsAirtight)
                room.OxygenAmount = room.MaxOxygen(Station.Grid.GridSize);
            yield return 5;
        }

        /// <summary>Puts a body on a cell's floor.</summary>
        protected void MoveTo(MyCharacter body, Vector3I cell)
        {
            var m = Station.Grid.WorldMatrix;
            body.Teleport(MatrixD.CreateWorld(Station.FloorSpot(cell), m.Forward, m.Up));
            if (body.Physics != null)
                body.Physics.LinearVelocity = Vector3.Zero;
        }

        protected static void TakeHelmetAway(MyCharacter body)
        {
            body.OxygenComponent.NeedsOxygenFromSuit = true;
        }

        protected double Health => Character.StatComp.Health.Value;

        protected string Where()
        {
            var p = Character.PositionComp.GetPosition();
            var cell = Station.Grid.WorldToGridInteger(p);
            return "cell " + cell + " (" + p.X.ToString("0.0") + ", " + p.Y.ToString("0.0") + ", " + p.Z.ToString("0.0") + ")";
        }

        protected double DistanceTo(Vector3I cell)
        {
            return Vector3D.Distance(Character.PositionComp.GetPosition(), Station.FloorSpot(cell));
        }
    }

    /// <summary>
    /// A guard without a helmet in the airtight room, posted at the button panel out in vacuum: it never walks out to
    /// its post and takes no harm. The room is breached: it says "short-of-air", walks to the pressurized cockpit
    /// seat in the vacuum (not the plain seat in the breached room) and stays seated, unharmed, while the air outside
    /// stays gone.
    /// </summary>
    public sealed class HelmetlessCrewKeepsToAir : AirScenario
    {
        public override int MaxFrames => 7000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 6000), "HAA"))
                yield return w;
            if (!Ready)
                yield break;
            World(0f, true);
            MoveTo(Character, RoomCell);
            foreach (var w in FillRoom())
                yield return w;
            if (!Check(RoomAir() > 0.95, "the room is airtight and full of air (" + RoomAir().ToString("P0") + ")"))
                yield break;
            Check(Cockpit != null && Cockpit.BlockDefinition.IsPressurized && Cockpit.OxygenFillLevel > 0.9, "the cockpit seat is pressurized and full");
            yield return 120; // the body's air reading is updated every 100 frames
            TakeHelmetAway(Character);
            double before = Health;
            Assign("Duty", CrewRole.Security);
            foreach (var w in Walk(() => DistanceTo(RoomCell) > 4.5, 900))
                yield return w;
            Log("reports: " + Reports());
            Check(DistanceTo(RoomCell) <= 4.5, "it stayed in the room instead of walking out to its post in vacuum (" + DistanceTo(RoomCell).ToString("0.0") + " m)");
            Check(!Has("short-of-air"), "it had enough air there");
            Check(Health >= before, "and took no harm (" + before.ToString("0") + " to " + Health.ToString("0") + ")");

            Events.Clear();
            Station.Grid.RazeBlock(BreachCell);
            foreach (var w in Walk(() => Character.Parent == Cockpit, 3000))
                yield return w;
            Log("reports: " + Reports() + "; air " + RoomAir().ToString("P0"));
            Check(Has("short-of-air"), "the breach left it short of air, and it said so (" + Find("short-of-air")?.Detail + ")");
            if (!Check(Character.Parent == Cockpit, "it sat in the pressurized cockpit seat (" + (Character.Parent as MyCockpit)?.DisplayNameText + ", health " + Health.ToString("0") + ")"))
                yield break;
            yield return 200;
            double seated = Health;
            yield return 600;
            Check(Character.Parent == Cockpit, "it stays seated while there is no air outside");
            Check(Health >= seated, "breathing the seat's air, unharmed (" + seated.ToString("0") + " to " + Health.ToString("0") + ")");
            Check(!Character.IsDead && !Has("teleported"), "alive, and never teleported");
        }
    }

    /// <summary>
    /// A squad member without a helmet in the airtight room, its leader (a stand-in bot) out on the airless floor: it
    /// says "staying-aboard", sits in the room's seat and doesn't follow. Hungry there, it eats a meal it carries without
    /// getting up. The leader walks into the room: it gets up.
    /// </summary>
    public sealed class HelmetlessSquadStaysAboard : AirScenario
    {
        public override int MaxFrames => 6000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 6400), "HAB"))
                yield return w;
            if (!Ready)
                yield break;
            World(1f, true);
            long leaderBody = SpawnCrew(new Vector3I(-2, 1, 2), "Scenario Leader", "HAB");
            yield return 2;
            long leader = IdentityOf(leaderBody);
            var leaderCharacter = MyEntities.GetEntityById(leaderBody) as MyCharacter;
            if (!Check(leader != 0 && leaderCharacter != null, "the stand-in leader spawned"))
                yield break;
            KeepStandIn(leader);
            MoveTo(Character, RoomCell);
            foreach (var w in FillRoom())
                yield return w;
            if (!Check(RoomAir() > 0.95, "the room is airtight and full of air"))
                yield break;
            yield return 120;
            TakeHelmetAway(Character);
            AssignSquad(Identity, leader, SquadOrder.Follow, grid: Station.Grid.EntityId);
            foreach (var w in Walk(() => Character.Parent == RoomSeat, 1500))
                yield return w;
            Log("reports: " + Reports());
            Check(Has("staying-aboard"), "it said it stays aboard (" + Find("staying-aboard")?.Detail + ")");
            Check(Character.Parent == RoomSeat, "in the room's seat (" + (Character.Parent as MyCockpit)?.DisplayNameText + ")");
            Check(DistanceTo(RoomCell) < 4.5 && !Has("short-of-air"), "it never went out into the vacuum");

            Give(Item("MealPack_Lasagna"), 1);
            Food = 0.25;
            foreach (var w in Walk(() => Has("ate"), 900))
                yield return w;
            Check(Has("ate"), "hungry while staying aboard, it ate the meal it carries (" + Reports() + ")");
            Check(Character.Parent == RoomSeat, "without leaving its seat");

            MoveTo(leaderCharacter, RoomCell);
            foreach (var w in Walk(() => Character.Parent == null, 900))
                yield return w;
            Check(Character.Parent == null, "with its leader in air again, it got up to follow");
        }
    }

    /// <summary>
    /// A guard (helmet on) in the room, posted at the button panel outside: the room's door, (2,1,0), opens only through
    /// its button panel in the room, (3,1,-1), whose first button starts a timer that opens the door 3 s later. Its walk
    /// presses that button once instead of opening the door, waits for the timer, and walks out to its post.
    /// </summary>
    public sealed class CrewCyclesButtonDoor : AirScenario
    {
        private const long DoorId = 0x4848160000000101;
        private const long TimerId = 0x4848160000000102;
        private static readonly Vector3I TimerCell = new Vector3I(-3, 1, -1);

        public override int MaxFrames => 3000;

        protected override bool WithCockpit => false;

        protected override void AddDoorway(List<MyObjectBuilder_CubeBlock> blocks)
        {
            var door = TestStation.Place(new MyObjectBuilder_Door(), string.Empty, BreachCell);
            door.EntityId = DoorId;
            blocks.Add(door);
            var timer = (MyObjectBuilder_TimerBlock)TestStation.Place(new MyObjectBuilder_TimerBlock { Delay = 3000 }, "TimerBlockLarge", TimerCell);
            timer.EntityId = TimerId;
            timer.Toolbar = Toolbar(DoorId, "Open_On");
            blocks.Add(timer);
        }

        protected override void AddEastCell(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_ButtonPanel { Toolbar = Toolbar(TimerId, "Start") }, "ButtonPanelLarge", RoomSeatCell));
        }

        private static MyObjectBuilder_Toolbar Toolbar(long blockId, string action)
        {
            return new MyObjectBuilder_Toolbar
            {
                Slots = new List<MyObjectBuilder_Toolbar.Slot>
                {
                    new MyObjectBuilder_Toolbar.Slot { Index = 0, Item = string.Empty, Data = new MyObjectBuilder_ToolbarItemTerminalBlock { BlockEntityId = blockId, _Action = action } },
                },
            };
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 6800), "HAC"))
                yield return w;
            if (!Ready)
                yield break;
            var door = Door;
            var timer = Station.Grid.GetCubeBlock(TimerCell)?.FatBlock as SpaceEngineers.Game.ModAPI.Ingame.IMyTimerBlock;
            if (!Check(door != null && timer != null && !door.Open, "the room has a closed door and the timer that opens it"))
                yield break;
            MoveTo(Character, RoomCell);
            yield return 30;
            Log("in the room at " + Where() + ", " + DistanceTo(RoomCell).ToString("0.0") + " m from its cell, " + DistanceToPanel().ToString("0.0") + " m from the post");
            bool opened = false;
            var panel = Station.Grid.GetCubeBlock(RoomSeatCell)?.FatBlock as Sandbox.ModAPI.IMyTerminalBlock;
            string press = "pressed " + panel?.CustomName + " button 1 for";
            int pressed = GameLogLines(press).Count;
            Assign("Duty", CrewRole.Security);
            int counted = -1;
            foreach (var w in Walk(() =>
            {
                if (counted < 0 && timer.IsCountingDown)
                    counted = Frame;
                if (!opened && door.Open)
                {
                    opened = true;
                    Log("the door opened at frame " + Frame + ", the bot at " + Where());
                }

                return DistanceToPanel() < 3;
            }, 2400))
                yield return w;
            int presses = GameLogLines(press).Count - pressed;
            Log("presses " + presses + ", timer counting from frame " + counted + ", reports: " + Reports());
            Check(counted >= 0, "its walk started the timer through the button");
            Check(presses == 1, "it pressed the button once and waited for the timer (" + presses + " presses)");
            Check(DistanceToPanel() < 3, "the timer opened the door and it walked out to its post (" + DistanceToPanel().ToString("0.0") + " m)");
            Check(!Has("teleported"), "it was never teleported past the door");
        }
    }

    /// <summary>
    /// A guard without a helmet in the room, its door, (2,1,0), left open to the vacuum, and nowhere with air in reach:
    /// it says "sealing" and shuts the door, and the room is airtight again.
    /// </summary>
    public sealed class HelmetlessCrewSealsRoom : AirScenario
    {
        public override int MaxFrames => 2400;

        protected override bool WithCockpit => false;

        protected override void AddDoorway(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_Door { State = true }, string.Empty, BreachCell));
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 7200), "HAD"))
                yield return w;
            if (!Ready)
                yield break;
            World(0f, true);
            var door = Door;
            if (!Check(door != null, "the room has its door"))
                yield break;
            if (!door.Open)
                ((Sandbox.ModAPI.IMyDoor)door).OpenDoor();
            MoveTo(Character, RoomCell);
            yield return 120;
            Check(door.Open && RoomAir() < 0, "the open door leaves the room open to the vacuum");
            TakeHelmetAway(Character);
            Assign("Duty", CrewRole.Security);
            // The low-air call comes from the needs watch, which can run a moment after the tree's sealing.
            foreach (var w in Walk(() => Has("sealing") && Has("short-of-air"), 1200))
                yield return w;
            Log("reports: " + Reports());
            Check(Has("short-of-air"), "it was short of air");
            if (!Check(Has("sealing"), "it said it was sealing the room (" + Find("sealing")?.Detail + ")"))
                yield break;
            for (int i = 0; i < 300 && (door.Open || RoomAir() < 0); i += 10)
                yield return 10;
            Check(!door.Open, "the door is shut");
            Check(RoomAir() >= 0, "and the room is airtight again");
        }
    }

    /// <summary>
    /// A guard without a helmet in the airtight room, its suit down to 20 % energy: it sits in the room's passenger
    /// seat to recharge, and stays there while the room keeps its air. The room is breached: low air ends the recharge
    /// ("short-of-air"), and it gets up and goes to the pressurized cockpit seat in the vacuum.
    /// </summary>
    public sealed class HelmetlessCareGivesWayToAir : AirScenario
    {
        public override int MaxFrames => 7000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 7600), "HAE"))
                yield return w;
            if (!Ready)
                yield break;
            World(0f, true);
            MoveTo(Character, RoomCell);
            foreach (var w in FillRoom())
                yield return w;
            if (!Check(RoomAir() > 0.95, "the room is airtight and full of air (" + RoomAir().ToString("P0") + ")"))
                yield break;
            yield return 120;
            TakeHelmetAway(Character);
            Assign("Duty", CrewRole.Security);
            yield return 300;
            Events.Clear();
            Energy = 0.2;
            foreach (var w in Walk(() => Character.Parent == RoomSeat, 1500))
                yield return w;
            Log("reports: " + Reports());
            if (!Check(Character.Parent == RoomSeat, "low on energy, it sat in the room's seat (" + (Character.Parent as MyCockpit)?.DisplayNameText + ", " + Where() + ")"))
                yield break;
            Energy = 0.1; // keep the recharge going while the room has air
            yield return 300;
            Check(Character.Parent == RoomSeat && !Has("short-of-air"), "with air in the room, it stays seated recharging");

            Events.Clear();
            Energy = 0.1;
            Station.Grid.RazeBlock(BreachCell);
            foreach (var w in Walk(() => Character.Parent == Cockpit, 3000))
                yield return w;
            Log("reports: " + Reports() + "; air " + RoomAir().ToString("P0"));
            Check(Has("short-of-air"), "the breach left it short of air, and it said so");
            Check(Character.Parent == Cockpit, "it left the recharge for the pressurized cockpit seat (" + (Character.Parent as MyCockpit)?.DisplayNameText + ", " + Where() + ")");
            Check(!Character.IsDead, "alive");
        }
    }

    /// <summary>
    /// A guard without a helmet in the airtight room, full of air, whose only seat is a pressurized cockpit seat with an
    /// empty tank: its pilot would breathe the tank, not the room. Low on energy, it never picks that seat for its
    /// recharge (before, it picked it again and again, and each time refused the walk there), and takes no harm.
    /// </summary>
    public sealed class HelmetlessCrewSkipsEmptySeat : AirScenario
    {
        public override int MaxFrames => 3000;

        protected override bool WithCockpit => false;

        protected override void AddEastCell(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_Cockpit { OxygenLevel = 0f }, "LargeBlockCockpitSeat", RoomSeatCell));
        }

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwnedStation(new Vector3D(7000, 0, 8000), "HAF"))
                yield return w;
            if (!Ready)
                yield break;
            World(0f, true);
            MoveTo(Character, RoomCell);
            foreach (var w in FillRoom())
                yield return w;
            if (!Check(RoomAir() > 0.95, "the room is airtight and full of air (" + RoomAir().ToString("P0") + ")"))
                yield break;
            if (!Check(RoomSeat != null && RoomSeat.BlockDefinition.IsPressurized && RoomSeat.OxygenFillLevel < 0.1, "the room's seat is pressurized, its tank empty (" + RoomSeat?.OxygenFillLevel.ToString("P0") + ")"))
                yield break;
            yield return 120;
            TakeHelmetAway(Character);
            double before = Health;
            Assign("Duty", CrewRole.Security);
            yield return 300;
            Events.Clear();
            var spot = RoomSeat.PositionComp.WorldAABB.Center;
            int refusals = GameLogLines("won't walk to").Count;
            Energy = 0.2;
            foreach (var w in Walk(() => Character.Parent != null, 1500))
                yield return w;
            Log("reports: " + Reports() + "; seat tank " + RoomSeat.OxygenFillLevel.ToString("P0"));
            Check(Character.Parent != RoomSeat, "it never sat in the seat with the empty tank (" + Where() + ")");
            var toSeat = GameLogLines("won't walk to").Skip(refusals).Where(l => SeatSpot(l, spot)).ToList();
            Check(toSeat.Count == 0, "and never chose it for the recharge (" + toSeat.Count + " walks there refused)");
            Check(!Has("short-of-air") && Health >= before, "and kept its air, unharmed (" + before.ToString("0") + " to " + Health.ToString("0") + ")");
        }

        /// <summary>Whether a "won't walk to (x, y, z)" line names a point within 2 m of the seat.</summary>
        private static bool SeatSpot(string line, Vector3D seat)
        {
            int open = line.IndexOf("won't walk to (", System.StringComparison.Ordinal);
            int close = open < 0 ? -1 : line.IndexOf(')', open);
            if (close < 0)
                return false;
            var parts = line.Substring(open + 15, close - open - 15).Split(',');
            double x, y, z;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return parts.Length == 3 && double.TryParse(parts[0], System.Globalization.NumberStyles.Float, inv, out x)
                && double.TryParse(parts[1], System.Globalization.NumberStyles.Float, inv, out y) && double.TryParse(parts[2], System.Globalization.NumberStyles.Float, inv, out z)
                && Vector3D.Distance(new Vector3D(x, y, z), seat) < 2;
        }
    }
}
