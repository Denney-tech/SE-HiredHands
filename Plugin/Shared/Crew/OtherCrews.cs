using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using Shared.Plugin;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// Other crew mods' bots, on the game's side of <see cref="OtherCrewRules"/> (mod compatibility, user 2026-12-09:
/// interact, don't exclude). Recognises Living Crews, Controllable Crew and AiEnabled bots, finds the allied ones near a
/// crew member, and holds AiEnabled's API, which it sends once from its BeforeStart: the listener goes up as the
/// session starts loading, before any mod's BeforeStart.
/// </summary>
internal static class OtherCrews
{
    private static readonly Guid ControllableCrewKey = new(OtherCrewRules.ControllableCrewStorage);

    private static bool listening;

    private static Func<long, bool> aiEnabledIsBot;

    private static Action<long, string> aiEnabledPerform;

    /// <summary>Whether AiEnabled's API arrived this session.</summary>
    public static bool AiEnabledApi => aiEnabledIsBot != null;

    /// <summary>Subscribes to the session's start of loading and its unloading (once, from
    /// <see cref="Patches.PatchHelpers.Configure"/>).</summary>
    public static void Init()
    {
        MySession.OnLoading += Listen;
        MySession.OnUnloading += Clear;
    }

    private static void Clear()
    {
        if (listening)
        {
            try
            {
                MyAPIGateway.Utilities?.UnregisterMessageHandler(OtherCrewRules.AiEnabledChannel, OnAiEnabled);
            }
            catch (Exception e)
            {
                Common.Logger.Warning($"Unregistering AiEnabled's API channel failed: {e.Message}");
            }
        }

        listening = false;
        aiEnabledIsBot = null;
        aiEnabledPerform = null;
    }

    /// <summary>A player: not an NPC identity and not a bot's. A bot's player id has a serial above 0 (ours and the
    /// game's SpawnBot alike, whose identities the game doesn't count as NPC ones); a person's is serial 0. Other mods'
    /// bots are never greeted or billed as players.</summary>
    public static bool IsPlayer(long identityId)
    {
        if (identityId == 0 || MySession.Static.Players.IdentityIsNpc(identityId))
            return false;
        return !MySession.Static.Players.TryGetPlayerId(identityId, out var id) || id.SerialId == 0;
    }

    /// <summary>Whose a character is (<see cref="OtherCrew.None"/> for a player or one of ours).</summary>
    public static OtherCrew Kind(MyCharacter c, long identityId)
    {
        if (c == null || identityId == 0)
            return OtherCrew.None;
        var faction = MySession.Static.Factions.GetPlayerFaction(identityId);
        bool ae = false;
        try
        {
            ae = aiEnabledIsBot != null && aiEnabledIsBot(c.EntityId);
        }
        catch (Exception e)
        {
            Common.Logger.Warning($"AiEnabled's IsBot failed: {e.Message}");
            aiEnabledIsBot = null;
        }

        return OtherCrewRules.Classify(CrewRegistry.Get(identityId) != null, IsPlayer(identityId), c.Storage != null && c.Storage.ContainsKey(ControllableCrewKey),
            ae, faction?.Name, faction?.Description);
    }

    /// <summary>Other mods' bots within <paramref name="radius"/> of <paramref name="at"/>, alive and allied to
    /// <paramref name="ourIdentity"/> (its faction, or one the game calls friendly), with their kind.</summary>
    public static IEnumerable<(MyCharacter Character, long IdentityId, OtherCrew Kind)> AlliedNear(Vector3D at, double radius, long ourIdentity)
    {
        var sphere = new BoundingSphereD(at, radius);
        var mine = MySession.Static.Factions.GetPlayerFaction(ourIdentity);
        foreach (var e in MyEntities.GetEntitiesInSphere(ref sphere))
        {
            // Not MyCharacter.IsBot: a bot from the game's SpawnBot has no NPC identity, so the game calls it a player.
            if (e is not MyCharacter c || c.IsDead || c.MarkedForClose)
                continue;
            long id = c.GetPlayerIdentityId();
            if (id == 0 || id == ourIdentity)
                continue;
            var kind = Kind(c, id);
            if (kind == OtherCrew.None || !Allied(mine, id))
                continue;
            yield return (c, id, kind);
        }
    }

    /// <summary>Asks an AiEnabled bot to wave back after it is greeted; nothing for other mods' bots.</summary>
    public static void WaveBack(MyCharacter bot)
    {
        try
        {
            aiEnabledPerform?.Invoke(bot.EntityId, OtherCrewRules.WaveBack);
        }
        catch (Exception e)
        {
            Common.Logger.Warning($"AiEnabled's Perform failed: {e.Message}");
            aiEnabledPerform = null;
        }
    }

    private static bool Allied(IMyFaction mine, long id)
    {
        var theirs = MySession.Static.Factions.GetPlayerFaction(id);
        if (mine == null || theirs == null)
            return false;
        bool friendly = MySession.Static.Factions.GetRelationBetweenFactions(mine.FactionId, theirs.FactionId).Item1 == MyRelationsBetweenFactions.Friends;
        return OtherCrewRules.Allied(mine == theirs, friendly);
    }

    private static void Listen()
    {
        Clear();
        if (MyAPIGateway.Utilities == null)
            return;
        MyAPIGateway.Utilities.RegisterMessageHandler(OtherCrewRules.AiEnabledChannel, OnAiEnabled);
        listening = true;
    }

    private static void OnAiEnabled(object payload)
    {
        if (payload is not Dictionary<string, Delegate> api)
            return;
        aiEnabledIsBot = api.TryGetValue("IsBot", out var isBot) ? isBot as Func<long, bool> : null;
        aiEnabledPerform = api.TryGetValue("Perform", out var perform) ? perform as Action<long, string> : null;
        Common.Logger.Info($"AiEnabled's API arrived: {(aiEnabledIsBot != null ? "IsBot" : "no IsBot")}, {(aiEnabledPerform != null ? "Perform" : "no Perform")}.");
    }
}
