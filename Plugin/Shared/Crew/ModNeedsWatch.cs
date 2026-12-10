using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Game.World;
using Sandbox.ModAPI;

namespace Shared.Crew;

/// <summary>
/// iSurvival's needs for crew (mod compatibility, 2026-12-09): its drain skips bots unless a mod lists them on its NEEDS
/// channel (<see cref="ModNeedsPost"/>). The plugin, which feeds and waters them, lists every living crew body whose
/// assignment has Survival/ModNeeds on, every <see cref="ModNeedsPost.EverySeconds"/>. Without iSurvival nobody
/// listens and the post costs nothing.
/// </summary>
internal static class ModNeedsWatch
{
    private static readonly List<long> Ids = new();

    private static double next;

    /// <summary>How many sources the last post used (emptied when no longer needed).</summary>
    private static int posts;

    public static void Update(double now)
    {
        if (now < next && now >= next - (2 * ModNeedsPost.EverySeconds))
            return;
        next = now + ModNeedsPost.EverySeconds;
        Ids.Clear();
        foreach (var a in CrewRegistry.All)
        {
            if (a.Survival == null || !a.Survival.ModNeeds)
                continue;
            var body = MySession.Static.Players.TryGetIdentity(a.IdentityId)?.Character;
            if (body != null && !body.IsDead && !body.MarkedForClose)
                Ids.Add(body.EntityId);
        }

        if (Ids.Count == 0 && posts == 0)
            return;
        foreach (var text in ModNeedsPost.Messages(Ids, posts))
            MyAPIGateway.Utilities.SendModMessage(ModNeedsPost.Channel, text);
        posts = ModNeedsPost.Posts(Ids.Count);
    }

    /// <summary>Forgets the last post as the session unloads.</summary>
    public static void Clear()
    {
        Ids.Clear();
        posts = 0;
        next = 0;
    }
}
