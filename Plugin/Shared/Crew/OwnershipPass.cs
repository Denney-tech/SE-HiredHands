using System.Collections.Generic;
using System.Linq;
using Sandbox.Engine.Multiplayer;
using Sandbox.Game.Entities;
using Sandbox.Game.Multiplayer;
using Sandbox.Game.World;
using VRage.Game;
using VRage.Network;

namespace Shared.Crew;

/// <summary>
/// Gives blocks that crew own or built to the grid's players (user, 2026-11-26). Welding can make a crew identity
/// a block's owner (a repair that makes a block functional again) and the welder makes it the owner and author of
/// what it places from a projection, as for anyone. Every 5 minutes, one crew grid group every few seconds, this
/// moves owner and BuiltBy (whose PCU and block limits count it) of such blocks to the grid's biggest owner that
/// isn't crew, else the crew's faction leader, shared with the faction. Only identities Hired Hands used for crew
/// are touched (<see cref="CrewRegistry.CrewIdentities"/>), never other NPCs' blocks.
/// </summary>
public static class OwnershipPass
{
    public const double PeriodSeconds = 300;

    /// <summary>The most time between two grid groups of one round.</summary>
    private const double MaxStepSeconds = 5;

    private static readonly Queue<long> Pending = new();

    private static double nextRound = PeriodSeconds;

    private static double nextStep;

    private static double stepSeconds;

    public static void Update()
    {
        var session = MySession.Static;
        if (session == null || !Sync.IsServer || CrewRegistry.CrewIdentities.Count == 0)
            return;
        double now = session.ElapsedPlayTime.TotalSeconds;
        if (Pending.Count == 0)
        {
            if (now < nextRound)
                return;
            nextRound = now + PeriodSeconds;
            foreach (long gridId in CrewGroups())
                Pending.Enqueue(gridId);
            stepSeconds = System.Math.Min(MaxStepSeconds, PeriodSeconds / (Pending.Count + 1));
            nextStep = now;
        }

        if (Pending.Count == 0 || now < nextStep)
            return;
        nextStep = now + stepSeconds;
        try
        {
            RunGroup(Pending.Dequeue());
        }
        catch (System.Exception e)
        {
            Shared.Plugin.Common.Logger.Error($"Crew ownership pass failed: {e}");
        }
    }

    /// <summary>Runs every crew grid group now (scenarios); the number of blocks handed over.</summary>
    public static int RunNow()
    {
        return CrewGroups().Sum(RunGroup);
    }

    public static void Reset()
    {
        Pending.Clear();
        nextRound = PeriodSeconds;
    }

    /// <summary>One grid id per grid group that crew are assigned to.</summary>
    private static List<long> CrewGroups()
    {
        var seen = new HashSet<MyCubeGrid>();
        var result = new List<long>();
        foreach (var a in CrewRegistry.All)
        {
            if (MyEntities.GetEntityById(a.GridId) is not MyCubeGrid grid || grid.MarkedForClose || seen.Contains(grid))
                continue;
            foreach (var node in MyCubeGridGroups.Static.Mechanical.GetGroupNodes(grid))
                seen.Add(node);
            result.Add(grid.EntityId);
        }

        return result;
    }

    /// <summary>Hands over the crew-owned and crew-built blocks of one grid group.</summary>
    private static int RunGroup(long gridId)
    {
        if (MyEntities.GetEntityById(gridId) is not MyCubeGrid home || home.MarkedForClose)
            return 0;
        var crew = CrewRegistry.CrewIdentities;
        var grids = MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home).Where(g => !g.MarkedForClose && g.Projector == null).ToList();
        long groupOwner = BiggestOwner(grids, crew);
        long leader = FactionLeader(grids, crew);
        int moved = 0;
        foreach (var grid in grids)
        {
            long target = BiggestOwner(new List<MyCubeGrid> { grid }, crew);
            if (target == 0)
                target = groupOwner != 0 ? groupOwner : leader;
            if (target == 0 || crew.Contains(target))
                continue;

            foreach (var block in grid.GetFatBlocks().ToList())
            {
                if (block.IDModule == null || !crew.Contains(block.OwnerId))
                    continue;
                // The game changes an owned block's owner only by way of nobody (MyCubeGrid.OnChangeOwnerRequest).
                grid.ChangeOwnerRequest(grid, block, 0, MyOwnershipShareModeEnum.Faction);
                grid.ChangeOwnerRequest(grid, block, target, MyOwnershipShareModeEnum.Faction);
                moved++;
            }

            foreach (long author in grid.GetBlocks().Select(b => b.BuiltBy).Where(crew.Contains).Distinct().ToList())
            {
                moved += grid.GetBlocks().Count(b => b.BuiltBy == author);
                // MyBlockLimits.TransferBlocksBuiltByID's server steps, without a player's transfer request.
                grid.TransferBlocksBuiltByID(author, target);
                MyMultiplayer.RaiseStaticEvent((IMyEventOwner x) => MyBlockLimits.TransferBlocksBuiltByIDClient, grid.EntityId, author, target);
            }
        }

        return moved;
    }

    /// <summary>The identity owning the most blocks of the grids, crew and nobody aside; or 0.</summary>
    private static long BiggestOwner(List<MyCubeGrid> grids, HashSet<long> crew)
    {
        var counts = new Dictionary<long, int>();
        foreach (var grid in grids)
        {
            foreach (var block in grid.GetFatBlocks())
            {
                long owner = block.OwnerId;
                if (owner == 0 || crew.Contains(owner))
                    continue;
                counts.TryGetValue(owner, out int n);
                counts[owner] = n + 1;
            }
        }

        return counts.Count == 0 ? 0 : counts.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First().Key;
    }

    /// <summary>The leader (the founder first) of the faction of the crew assigned to these grids; or 0.</summary>
    private static long FactionLeader(List<MyCubeGrid> grids, HashSet<long> crew)
    {
        var ids = new HashSet<long>(grids.Select(g => g.EntityId));
        foreach (var a in CrewRegistry.All)
        {
            if (!ids.Contains(a.GridId) || MySession.Static.Factions.GetPlayerFaction(a.IdentityId) is not MyFaction faction)
                continue;
            if (faction.FounderId != 0 && !crew.Contains(faction.FounderId))
                return faction.FounderId;
            foreach (var member in faction.Members.Values)
            {
                if (member.IsLeader && !crew.Contains(member.PlayerId))
                    return member.PlayerId;
            }
        }

        return 0;
    }
}
