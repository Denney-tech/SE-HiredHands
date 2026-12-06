using System;
using System.Reflection;
using Sandbox.Game.Entities.Cube;
using SpaceEngineers.Game.AI;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// Lets crew actions aim the vanilla walk and use actions (GotoUntilArrival, PlayEmoteAtBlock) at a terminal block
/// they chose. Vanilla keeps that block in private state (<c>MyAstronautActions.m_targetTerminalBlock</c>, set only by
/// FindTerminalBlockWithinDistance), so it is reached through reflection, resolved once. Reflection rather than the
/// publicized references: it behaves the same under Pulsar and Magnetar on .NET Framework and .NET 10.
/// </summary>
internal static class AstronautTargets
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;

    private static readonly FieldInfo TargetTerminalBlock = typeof(MyAstronautActions).GetField("m_targetTerminalBlock", Instance);
    private static readonly FieldInfo TargetCockpit = typeof(MyAstronautActions).GetField("m_targetCockpit", Instance);
    private static readonly MethodInfo UseObjectPosition = typeof(MyAstronautActions).GetMethod("TryGetTerminalUseObjectPosition", Static);
    private static readonly MethodInfo ReachableTarget = typeof(MyAstronautActions).GetMethod("TryGetReachableTarget", Instance);

    /// <summary>Null when the game's members are all found; otherwise which one is missing (a game update renamed it).</summary>
    public static readonly string Problem = FindProblem();

    /// <summary>Where a character stands to use the block, reachable from the bot when the pathfinder can tell.</summary>
    public static Vector3D UseSpot(MyAstronautActions actions, MyTerminalBlock block)
    {
        var args = new object[] { block, null };
        var use = (bool)UseObjectPosition.Invoke(null, args) ? (Vector3D)args[1] : block.PositionComp.WorldAABB.Center;
        var reach = new object[] { block, use, 2.5f, null };
        return (bool)ReachableTarget.Invoke(actions, reach) ? (Vector3D)reach[3] : use;
    }

    /// <summary>A point the bot can walk to within <paramref name="threshold"/> of <paramref name="target"/>, when the
    /// pathfinder finds one; otherwise <paramref name="target"/> itself.</summary>
    public static Vector3D Reachable(MyAstronautActions actions, VRage.Game.Entity.MyEntity entity, Vector3D target, float threshold)
    {
        var reach = new object[] { entity, target, threshold, null };
        return (bool)ReachableTarget.Invoke(actions, reach) ? (Vector3D)reach[3] : target;
    }

    /// <summary>Forgets any seat or terminal block vanilla would check on arrival, for a goal that is neither.</summary>
    public static void ClearBlockTargets(MyAstronautActions actions)
    {
        TargetCockpit.SetValue(actions, null);
        TargetTerminalBlock.SetValue(actions, null);
    }

    /// <summary>Makes <paramref name="block"/> the block vanilla walks to and interacts with (an emote at it).</summary>
    public static void SetTerminalBlock(MyAstronautActions actions, MyTerminalBlock block)
    {
        TargetCockpit.SetValue(actions, null);
        TargetTerminalBlock.SetValue(actions, block);
    }

    private static string FindProblem()
    {
        if (TargetTerminalBlock == null)
            return "MyAstronautActions.m_targetTerminalBlock";
        if (TargetCockpit == null)
            return "MyAstronautActions.m_targetCockpit";
        if (UseObjectPosition == null)
            return "MyAstronautActions.TryGetTerminalUseObjectPosition";
        if (ReachableTarget == null)
            return "MyAstronautActions.TryGetReachableTarget";
        return null;
    }
}
