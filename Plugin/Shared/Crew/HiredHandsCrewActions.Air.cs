using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Blocks;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Character.Components;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.GameSystems;
using Sandbox.Game.World;
using Shared.Plugin;
using VRage.Game.Entity;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// Crew without a helmet (Phase 16, user decisions 2026-12-07). A model whose definition sets NeedsOxygen starts with
/// its helmet open (MyCharacterOxygenComponent.NeedsOxygenFromSuit) and breathes the air around it: a pressurized
/// seat's own oxygen, an airtight room's, else the room's or the planet's (UpdateOxygen, every 100 frames). At or
/// below the definition's PressureLevelForLowDamage the game hurts it, and with no air at all it dies in about 24 s;
/// its suit tank and bottles never help. So the air is a need of its own (<see cref="Need.Air"/>): below Survival's
/// AirPercent it goes to the nearest room with air or pressurized seat, a powered cryo chamber that gets oxygen as a
/// last resort; no walk takes it where there is no air; and a squad member stays aboard while its leader is on airless
/// ground.
/// </summary>
public partial class HiredHandsCrewActions
{
    /// <summary>How often a breathing squad member checks whether its leader is on airless ground.</summary>
    private const double AboardCheckSeconds = 2;

    /// <summary>How long a walk's goal keeps its air reading, and how far it may move meanwhile: a goal at a room's
    /// edge can step out of the air.</summary>
    private const double GoalAirSeconds = 0.5;

    private const double GoalAirMeters = 0.25;

    private static readonly List<MyEntity> s_airNear = new();

    /// <summary>The care walk to air is the squad's stay aboard (done when the leader has air again).</summary>
    private bool m_aboard;

    private double m_nextAboardCheck;

    private Vector3D m_airGoal;

    private double m_airGoalAt = double.NegativeInfinity;

    private bool m_airGoalBad;

    private Vector3D m_deepGoal;

    private double m_deepGoalAt = double.NegativeInfinity;

    private bool m_deepGoalBad;

    /// <summary>
    /// The air there is to breathe at a point, as the game reckons it for a body there (UpdateOxygen): sitting in a
    /// pressurized seat, that seat's oxygen; in an airtight room of a grid, the room's level; else the room's
    /// environment or the planet's air (0 in space). 1 with oxygen off: nobody needs any.
    /// </summary>
    internal static double AirAt(Vector3D at, MyCockpit seat)
    {
        if (!MySession.Static.Settings.EnableOxygen)
            return 1;
        if (seat != null && seat.BlockDefinition.IsPressurized)
            return seat.OxygenFillLevel;
        if (WaterLink.Underwater(at))
            return 0; // the Water Mod: no air under water (its oxygen rule; a head there drowns)
        double air = MyOxygenProviderSystem.GetOxygenInPoint(at);
        var box = new BoundingBoxD(at - 0.5, at + 0.5);
        s_airNear.Clear();
        MyGamePruningStructure.GetTopMostEntitiesInBox(ref box, s_airNear);
        foreach (var e in s_airNear)
        {
            var room = (e as MyCubeGrid)?.GridSystems?.GasSystem?.GetSafeOxygenBlock(at)?.Room;
            if (room == null)
                continue;
            if (room.IsAirtight)
            {
                air = room.OxygenLevel(((MyCubeGrid)e).GridSize);
                break;
            }

            air = room.EnvironmentOxygen;
        }

        s_airNear.Clear();
        return air;
    }

    /// <summary>The air at a walk's goal: a pressurized seat there gives its own.</summary>
    private static double GoalAir(Vector3D goal)
    {
        var box = new BoundingBoxD(goal - 0.1, goal + 0.1);
        s_airNear.Clear();
        MyGamePruningStructure.GetTopMostEntitiesInBox(ref box, s_airNear);
        MyCockpit seat = null;
        foreach (var e in s_airNear)
        {
            if (e is MyCubeGrid g && g.GetCubeBlock(g.WorldToGridInteger(goal))?.FatBlock is MyCockpit c && c.BlockDefinition.IsPressurized)
                seat = c;
        }

        s_airNear.Clear();
        if (seat == null && WaterLink.Underwater(WaterLink.Head(goal)))
            return 0; // standing there, the head would be under water
        return AirAt(goal, seat);
    }

    /// <summary>
    /// No walk takes any crew member, helmet or not, deeper into the Water Mod's water than its pressure allows
    /// (<see cref="WaterRules.TooDeep"/>). Read again when the goal moves or every half second.
    /// </summary>
    private bool GoalTooDeep(Vector3D goal)
    {
        if (!WaterLink.Present)
            return false;
        bool moved = Vector3D.DistanceSquared(goal, m_deepGoal) > GoalAirMeters * GoalAirMeters;
        if (moved || Now - m_deepGoalAt > GoalAirSeconds)
        {
            bool was = m_deepGoalBad && Vector3D.DistanceSquared(goal, m_deepGoal) <= 1;
            m_deepGoal = goal;
            m_deepGoalAt = Now;
            m_deepGoalBad = WaterLink.TooDeep(goal);
            if (m_deepGoalBad && !was)
                Common.Logger.Info($"Crew {Assignment?.CrewId} won't walk to ({goal.X:0.0}, {goal.Y:0.0}, {goal.Z:0.0}): too deep under water");
        }

        return m_deepGoalBad;
    }

    /// <summary>Whether this body breathes the air around it (no helmet, oxygen on).</summary>
    private bool Breathing(MyCharacter character)
    {
        return character?.OxygenComponent != null && character.OxygenComponent.NeedsOxygenFromSuit && MySession.Static.Settings.EnableOxygen;
    }

    /// <summary>The share of air a breathing crew member wants: Survival's AirPercent, and above the air where its
    /// definition starts to hurt it (PressureLevelForLowDamage, 0.5 for the game's own; a mod's may be higher).</summary>
    private static double AirWanted(Assignment a, MyCharacter character)
    {
        return SurvivalRules.AirWanted(SurvivalRules.Threshold(Need.Air, a.Survival, a.InjuredPercent), character?.Definition?.PressureLevelForLowDamage ?? 0);
    }

    /// <summary>
    /// No walk takes a crew member without a helmet where there is too little air (user, 2026-12-07: jobs in vacuum
    /// are skipped), except its walk to air. The goal's air is read again when it moves or every half second.
    /// </summary>
    private bool GoalWithoutAir(Vector3D goal)
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || !Breathing(character) || (m_careBlock != null && m_careNeed == Need.Air))
            return false;
        bool moved = Vector3D.DistanceSquared(goal, m_airGoal) > GoalAirMeters * GoalAirMeters;
        if (moved || Now - m_airGoalAt > GoalAirSeconds)
        {
            bool was = m_airGoalBad && Vector3D.DistanceSquared(goal, m_airGoal) <= 1;
            m_airGoal = goal;
            m_airGoalAt = Now;
            double air = GoalAir(goal);
            m_airGoalBad = air < AirWanted(a, character);
            if (m_airGoalBad && !was)
                Common.Logger.Info($"Crew {a.CrewId} has no helmet and won't walk to ({goal.X:0.0}, {goal.Y:0.0}, {goal.Z:0.0}): the air there is at {air * 100:0}%");
        }

        return m_airGoalBad;
    }

    /// <summary>The air the leader is in (its seat's if it sits in a pressurized one); 1 without a leader.</summary>
    private static double LeaderAir(Assignment a)
    {
        var leader = Leader(a);
        return leader == null ? 1 : AirAt(leader.PositionComp.WorldAABB.Center, leader.Parent as MyCockpit);
    }

    /// <summary>
    /// Whether the walk to air is done: back in air (a body in a pressurized seat waits until the room around the seat
    /// has air again, since the seat's own oxygen is what it breathes there); a squad member staying aboard waits until
    /// its leader has air, and there is air where it would get up (the leader may sit in another pressurized cockpit
    /// out in vacuum).
    /// </summary>
    private bool AirDone(Assignment a, MyCharacter character, double air)
    {
        double wanted = AirWanted(a, character);
        bool seated = character.Parent is MyCockpit seat && seat.BlockDefinition.IsPressurized;
        double around = seated ? AirAt(character.Parent.PositionComp.WorldAABB.Center, null) : air;
        if (m_aboard)
            return LeaderAir(a) >= wanted && around >= wanted;
        return around >= wanted;
    }

    /// <summary>Whether a breathing crew member lives on its pressurized seat's own oxygen: the place around the seat
    /// has too little air to get up into.</summary>
    private bool BreathesFromSeat(Assignment a, MyCharacter character, MyCockpit seat)
    {
        return Breathing(character) && seat.BlockDefinition.IsPressurized && AirAt(seat.PositionComp.WorldAABB.Center, null) < AirWanted(a, character);
    }

    /// <summary>Whether a breathing crew member put into a seat would be without air: the seat's own oxygen when it is
    /// pressurized, else the place around it.</summary>
    private bool SeatWithoutAir(Assignment a, MyCharacter character, MyCockpit seat)
    {
        return Breathing(character) && AirAt(seat.PositionComp.WorldAABB.Center, seat) < AirWanted(a, character);
    }

    /// <summary>
    /// Where to breathe: the nearest free pressurized seat or block in a place with air (a room, or a planet's air),
    /// else a working cryo chamber that gets oxygen over conveyors (it holds only one unit: user, 2026-12-07, the last
    /// resort).
    /// </summary>
    private MyTerminalBlock FindAir(Assignment a, MyCharacter character, IEnumerable<MyTerminalBlock> blocks)
    {
        var from = character.PositionComp.GetPosition();
        var list = blocks.Where(b => b is not MyCryoChamber).ToList();
        return CrewInventory.Nearest(list, from, b => StillUseful(a, b, Need.Air, CareStep.Air))
            ?? CrewInventory.Nearest(blocks.OfType<MyCryoChamber>(), from, b => StillUseful(a, b, Need.Air, CareStep.Air));
    }

    /// <summary>Whether a block is a place to breathe for the walk to air.</summary>
    private bool GivesAir(Assignment a, MyTerminalBlock block)
    {
        if (m_noShelter.Contains(block.EntityId))
            return false;
        double wanted = AirWanted(a, Bot?.HumanoidEntity);
        if (block is MyCockpit seat)
        {
            if ((seat.Pilot != null && seat.Pilot != Bot?.HumanoidEntity) || CrewRegistry.Reservations.IsHeldByOther(a.IdentityId, SeatKey(seat.EntityId), Now))
                return false;

            // A pressurized seat's own oxygen is what its pilot breathes; any other seat is as good as the room it is in.
            if (seat.BlockDefinition.IsPressurized)
                return SeatHasAir(seat, wanted);
        }

        return BlockAir(block) >= wanted;
    }

    /// <summary>
    /// Whether a pressurized seat has air for its pilot, who breathes only the seat's own oxygen: its fill, O2 over
    /// conveyors, or a planet's air there (the seat tops up to it: MyCockpit.UpdateBeforeSimulation100). A room's air
    /// never fills it. A cryo chamber must work and get O2 over conveyors (user, 2026-12-07).
    /// </summary>
    private static bool SeatHasAir(MyCockpit seat, double wanted)
    {
        if (!MySession.Static.Settings.EnableOxygen)
            return true;
        if (seat is MyCryoChamber cryo)
            return cryo.IsWorking && SeatGivesGas(cryo, MyCharacterOxygenComponent.OxygenId);
        return seat.OxygenFillLevel >= wanted || SeatGivesGas(seat, MyCharacterOxygenComponent.OxygenId)
            || MyOxygenProviderSystem.GetOxygenInPoint(seat.CubeGrid.GridIntegerToWorld(seat.Position)) >= wanted;
    }

    /// <summary>For a body without a helmet, whether care at a block leaves it its air: a pressurized seat only by its
    /// own air (<see cref="SeatHasAir"/>, whatever the room has), any other block by the air where it stands.</summary>
    private bool GivesAirAround(Assignment a, MyTerminalBlock block)
    {
        double wanted = AirWanted(a, Bot?.HumanoidEntity);
        if (block is MyCockpit seat && seat.BlockDefinition.IsPressurized)
            return SeatHasAir(seat, wanted);
        return BlockAir(block) >= wanted;
    }

    /// <summary>The air beside a block (its grid's room there, else the planet's): <see cref="AirAt"/> on the block's
    /// own grid, without a search for grids.</summary>
    private static double BlockAir(MyTerminalBlock block)
    {
        if (!MySession.Static.Settings.EnableOxygen)
            return 1;
        var at = block.PositionComp.WorldAABB.Center;
        var room = block.CubeGrid.GridSystems?.GasSystem?.GetSafeOxygenBlock(at)?.Room;
        if (room == null)
            return MyOxygenProviderSystem.GetOxygenInPoint(at);
        return room.IsAirtight ? room.OxygenLevel(block.CubeGrid.GridSize) : room.EnvironmentOxygen;
    }

    /// <summary>
    /// A breathing squad member whose leader is on airless ground stays aboard (user, 2026-12-07): it goes to the
    /// nearest place with air, a pressurized seat or a room, and waits there until the leader has air again. True when
    /// it set off.
    /// </summary>
    private bool StayAboard(Assignment a, MyCharacter character)
    {
        if (!a.InGroup || !Breathing(character) || Now < m_nextAboardCheck)
            return false;
        m_nextAboardCheck = Now + AboardCheckSeconds;
        if (LeaderAir(a) >= AirWanted(a, character))
            return false;
        var block = FindAir(a, character, CareBlocks(a, character, SurvivalRules.BlockRangeMeters));
        if (block == null)
            return false;
        m_careNeed = Need.Air;
        m_careStep = CareStep.Air;
        m_careBlock = block;
        m_careAlone = false;
        m_aboard = true;
        m_lastCareFrame = -1;
        if (block is MyCockpit)
            CrewRegistry.Reservations.TryReserve(a.IdentityId, SeatKey(block.EntityId), Now);
        ModLink.SendEvent(a.IdentityId, SurvivalRules.StayingAboardEvent, block.DisplayNameText);
        return true;
    }

    /// <summary>
    /// With nowhere with air to go, a crew member without a helmet shuts the open doors that let its room's air out
    /// (user, 2026-12-07): by a button whose own action closes the door, else the door itself, within reach
    /// (<see cref="DoorControls"/>). A vent can then fill the room again. Says "sealing" (detail: the door). False when
    /// there was no door to shut.
    /// </summary>
    private bool SealRoom(Assignment a, MyCharacter character)
    {
        var at = character.PositionComp.WorldAABB.Center;
        var box = new BoundingBoxD(at - 0.5, at + 0.5);
        s_airNear.Clear();
        MyGamePruningStructure.GetTopMostEntitiesInBox(ref box, s_airNear);
        var grids = s_airNear.OfType<MyCubeGrid>().ToList();
        s_airNear.Clear();
        foreach (var grid in grids)
        {
            foreach (var door in DoorControls.LeakyDoors(grid, at))
            {
                if (!DoorControls.Close(door, a.IdentityId, at))
                    continue;
                Common.Logger.Info($"Crew {a.CrewId} is short of air and shuts {door.DisplayNameText}");
                ModLink.SendEvent(a.IdentityId, SurvivalRules.SealingEvent, door.DisplayNameText);
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a teleport spot leaves a breathing crew member without air (the stuck and left-behind moves
    /// skip it then).</summary>
    private bool SpotWithoutAir(Assignment a, MyCharacter character, MatrixD spot)
    {
        return Breathing(character) && AirAt(spot.Translation + (spot.Up * 0.9), null) < AirWanted(a, character);
    }
}
