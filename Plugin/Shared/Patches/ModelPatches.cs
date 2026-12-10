using System.Collections.Generic;
using HarmonyLib;
using Sandbox.Definitions;

namespace Shared.Patches;

/// <summary>
/// Lets the mod pick the model of a crew member whose tier names another mod's bot definition (mod compatibility,
/// user 2026-12-09). The game samples a spawning bot's model from its definition's private BotModels list
/// (<c>MyAgentDefinition.GetBotModel</c>, called once per spawn inside the synchronous spawn call,
/// <c>MyAIComponent.SpawnAgent</c>). The mod can rewrite that list only for its own definitions; for any other it
/// sends the model just before the spawn (<see cref="Pick"/>) and clears it just after, and this prefix hands it out
/// once. Without a pick the game samples as always.
/// </summary>
[HarmonyPatch]
public static class ModelPatches
{
    /// <summary>The model the next sample of each bot definition (by subtype) returns.</summary>
    private static readonly Dictionary<string, string> Picks = new();

    /// <summary>Whether the prefix is in (the method was found), so the mod may count on it.</summary>
    public static bool Patched { get; private set; }

    /// <summary>The next model sampled from <paramref name="botSubtype"/>; an empty model clears it.</summary>
    public static void Pick(string botSubtype, string model)
    {
        if (string.IsNullOrEmpty(botSubtype))
            return;
        if (string.IsNullOrEmpty(model))
            Picks.Remove(botSubtype);
        else
            Picks[botSubtype] = model;
    }

    public static void Clear() => Picks.Clear();

    [HarmonyPrepare]
    private static bool Prepare()
    {
        Patched = AccessTools.Method(typeof(MyAgentDefinition), nameof(MyAgentDefinition.GetBotModel), new[] { typeof(float) }) != null;
        if (!Patched)
            Shared.Plugin.Common.Logger.Warning("MyAgentDefinition.GetBotModel changed in a game update: crew of other mods' bot definitions wear the definition's own models");
        return Patched;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(MyAgentDefinition), nameof(MyAgentDefinition.GetBotModel))]
    private static bool GetBotModelPrefix(MyAgentDefinition __instance, ref string __result)
    {
        string subtype = __instance.Id.SubtypeName;
        if (subtype == null || !Picks.TryGetValue(subtype, out var model))
            return true;
        Picks.Remove(subtype);
        __result = model;
        return false;
    }
}
