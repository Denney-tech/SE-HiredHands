using HarmonyLib;
using Sandbox.Game.Multiplayer;
using Shared.Crew;
using VRage.Game;

namespace Shared.Patches;

/// <summary>
/// Salvage costs the leader, not the crew member (user, 2026-11-28). Grinding someone else's grid takes reputation
/// from the grinder's identity (<c>MyAngleGrinder.Grind</c> → <c>MyFactionCollection.DamageFactionPlayerReputation</c>,
/// GrindingWelding). For a crew bot that is a throwaway identity, so a squad's salvage would cost nobody anything: the
/// game's own reckoning is charged to the squad's leader instead. Other kinds of damage are left as they are.
/// </summary>
[HarmonyPatch]
public static class ReputationPatches
{
    [HarmonyPrefix]
    [HarmonyPatch(typeof(MyFactionCollection), nameof(MyFactionCollection.DamageFactionPlayerReputation))]
    private static void DamageFactionPlayerReputationPrefix(ref long playerIdentityId, MyReputationDamageType repDamageType)
    {
        if (repDamageType != MyReputationDamageType.GrindingWelding)
            return;
        var a = CrewRegistry.Get(playerIdentityId);
        if (a != null && a.InSquad)
            playerIdentityId = a.LeaderIdentityId;
    }
}
