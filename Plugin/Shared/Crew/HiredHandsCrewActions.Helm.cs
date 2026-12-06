using HiredHands.Core;
using Sandbox.Game.AI;
using Sandbox.Game.Entities;
using VRage.Game;
using VRage.Game.AI;

namespace Shared.Crew;

/// <summary>
/// Pilots at the helm (Phase 8; user decisions 2026-11-27). The mod flies the vehicle with its own blocks; the bot only
/// has to be in the seat. A pilot with a flight order or crewing an escort vehicle (<see cref="Assignment.AtHelm"/>)
/// goes to its helm and stays there; a squad pilot at any helm stays aboard when its leader gets out, until the squad
/// disembarks (the mod takes it out of the seat). It stays seated in a fight.
/// </summary>
public partial class HiredHandsCrewActions
{
    /// <summary>Whether this pilot sits at a helm it keeps: its post while <see cref="Assignment.AtHelm"/>, or any helm
    /// in a squad.</summary>
    [MyBehaviorTreeAction("HH_KeepsHelm", ReturnsRunning = false)]
    protected MyBehaviorTreeState KeepsHelm()
    {
        var a = Assignment;
        if (a == null || a.Role != CrewRole.Pilot || Bot?.HumanoidEntity?.Parent is not MyCockpit seat || !seat.EnableShipControl)
            return MyBehaviorTreeState.FAILURE;
        if (a.InSquad)
            return MyBehaviorTreeState.SUCCESS;
        return a.AtHelm && seat.EntityId == a.PostId ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Whether this pilot must be at its helm post (<see cref="Assignment.AtHelm"/>) and has a seat to go to.</summary>
    [MyBehaviorTreeAction("HH_NeedsHelm", ReturnsRunning = false)]
    protected MyBehaviorTreeState NeedsHelm()
    {
        var a = Assignment;
        return a != null && a.Role == CrewRole.Pilot && a.AtHelm && MyEntities.GetEntityById(a.PostId) is MyCockpit { EnableShipControl: true }
            ? MyBehaviorTreeState.SUCCESS
            : MyBehaviorTreeState.FAILURE;
    }
}
