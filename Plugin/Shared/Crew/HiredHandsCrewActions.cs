using System;
using HiredHands.Core;
using Sandbox.Game.AI;
using Sandbox.Game.Entities;
using SpaceEngineers.Game.AI;
using VRage.Game;
using VRage.Game.AI;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// The "HiredHandsCrew" behaviour: every vanilla combat astronaut action plus the crew's own. Bot definitions
/// with BehaviorType HiredHandsCrew get an instance of this class, so their trees may use both. The descriptor is
/// inherited and single-use, so ours replaces CombatAstronaut's; BehaviorActionImpl is not inherited, so it is
/// repeated here. Crew action names start with HH_ to stay clear of present and future vanilla names.
/// </summary>
[MyBehaviorDescriptor(BehaviorType)]
[BehaviorActionImpl(typeof(MyAstronautLogic))]
public partial class HiredHandsCrewActions : MyCombatAstronautActions
{
    public const string BehaviorType = "HiredHandsCrew";

    public HiredHandsCrewActions(MyHumanoidBot bot)
        : base(bot)
    {
    }

    private Assignment Assignment
    {
        get
        {
            var identity = Bot?.Player?.Identity;
            return identity == null ? null : CrewRegistry.Get(identity.IdentityId);
        }
    }

    /// <summary>Whether the mod has told the plugin what this bot is for.</summary>
    [MyBehaviorTreeAction("HH_HasAssignment", ReturnsRunning = false)]
    protected MyBehaviorTreeState HasAssignment()
    {
        return Assignment != null ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    [MyBehaviorTreeAction("HH_IsRole", ReturnsRunning = false)]
    protected MyBehaviorTreeState IsRole([BTParam] string role)
    {
        var a = Assignment;
        return a != null && CrewRoles.TryParse(role, out var wanted) && a.Role == wanted
            ? MyBehaviorTreeState.SUCCESS
            : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Whether the routine has this bot on the named activity now; an empty activity counts as Duty.</summary>
    [MyBehaviorTreeAction("HH_IsActivity", ReturnsRunning = false)]
    protected MyBehaviorTreeState IsActivity([BTParam] string activity)
    {
        var a = Assignment;
        if (a == null)
            return MyBehaviorTreeState.FAILURE;
        var current = string.IsNullOrEmpty(a.Activity) ? "Duty" : a.Activity;
        return string.Equals(current, activity, StringComparison.OrdinalIgnoreCase)
            ? MyBehaviorTreeState.SUCCESS
            : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>
    /// Whether the bot fights as the vanilla guards do, chasing what it sees, aiming while it closes in and seeking out
    /// alerts: Security and Mercenaries. The other roles fight defensively and get on with their work otherwise
    /// (<see cref="SquadRules.Fights"/>; user, 2026-11-27). A bot without an assignment fights as vanilla.
    /// </summary>
    [MyBehaviorTreeAction("HH_MayChase", ReturnsRunning = false)]
    protected MyBehaviorTreeState MayChase()
    {
        // An escort's close guard fights from the VIP's side and doesn't chase either (user, 2026-11-27).
        // Nor does anyone with a need low that sends it back (user, 2026-12-03: defensive until it has recovered).
        var a = Assignment;
        bool closeGuard = a != null && a.InEscort && a.Patrol == EscortPatrol.Close;
        return a == null || (SquadRules.Fights(a.Role) && !closeGuard && !m_defensive) ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>In a player's squad or escorting one: boarding, left behind, Attack and Hold apply to both.</summary>
    [MyBehaviorTreeAction("HH_InGroup", ReturnsRunning = false)]
    protected MyBehaviorTreeState InGroup()
    {
        return Assignment?.InGroup == true ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    [MyBehaviorTreeAction("HH_InSquad", ReturnsRunning = false)]
    protected MyBehaviorTreeState InSquad()
    {
        return Assignment?.InSquad == true ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>
    /// Tells the mod this bot reached the named point in its tree: an Event message, sent the first time only until the
    /// bot's assignment changes or it is teleported. Always succeeds.
    /// </summary>
    [MyBehaviorTreeAction("HH_Report", ReturnsRunning = false)]
    protected MyBehaviorTreeState Report([BTParam] string name)
    {
        var identity = Bot?.Player?.Identity;
        if (identity != null && !string.IsNullOrEmpty(name) && CrewRegistry.MarkReported(identity.IdentityId, name))
            ModLink.SendEvent(identity.IdentityId, name, string.Empty);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>
    /// Aims the vanilla walk at this bot's post (the assignment's PostId): a seat becomes the seat goal for
    /// GotoUntilArrival and SitInSeat, any other block the block goal for GotoUntilArrival and PlayEmoteAtBlock.
    /// Fails when the bot has no assignment or no usable post.
    /// </summary>
    [MyBehaviorTreeAction("HH_TargetPost", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetPost()
    {
        return TargetAssigned(CrewBlockKind.Post);
    }

    /// <summary>Aims the vanilla walk and SitInSeat at this bot's bed (the assignment's BedId, a cryo chamber).</summary>
    [MyBehaviorTreeAction("HH_TargetBed", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetBed()
    {
        return TargetAssigned(CrewBlockKind.Bed);
    }

    /// <summary>
    /// Gets out of any seat that is not this bot's block of the named kind (Post or Bed), so a crew member leaves its
    /// bed when its shift starts. Always succeeds.
    /// </summary>
    [MyBehaviorTreeAction("HH_StandUpUnless", ReturnsRunning = false)]
    protected MyBehaviorTreeState StandUpUnless([BTParam] string kind)
    {
        if (Bot?.HumanoidEntity?.Parent is MyCockpit seat && CrewBlocks.TryParseKind(kind, out var wanted)
            && CrewBlocks.Find(Assignment, wanted) != seat)
            seat.RemovePilot();

        return MyBehaviorTreeState.SUCCESS;
    }

    private MyBehaviorTreeState TargetAssigned(CrewBlockKind kind)
    {
        var a = Assignment;
        if (a == null || AstronautTargets.Problem != null)
            return MyBehaviorTreeState.FAILURE;
        var block = CrewBlocks.Find(a, kind);
        if (block == null)
            return MyBehaviorTreeState.FAILURE;
        Vector3D goal;
        if (block is MyCockpit seat)
        {
            goal = seat.GetDetectorPosition();
            SetCockpitNavTarget(seat, goal);
        }
        else
        {
            goal = AstronautTargets.UseSpot(this, block);
            AstronautTargets.SetTerminalBlock(this, block);
            SetGridRelativeNavTarget(goal, block.CubeGrid);
        }

        RememberGoal(block.CubeGrid, block.Min, block.Max, block.Orientation.Up, goal);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Whether a squad member acts on the named order now (<see cref="EffectiveOrder"/>: an Attack whose
    /// target is down is the order before it; no order is Follow).</summary>
    [MyBehaviorTreeAction("HH_IsSquadOrder", ReturnsRunning = false)]
    protected MyBehaviorTreeState IsSquadOrder([BTParam] string order)
    {
        var a = Assignment;
        return a != null && a.InGroup && Enum.TryParse(order, true, out SquadOrder wanted) && EffectiveOrder(a) == wanted
            ? MyBehaviorTreeState.SUCCESS
            : MyBehaviorTreeState.FAILURE;
    }
}
