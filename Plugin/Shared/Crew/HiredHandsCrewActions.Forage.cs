using System;
using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Shared.Plugin;
using VRage;
using VRage.Game;
using VRage.Game.AI;
using VRage.Game.Entity;
using VRage.ObjectBuilders;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// A farmer's hunting and gathering on a squad's Forage order (Phase 13; user, 2026-12-05): it hunts the wildlife in its
/// tier's area (wolves, spiders, any mod's animal bot), loots the kills as a player does (an animal keeps its loot in its
/// body), and picks the wild bushes there with the game's own forage call. What it takes is its tier's multiple of what
/// a player gets. On Explore it picks the bushes it passes and loots kills near it. It hauls like a miner.
/// </summary>
public partial class HiredHandsCrewActions
{
    private enum ForageKind
    {
        None,
        Hunt,
        Loot,
        Gather,
    }

    /// <summary>How often the area is searched again while nothing is in hand.</summary>
    private const double ForageScanSeconds = 2;

    /// <summary>The character models of the loaded animal bots (wolves, spiders, mods' animals).</summary>
    private static HashSet<string> s_animalModels;

    private MyEntity m_forage;

    private ForageKind m_forageKind;

    private double m_nextForageScan;

    /// <summary>The order point "nothing-to-forage" was said for, so a new order says it again.</summary>
    private Vector3D? m_forageEmptyAt;

    private static HashSet<string> AnimalModels
    {
        get
        {
            if (s_animalModels == null)
            {
                s_animalModels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var d in MyDefinitionManager.Static.GetBotDefinitions().OfType<MyAnimalBotDefinition>())
                {
                    if (!string.IsNullOrEmpty(d.BotModel))
                        s_animalModels.Add(d.BotModel);
                }
            }

            return s_animalModels;
        }
    }

    private static bool IsAnimal(MyCharacter c) => c != null && !c.MarkedForClose && c.Definition != null && AnimalModels.Contains(c.Definition.Id.SubtypeName);

    /// <summary>Whether a farmer forages now: "Area" on a Forage order (hunt, loot, gather in its tier's area), "Near"
    /// on Explore (loot and gather within 20 m of itself).</summary>
    private static bool Forages(Assignment a, FieldJob job, bool area)
    {
        return a != null && a.Role == CrewRole.Farmer && (area ? job == FieldJob.Forage : job == FieldJob.Scout);
    }

    /// <summary>
    /// Keeps the forager's target: a live animal in the area first (hunted), else the nearest kill with loot or wild bush
    /// not yet picked. With none on a Forage order: "nothing-to-forage" once per order point, and it hauls what it has.
    /// Fails with a full pack (the haul comes first) or nothing to do.
    /// </summary>
    [MyBehaviorTreeAction("HH_PickForage", ReturnsRunning = false)]
    protected MyBehaviorTreeState PickForage([BTParam] string mode)
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        bool area = !string.Equals(mode, "Near", StringComparison.OrdinalIgnoreCase);
        if (character == null || !Forages(a, FieldJobOf(a), area) || PackFull(character))
            return MyBehaviorTreeState.FAILURE;
        var at = character.PositionComp.GetPosition();
        Vector3D centre = at;
        if (area && !TryFieldCentre(a, out centre))
            return MyBehaviorTreeState.FAILURE;
        double radius = area ? Math.Max(FieldRules.WorkMeters, a.WorkRadius) : FieldRules.DetectMeters;
        if (StillForageable(centre, radius, area))
            return MyBehaviorTreeState.SUCCESS;
        m_forage = null;
        m_forageKind = ForageKind.None;
        if (Now < m_nextForageScan)
            return MyBehaviorTreeState.FAILURE;
        m_nextForageScan = Now + ForageScanSeconds;

        var sphere = new BoundingSphereD(centre, radius);
        var found = MyEntities.GetEntitiesInSphere(ref sphere).ToList();
        var inventory = character.GetInventory();
        MyCharacter prey = null;
        MyEntity pick = null;
        ForageKind kind = ForageKind.None;
        double best = double.MaxValue;
        double bestPrey = double.MaxValue;
        foreach (var e in found)
        {
            double d = Vector3D.DistanceSquared(e.PositionComp.GetPosition(), at);
            if (e is MyCharacter c && c != character && IsAnimal(c))
            {
                if (!c.IsDead && area && d < bestPrey)
                {
                    prey = c;
                    bestPrey = d;
                }
                else if (c.IsDead && d < best && HasLoot(c))
                {
                    pick = c;
                    kind = ForageKind.Loot;
                    best = d;
                }
            }
            else if (e is MyForageableEntity bush && Pickable(bush) && d < best)
            {
                pick = bush;
                kind = ForageKind.Gather;
                best = d;
            }
        }

        if (prey != null)
        {
            m_forage = prey;
            m_forageKind = ForageKind.Hunt;
            return MyBehaviorTreeState.SUCCESS;
        }

        if (pick != null && inventory != null)
        {
            m_forage = pick;
            m_forageKind = kind;
            return MyBehaviorTreeState.SUCCESS;
        }

        if (area)
        {
            if (m_forageEmptyAt == null || Vector3D.DistanceSquared(m_forageEmptyAt.Value, centre) > 1)
            {
                m_forageEmptyAt = centre;
                ModLink.SendEvent(a.IdentityId, FieldRules.NothingToForageEvent, string.Empty);
            }

            m_haulNow = true;
        }

        return MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Whether the current target is still worth going for, and still within the search sphere.</summary>
    private bool StillForageable(Vector3D centre, double radius, bool area)
    {
        if (m_forage == null || m_forage.MarkedForClose || Vector3D.Distance(m_forage.PositionComp.GetPosition(), centre) > radius + 10)
            return false;
        switch (m_forageKind)
        {
            case ForageKind.Hunt:
                // A kill is looted next: the pick goes to the body.
                if (m_forage is MyCharacter prey && prey.IsDead && HasLoot(prey))
                {
                    m_forageKind = ForageKind.Loot;
                    return true;
                }

                return area && m_forage is MyCharacter live && !live.IsDead;
            case ForageKind.Loot:
                return m_forage is MyCharacter body && HasLoot(body);
            case ForageKind.Gather:
                return m_forage is MyForageableEntity bush && Pickable(bush);
            default:
                return false;
        }
    }

    private static bool HasLoot(MyCharacter body) => body.GetInventory() is { } inventory && inventory.GetItemsCount() > 0;

    private static bool Pickable(MyForageableEntity bush) => !bush.MarkedForClose && !bush.WasForaged && !bush.IsBeingForaged;

    /// <summary>The prey becomes the bot's target for the vanilla engage actions (as an Attack order's target does).</summary>
    [MyBehaviorTreeAction("HH_HuntTarget", ReturnsRunning = false)]
    protected MyBehaviorTreeState HuntTarget()
    {
        if (m_forageKind != ForageKind.Hunt || m_forage is not MyCharacter prey || prey.IsDead || prey.MarkedForClose)
            return MyBehaviorTreeState.FAILURE;
        SetCombatTarget(prey, null);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Aims the walk at the kill or the bush.</summary>
    [MyBehaviorTreeAction("HH_TargetForage", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetForage()
    {
        if (m_forage == null || m_forage.MarkedForClose || (m_forageKind != ForageKind.Loot && m_forageKind != ForageKind.Gather))
            return MyBehaviorTreeState.FAILURE;
        var goal = m_forage.PositionComp.WorldAABB.Center;
        AstronautTargets.ClearBlockTargets(this);
        SetGridRelativeNavTarget(goal, null);
        RememberGroundGoal(goal);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Within a player's reach of the kill or the bush.</summary>
    [MyBehaviorTreeAction("HH_InForageReach", ReturnsRunning = false)]
    protected MyBehaviorTreeState InForageReach()
    {
        var character = Bot?.HumanoidEntity;
        if (character == null || m_forage == null || m_forage.MarkedForClose)
            return MyBehaviorTreeState.FAILURE;
        var head = character.GetHeadMatrix(true).Translation;
        bool near = m_forage.PositionComp.WorldAABB.Distance(head) <= CrewInventory.UseReach
            || Vector3D.Distance(m_forage.PositionComp.GetPosition(), character.PositionComp.GetPosition()) <= CrewInventory.UseReach;
        if (!near)
            return MyBehaviorTreeState.FAILURE;
        ArrivedAtGoal();
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>
    /// Loots the kill (everything it carries, as a player's loot screen) or picks the bush (the game's forage call with
    /// the bot as the collector), then adds the rest of its tier's multiple of what came in. Says "hunted" or "foraged".
    /// </summary>
    [MyBehaviorTreeAction("HH_Forage", ReturnsRunning = false)]
    protected MyBehaviorTreeState Forage()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var inventory = character?.GetInventory();
        if (a == null || inventory == null || m_forage == null || m_forage.MarkedForClose)
            return MyBehaviorTreeState.FAILURE;
        var taken = new Dictionary<MyDefinitionId, int>();
        string what;
        string eventName;
        if (m_forageKind == ForageKind.Loot && m_forage is MyCharacter body)
        {
            foreach (var kv in Contents(body.GetInventory()))
            {
                int n = CrewInventory.Move(body.GetInventory(), inventory, kv.Key, kv.Value);
                if (n > 0)
                    taken[kv.Key] = n;
            }

            what = Farming.AnimalName(body.Definition?.Id.SubtypeName);
            eventName = FieldRules.HuntedEvent;
        }
        else if (m_forageKind == ForageKind.Gather && m_forage is MyForageableEntity bush && Pickable(bush))
        {
            var before = Contents(inventory);
            bush.Forage(character.EntityId);
            foreach (var kv in Contents(inventory))
            {
                before.TryGetValue(kv.Key, out var had);
                if (kv.Value > had)
                    taken[kv.Key] = kv.Value - had;
            }

            what = null;
            eventName = FieldRules.ForagedEvent;
        }
        else
        {
            return MyBehaviorTreeState.FAILURE;
        }

        m_forage = null;
        m_forageKind = ForageKind.None;
        if (taken.Count == 0)
            return MyBehaviorTreeState.FAILURE;
        foreach (var kv in taken.ToList())
        {
            int extra = Math.Min(Farming.ExtraForage(kv.Value, a.ForageMultiplier), CrewInventory.Fits(inventory, kv.Key));
            if (extra <= 0)
                continue;
            inventory.AddItems((MyFixedPoint)extra, MyObjectBuilderSerializer.CreateNewObject(kv.Key));
            taken[kv.Key] = kv.Value + extra;
        }

        string items = CrewInventory.Describe(taken);
        Common.Logger.Info($"Crew {a.CrewId}: {eventName} {what ?? string.Empty} {items}");
        ModLink.SendEvent(a.IdentityId, eventName, what ?? items);
        return MyBehaviorTreeState.SUCCESS;
    }
}
