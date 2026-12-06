using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using HiredHands.Core;
using Sandbox.Game.AI;
using Sandbox.Game.GameSystems;
using Sandbox.Game.Multiplayer;
using Sandbox.Game.World;
using Shared.Crew;
using Shared.Plugin;
using Shared.Tools;
using SpaceEngineers.Game.AI;

namespace Shared.Patches;

/// <summary>
/// Moves the game's two removals of bots far from players to the configured <c>BotRemovalRangeMeters</c>, for every
/// bot (user decision, 2026-11-26). See <see cref="BotRemoval"/> for the rules. Each transpiler swaps only the
/// range constant (and, for distant bots, the RemoveBot call, for <c>KeepCrewWhenNobodyOnline</c>); if a game update
/// changes the method so the constant isn't found exactly once, it leaves the method as it is and logs a warning.
/// The range is read on every pass, so a config change applies from the next one.
/// </summary>
[HarmonyPatch]
public static class BotRemovalPatches
{
    /// <summary>The game's fauna cleanup distance squared: 1 km (MySpaceFaunaComponent.UpdateAfterSimulation).</summary>
    private const double GameFaunaRangeSquared = 1000000.0;

    public static int RangeMeters => BotRemoval.Clamp(Common.Config?.BotRemovalRangeMeters ?? BotRemoval.GameRangeMeters);

    public static float DistantRangeSquared()
    {
        float r = RangeMeters;
        return r * r;
    }

    public static double FaunaRangeSquared()
    {
        double r = BotRemoval.FaunaRange(RangeMeters);
        return r * r;
    }

    /// <summary>Stands in for <c>MyAIComponent.RemoveBot</c> in the distant-bot pass.</summary>
    public static void RemoveDistantBot(MyAIComponent ai, MyPlayer.PlayerId playerId, bool removeCharacter)
    {
        if (KeepsCrew(playerId))
            return;
        HiredHandsCrewActions.StoreSurplusBeforeRemoval(playerId);
        ai.RemoveBot(playerId, removeCharacter);
    }

    /// <summary>Stands in for <c>MyAIComponent.RemoveBot</c> in the fauna cleanup.</summary>
    public static void RemoveFaunaBot(MyAIComponent ai, MyPlayer.PlayerId playerId, bool removeCharacter)
    {
        HiredHandsCrewActions.StoreSurplusBeforeRemoval(playerId);
        ai.RemoveBot(playerId, removeCharacter);
    }

    /// <summary>Distance to the nearest player who controls something (what both rules measure), or infinity.</summary>
    public static double NearestPlayerDistance(VRageMath.Vector3D position)
    {
        double best = double.PositiveInfinity;
        foreach (var player in Sync.Players.GetOnlinePlayers())
        {
            if (player.Id.SerialId == 0 && player.Controller.ControlledEntity != null)
                best = System.Math.Min(best, VRageMath.Vector3D.Distance(position, player.GetPosition()));
        }

        return best;
    }

    /// <summary>With nobody online the game removes every bot; the toggle keeps Hired Hands crew working.</summary>
    private static bool KeepsCrew(MyPlayer.PlayerId playerId)
    {
        if (Common.Config?.KeepCrewWhenNobodyOnline != true || AnyPlayerControls())
            return false;
        return Sync.Players.TryGetPlayerById(playerId, out var player) && player.Identity != null
            && CrewRegistry.Get(player.Identity.IdentityId) != null;
    }

    /// <summary>Whether any player controls something: the positions both game rules measure from.</summary>
    private static bool AnyPlayerControls()
    {
        foreach (var player in Sync.Players.GetOnlinePlayers())
        {
            if (player.Id.SerialId == 0 && player.Controller.ControlledEntity != null)
                return true;
        }

        return false;
    }

    [HarmonyTranspiler]
    [HarmonyPatch(typeof(MyEnvironmentBotSpawningSystem), nameof(MyEnvironmentBotSpawningSystem.RemoveDistantBots))]
    private static IEnumerable<CodeInstruction> DistantBotsTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        var il = instructions.ToList();
        var range = AccessTools.Field(typeof(MyEnvironmentBotSpawningSystem), "BOT_DESPAWN_DISTANCE_SQ");
        var removeBot = AccessTools.Method(typeof(MyAIComponent), nameof(MyAIComponent.RemoveBot));
        var ranges = range == null ? new List<int>() : il.FindAllIndex(ci => ci.LoadsField(range));
        var removes = removeBot == null ? new List<int>() : il.FindAllIndex(ci => ci.Calls(removeBot));
        if (ranges.Count != 1 || removes.Count != 1)
        {
            Unchanged("MyEnvironmentBotSpawningSystem.RemoveDistantBots", "BOT_DESPAWN_DISTANCE_SQ " + ranges.Count + "x, RemoveBot " + removes.Count + "x");
            return il;
        }

        // In place, so the instructions keep their labels.
        Redirect(il[ranges[0]], nameof(DistantRangeSquared));
        Redirect(il[removes[0]], nameof(RemoveDistantBot));
        return il;
    }

    [HarmonyTranspiler]
    [HarmonyPatch(typeof(MySpaceFaunaComponent), nameof(MySpaceFaunaComponent.UpdateAfterSimulation))]
    private static IEnumerable<CodeInstruction> FaunaTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        var il = instructions.ToList();
        var removeBot = AccessTools.Method(typeof(MyAIComponent), nameof(MyAIComponent.RemoveBot));
        var ranges = il.FindAllIndex(ci => ci.opcode == OpCodes.Ldc_R8 && ci.operand is double d && d == GameFaunaRangeSquared);
        var removes = removeBot == null ? new List<int>() : il.FindAllIndex(ci => ci.Calls(removeBot));
        if (ranges.Count != 1 || removes.Count != 1)
        {
            Unchanged("MySpaceFaunaComponent.UpdateAfterSimulation", "the 1 km constant " + ranges.Count + "x, RemoveBot " + removes.Count + "x");
            return il;
        }

        Redirect(il[ranges[0]], nameof(FaunaRangeSquared));
        Redirect(il[removes[0]], nameof(RemoveFaunaBot));
        return il;
    }

    private static void Redirect(CodeInstruction instruction, string method)
    {
        instruction.opcode = OpCodes.Call;
        instruction.operand = AccessTools.Method(typeof(BotRemovalPatches), method);
    }

    private static void Unchanged(string method, string found)
    {
        Common.Logger.Warning($"{method} changed in a game update ({found}): bots there keep the game's removal range");
    }
}
