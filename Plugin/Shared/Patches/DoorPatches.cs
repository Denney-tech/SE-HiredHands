using System;
using HarmonyLib;
using Sandbox.Game.AI.Navigation;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Multiplayer;
using Sandbox.Game.World;
using Shared.Crew;

namespace Shared.Patches;

/// <summary>
/// Crew go through doors that buttons drive by their buttons (Phase 16, user 2026-12-07: all crew, so nobody vents
/// the rooms helmetless crew live in). The game's bots open every door on their walk directly
/// (MyPathSteering.OpenDoorsAlongPath asks MyDoorBase.SetOpenRequest, whose server half is ApplyOpenRequest, each frame
/// while it is closed); for a crew member
/// that request becomes a press of the button on its side (<see cref="DoorControls.CycleThrough"/>), and the walk holds
/// at the door as the game's own does for a door still opening, until the cycle opens it. Doors no button drives, and
/// other bots, are left to the game.
/// </summary>
[HarmonyPatch]
public static class DoorPatches
{
    /// <summary>The server half of every open request (MyDoorBase.SetOpenRequest).</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(MyDoorBase), "ApplyOpenRequest")]
    private static bool ApplyOpenRequestPrefix(MyDoorBase __instance, bool open, long identityId)
    {
        if (!open || !Sync.IsServer || CrewRegistry.Get(identityId) == null || __instance.Open)
            return true;
        if (MySession.Static.Players.TryGetIdentity(identityId)?.Character is not MyCharacter body)
            return true;
        return !DoorControls.CycleThrough(__instance, identityId, body.PositionComp.WorldAABB.Center);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MyPathSteering), "OpenDoorsAlongPath")]
    private static void OpenDoorsAlongPathPostfix(MyPathSteering __instance, MyCharacter character)
    {
        if (character != null && DoorControls.Holding(character.GetPlayerIdentityId()))
            __instance.Parent.WaitForClearPathCountdown = Math.Max(__instance.Parent.WaitForClearPathCountdown, 2);
    }
}
