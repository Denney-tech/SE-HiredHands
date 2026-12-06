using System;
using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.World;
using VRage.Game;

namespace Shared.Crew;

/// <summary>
/// Blocks an engineer can't supply (user, 2026-11-26). <c>HH_OutOfParts</c> puts the block on this engineer's waiting
/// list: <see cref="PlanBatch"/> skips it, so the engineer repairs what it can and otherwise idles at its post. It
/// tries the block again after <see cref="WaitRetrySeconds"/>, or as soon as a store holds a part it needs
/// (<see cref="WatchWaiting"/>). When an assembler has its parts queued but hasn't produced for
/// <see cref="StallSeconds"/>, it reports "waiting-for-materials" once, naming the ingots missing.
/// </summary>
public partial class HiredHandsCrewActions
{
    private const double WaitRetrySeconds = 30;

    private const double StallSeconds = 30;

    /// <summary>With nothing in hand, the grid group is scanned for damage at most this often.</summary>
    private const double IdleScanSeconds = 2;

    private readonly Dictionary<string, WaitingBlock> m_waiting = new Dictionary<string, WaitingBlock>();

    private double m_nextIdleScan;

    /// <summary>How often the faction's progression is shared again (players research more meanwhile).</summary>
    private const double ResearchShareSeconds = 10;

    private double m_nextResearchShare;

    /// <summary>Called by <see cref="CrewWatch"/>: keeps this crew member's progression in step with its faction's.</summary>
    internal void WatchResearch()
    {
        var a = Assignment;
        if (a == null || Now < m_nextResearchShare)
            return;
        bool shared = CrewResearch.ShareFactionResearch(a.IdentityId);
        m_researchShared |= shared;
        m_nextResearchShare = Now + (shared ? ResearchShareSeconds : 1);
    }

    /// <summary>Whether the faction's progression lets this crew member weld the block; reports it once when not, once
    /// the faction's progression was shared (not while its faction membership is still arriving).</summary>
    private bool Researched(MySlimBlock block, long identityId)
    {
        if (CrewResearch.CanUse(identityId, block.BlockDefinition.Id))
            return true;
        var a = Assignment;
        if (a != null && m_researchShared)
            ReportOnce(a, "not-researched", block.BlockDefinition.DisplayNameText);
        return false;
    }

    private bool m_researchShared;

    private bool IsWaiting(MySlimBlock block, double now)
    {
        return m_waiting.TryGetValue(KeyOf(block), out var w) && now < w.RetryAt;
    }

    /// <summary>Puts the picked block on the waiting list until the next retry.</summary>
    private void WaitForParts(MySlimBlock block)
    {
        var key = KeyOf(block);
        if (!m_waiting.TryGetValue(key, out var w))
            m_waiting[key] = w = new WaitingBlock { Block = block };
        w.RetryAt = Now + WaitRetrySeconds;
        m_nextIdleScan = 0; // look for other work at once
    }

    /// <summary>Called by <see cref="CrewWatch"/>: retries a waiting block once a store has its parts, and reports a
    /// stalled queue.</summary>
    internal void WatchWaiting()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (m_waiting.Count == 0 || a == null || character == null || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return;

        double now = Now;
        var sources = CrewInventory.Sources(home, a.IdentityId).ToList();
        var assemblers = sources.OfType<MyAssembler>().ToList();
        foreach (var pair in m_waiting.ToList())
        {
            var w = pair.Value;
            if (w.Block.IsDestroyed || w.Block.CubeGrid.MarkedForClose || !NeedsRepair(w.Block))
            {
                m_waiting.Remove(pair.Key);
                continue;
            }

            if (HasSource(w.Block, character, sources))
            {
                w.RetryAt = 0; // the parts showed up
                w.StalledSince = -1;
                continue;
            }

            var needed = StillNeeded(w.Block, character);
            var queuing = assemblers.Where(q => needed.Any(kv => Queued(q, kv.Key) > 0)).ToList();
            if (queuing.Count == 0 || queuing.Any(q => q.IsProducing))
            {
                w.StalledSince = -1;
                continue;
            }

            if (w.StalledSince < 0)
                w.StalledSince = now;
            else if (now - w.StalledSince >= StallSeconds)
                ReportOnce(a, "waiting-for-materials", MissingMaterials(queuing, needed, sources));
        }
    }

    /// <summary>The ingredients the queued parts lack, beyond the stores and the assemblers' inputs: "IronIngot x160
    /// at Basic Assembler".</summary>
    private static string MissingMaterials(List<MyAssembler> queuing, Dictionary<MyDefinitionId, int> needed, List<MyTerminalBlock> sources)
    {
        float efficiency = Math.Max(0.01f, MySession.Static?.AssemblerEfficiencyMultiplier ?? 1f);
        var required = new Dictionary<MyDefinitionId, double>();
        foreach (var kv in needed)
        {
            var blueprint = MyDefinitionManager.Static.TryGetBlueprintDefinitionByResultId(kv.Key);
            int perRun = ResultAmount(blueprint, kv.Key);
            if (perRun <= 0)
                continue;
            int runs = (queuing.Sum(q => Queued(q, kv.Key)) + perRun - 1) / perRun;
            foreach (var p in blueprint.Prerequisites)
            {
                required.TryGetValue(p.Id, out var n);
                required[p.Id] = n + ((double)p.Amount * runs / efficiency);
            }
        }

        var missing = new Dictionary<MyDefinitionId, int>();
        foreach (var kv in required)
        {
            double stock = sources.Sum(s => (double)CrewInventory.InventoryOf(s).GetItemAmount(kv.Key))
                + queuing.Sum(q => (double)q.InputInventory.GetItemAmount(kv.Key));
            int lack = (int)Math.Ceiling(kv.Value - stock);
            if (lack > 0)
                missing[kv.Key] = lack;
        }

        var text = missing.Count == 0 ? "materials"
            : string.Join(", ", missing.Select(kv => (MyDefinitionManager.Static.GetPhysicalItemDefinition(kv.Key)?.DisplayNameText ?? kv.Key.SubtypeName) + " x" + kv.Value));
        return text + " at " + string.Join(", ", queuing.Select(q => q.DisplayNameText));
    }

    private sealed class WaitingBlock
    {
        public MySlimBlock Block;

        public double RetryAt;

        public double StalledSince = -1;
    }
}
