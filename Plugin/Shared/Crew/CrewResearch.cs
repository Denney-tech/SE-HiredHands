using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Sandbox.Game.SessionComponents;
using Sandbox.Game.World;
using VRage.Game;

namespace Shared.Crew;

/// <summary>
/// Progression for crew (user, 2026-11-26). With research on, a hand welder only welds blocks its holder has unlocked
/// (<c>MyWelder.Shoot</c>: <c>CheckResearchAndNotify</c>), and every deployment is a fresh identity that knows only the
/// starting blocks. So a crew member gets what its faction's other members have unlocked, the way the game's
/// "share progression" passes research between players (<c>MySessionComponentResearch.ShareResearch</c>, which calls
/// <c>UnlockBlocks</c> for each item). Server side only: no client controls a bot.
/// </summary>
internal static class CrewResearch
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;

    private static readonly FieldInfo Unlocked = typeof(MySessionComponentResearch).GetField("m_unlockedResearch", Instance);

    private static readonly MethodInfo UnlockBlocks = typeof(MySessionComponentResearch).GetMethod("UnlockBlocks", Instance);

    /// <summary>Null when the game's members are all found; otherwise which one is missing.</summary>
    public static readonly string Problem = Unlocked == null ? "MySessionComponentResearch.m_unlockedResearch"
        : UnlockBlocks == null ? "MySessionComponentResearch.UnlockBlocks" : null;

    public static bool Enabled => MySession.Static?.ResearchEnabled == true && MySessionComponentResearch.Static != null;

    /// <summary>Whether this crew member may weld the block (always, with research off).</summary>
    public static bool CanUse(long identityId, MyDefinitionId blockId)
    {
        return !Enabled || MySessionComponentResearch.Static.CanUse(identityId, blockId);
    }

    /// <summary>Unlocks for the crew member what the other members of its faction have unlocked. False when that
    /// couldn't be done yet (no faction yet).</summary>
    public static bool ShareFactionResearch(long crewIdentityId)
    {
        if (!Enabled || Problem != null)
            return true;
        var faction = MySession.Static.Factions.GetPlayerFaction(crewIdentityId);
        if (faction == null)
            return false;

        var research = MySessionComponentResearch.Static;
        var all = (Dictionary<long, HashSet<MyDefinitionId>>)Unlocked.GetValue(research);
        foreach (var member in faction.Members.Keys.ToList())
        {
            if (member == crewIdentityId || CrewRegistry.Get(member) != null || !all.TryGetValue(member, out var theirs))
                continue;
            all.TryGetValue(crewIdentityId, out var mine);
            foreach (var id in theirs.ToList())
            {
                if (mine == null || !mine.Contains(id))
                {
                    UnlockBlocks.Invoke(research, new object[] { crewIdentityId, id });
                    all.TryGetValue(crewIdentityId, out mine);
                }
            }
        }

        return true;
    }
}
