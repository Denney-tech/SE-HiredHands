using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Game;
using Sandbox.Game.AI;
using Sandbox.Game.Entities;
using Sandbox.Game.World;
using Shared.Patches;
using Shared.Plugin;
using VRage.Game;
using VRage.Game.AI;

namespace Shared.Crew;

/// <summary>
/// Keeps what crew picked up when the game is about to remove them (user, 2026-11-26). A removed body's inventory is
/// lost and every deployment gets its spawn kit again, so only <b>surplus</b> is saved: anything beyond what the bot
/// had when the plugin first saw it, counted per item type, so a deposit never duplicates the refilled kit.
/// <list type="bullet">
/// <item>Pre-standby, once no player is within the redeploy cap (<see cref="BotRemoval.RedeployCap"/>), or with nobody
/// online unless KeepCrewWhenNobodyOnline: the tree walks the surplus to the nearest store with room
/// (HH_DepositDue, HH_TargetDeposit, HH_Deposit, "deposited").</item>
/// <item>No player within the removal range minus 50 m, or the game's removal pass itself
/// (<see cref="BotRemovalPatches"/>): what is left moves straight into the group's stores ("surplus-stored"), the one
/// item teleport the rules allow, for when the walk ran out of time.</item>
/// </list>
/// </summary>
public partial class HiredHandsCrewActions
{
    /// <summary>Inside the removal range by this much, surplus is moved without walking.</summary>
    private const int StoreNowInsideMeters = 50;

    /// <summary>What the bot spawned with (counted when the plugin first saw it with an assignment), or null.</summary>
    private Dictionary<MyDefinitionId, int> m_kit;

    private bool m_depositDue;

    /// <summary>Called by <see cref="CrewWatch"/>: counts the kit once, then decides whether surplus must go.</summary>
    internal void WatchSurplus()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || character.IsDead || character.MarkedForClose)
            return;
        if (m_kit == null)
        {
            m_kit = Contents(character.GetInventory());
            return;
        }

        int range = BotRemovalPatches.RangeMeters;
        double nearest = BotRemovalPatches.NearestPlayerDistance(character.PositionComp.GetPosition());
        if (double.IsPositiveInfinity(nearest))
        {
            // Nobody online: the next pass removes every bot, unless crew are kept. The pass stores what is left.
            m_depositDue = Common.Config?.KeepCrewWhenNobodyOnline != true;
            return;
        }

        m_depositDue = nearest > BotRemoval.RedeployCap(range);
        if (nearest > range - StoreNowInsideMeters)
            StoreSurplusNow();
    }

    /// <summary>The removal pass is about to take this bot: store its surplus first.</summary>
    internal static void StoreSurplusBeforeRemoval(MyPlayer.PlayerId playerId)
    {
        var bot = MyAIComponent.Static?.Bots?.TryGetBot<MyAgentBot>(playerId.SerialId);
        (bot?.BotActions as HiredHandsCrewActions)?.StoreSurplusNow();
    }

    /// <summary>Whether the bot should walk its surplus to a store now.</summary>
    [MyBehaviorTreeAction("HH_DepositDue", ReturnsRunning = false)]
    protected MyBehaviorTreeState DepositDue()
    {
        return m_depositDue && Surplus().Count > 0 ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Aims the walk at the nearest store with room for some of the surplus.</summary>
    [MyBehaviorTreeAction("HH_TargetDeposit", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetDeposit()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        var surplus = Surplus();
        var store = CrewInventory.Nearest(CrewInventory.Stores(home, a.IdentityId), character.PositionComp.GetPosition(),
            b => surplus.Any(kv => CrewInventory.Fits(CrewInventory.InventoryOf(b), kv.Key) > 0));
        return AimAtStore(store);
    }

    /// <summary>Puts the surplus into the store in reach ("deposited").</summary>
    [MyBehaviorTreeAction("HH_Deposit", ReturnsRunning = false)]
    protected MyBehaviorTreeState Deposit()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || AtStore() != MyBehaviorTreeState.SUCCESS)
            return MyBehaviorTreeState.FAILURE;

        var to = CrewInventory.InventoryOf(m_store);
        var moved = new Dictionary<MyDefinitionId, int>();
        foreach (var kv in Surplus())
            moved[kv.Key] = CrewInventory.Move(character.GetInventory(), to, kv.Key, kv.Value);
        if (moved.Values.Sum() == 0)
            return MyBehaviorTreeState.FAILURE;

        ModLink.SendEvent(a.IdentityId, "deposited", CrewInventory.Describe(moved) + " in " + m_store.DisplayNameText);
        m_store = null;
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Moves the surplus into the group's stores, nearest first, without walking ("surplus-stored").</summary>
    private void StoreSurplusNow()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_kit == null || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return;
        var surplus = Surplus();
        if (surplus.Count == 0)
            return;

        var from = character.GetInventory();
        var position = character.PositionComp.GetPosition();
        var stores = CrewInventory.Stores(home, a.IdentityId)
            .OrderBy(b => VRageMath.Vector3D.DistanceSquared(b.PositionComp.WorldAABB.Center, position)).ToList();
        var moved = new Dictionary<MyDefinitionId, int>();
        foreach (var kv in surplus)
        {
            int left = kv.Value;
            foreach (var store in stores)
            {
                if (left <= 0)
                    break;
                left -= CrewInventory.Move(from, CrewInventory.InventoryOf(store), kv.Key, left);
            }

            moved[kv.Key] = kv.Value - left;
        }

        if (moved.Values.Sum() > 0)
            ModLink.SendEvent(a.IdentityId, "surplus-stored", CrewInventory.Describe(moved));
    }

    /// <summary>What the bot carries beyond its kit, per item type. Hand tools and weapons are never surplus: a crew
    /// member keeps every one it carries, even one handed over after the kit was counted (a scenario's stand-in, or a
    /// body whose loadout lands a moment after the plugin first sees it), so an engineer never puts down its welder.</summary>
    private Dictionary<MyDefinitionId, int> Surplus()
    {
        var result = new Dictionary<MyDefinitionId, int>();
        var character = Bot?.HumanoidEntity;
        if (m_kit == null || character == null)
            return result;
        foreach (var kv in Contents(character.GetInventory()))
        {
            if (kv.Key.TypeId == typeof(MyObjectBuilder_PhysicalGunObject))
                continue;
            m_kit.TryGetValue(kv.Key, out var kit);
            if (kv.Value > kit)
                result[kv.Key] = kv.Value - kit;
        }

        return result;
    }

    private static Dictionary<MyDefinitionId, int> Contents(MyInventory inventory)
    {
        var result = new Dictionary<MyDefinitionId, int>();
        if (inventory == null)
            return result;
        foreach (var item in inventory.GetItems())
        {
            var id = item.Content.GetId();
            result.TryGetValue(id, out var n);
            result[id] = n + (int)item.Amount;
        }

        return result;
    }
}
