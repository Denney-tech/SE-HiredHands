using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using VRage;
using VRage.Game;
using VRage.Game.AI;

namespace Shared.Crew;

/// <summary>
/// Where an engineer's components come from, the player's way: what it carries; otherwise it walks to a store of its
/// grid group that has what the block it works on needs (cargo, connector, an assembler's output) and takes, from
/// within reach, what its whole batch needs; otherwise it walks to an assembler and queues what the batch lacks, less
/// what the stores hold and the assemblers already have queued; otherwise it reports "out-of-parts" and moves on.
/// Nothing is ever conjured.
/// </summary>
public partial class HiredHandsCrewActions
{
    /// <summary>The block a store walk goes to (a source, a store or an assembler), or null.</summary>
    private MyTerminalBlock m_store;

    /// <summary>Whether the bot can weld the picked block with what it carries (a block that only needs straightening
    /// needs no parts).</summary>
    [MyBehaviorTreeAction("HH_HasParts", ReturnsRunning = false)]
    protected MyBehaviorTreeState HasParts()
    {
        var character = Bot?.HumanoidEntity;
        return m_repair != null && character != null && CanWeldWithWhatIHave(m_repair, character)
            ? MyBehaviorTreeState.SUCCESS
            : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Aims the walk at the nearest store that holds a component the picked block needs.</summary>
    [MyBehaviorTreeAction("HH_TargetPartsSource", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetPartsSource()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_repair == null || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;

        return AimAtStore(PartsSource(home, a.IdentityId, character));
    }

    /// <summary>Whether the bot stands within a player's reach of the block its store walk went to.</summary>
    [MyBehaviorTreeAction("HH_AtStore", ReturnsRunning = false)]
    protected MyBehaviorTreeState AtStore()
    {
        var character = Bot?.HumanoidEntity;
        if (m_store == null || m_store.MarkedForClose || character == null
            || !CrewInventory.InReach(character.GetHeadMatrix(true).Translation, m_store))
            return MyBehaviorTreeState.FAILURE;
        ArrivedAtGoal();
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Takes what the batch still needs from the store in reach, the block worked on first, as much as the bot
    /// can carry ("fetched").</summary>
    [MyBehaviorTreeAction("HH_TakeParts", ReturnsRunning = false)]
    protected MyBehaviorTreeState TakeParts()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_repair == null || AtStore() != MyBehaviorTreeState.SUCCESS)
            return MyBehaviorTreeState.FAILURE;

        var from = CrewInventory.InventoryOf(m_store);
        var to = character.GetInventory();
        if (CrewInventory.TakesDeposits(m_store))
        {
            // First put down what is neither kit nor wanted for the batch (scrap picked up on the way, leftovers).
            var dropped = new Dictionary<MyDefinitionId, int>();
            foreach (var kv in Junk(character))
                dropped[kv.Key] = CrewInventory.Move(to, from, kv.Key, kv.Value);
            if (dropped.Values.Sum() > 0)
                ModLink.SendEvent(a.IdentityId, "deposited", CrewInventory.Describe(dropped) + " in " + m_store.DisplayNameText);
        }

        var taken = new Dictionary<MyDefinitionId, int>();
        foreach (var kv in BatchNeeds(character))
        {
            int n = CrewInventory.Move(from, to, kv.Key, kv.Value);
            taken.TryGetValue(kv.Key, out var before);
            taken[kv.Key] = before + n;
        }

        if (taken.Values.Sum() == 0)
            return MyBehaviorTreeState.FAILURE;

        ModLink.SendEvent(a.IdentityId, "fetched", CrewInventory.Describe(taken) + " from " + m_store.DisplayNameText);
        m_store = null;
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Aims the walk at the nearest working assembler when something the block needs is neither in a store
    /// nor queued yet.</summary>
    [MyBehaviorTreeAction("HH_TargetAssembler", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetAssembler()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_repair == null || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        return AimAtStore(AssemblerToQueueAt(home, a.IdentityId, character));
    }

    /// <summary>Queues what is still missing at the assembler in reach ("queued").</summary>
    [MyBehaviorTreeAction("HH_QueueParts", ReturnsRunning = false)]
    protected MyBehaviorTreeState QueueParts()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_repair == null || m_store is not MyAssembler assembler
            || AtStore() != MyBehaviorTreeState.SUCCESS || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;

        var queued = new Dictionary<MyDefinitionId, int>();
        foreach (var kv in ToQueue(home, a.IdentityId, character))
        {
            var blueprint = MyDefinitionManager.Static.TryGetBlueprintDefinitionByResultId(kv.Key);
            int perRun = ResultAmount(blueprint, kv.Key);
            if (perRun <= 0)
                continue;
            int runs = (kv.Value + perRun - 1) / perRun;
            assembler.AddQueueItemRequest(blueprint, (MyFixedPoint)runs);
            queued[kv.Key] = runs * perRun;
        }

        m_store = null;
        if (queued.Count == 0)
            return MyBehaviorTreeState.FAILURE;
        ModLink.SendEvent(a.IdentityId, "queued", CrewInventory.Describe(queued) + " at " + assembler.DisplayNameText);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>
    /// Nothing to weld with, fetch or queue: puts the block, and every other block of the batch that can't be supplied
    /// either, on the waiting list (HiredHandsCrewActions.Waiting.cs), lets go of them so an engineer with parts can
    /// take them, and reports "out-of-parts" (what they lack) once, or "inventory-full" when a store has them but the
    /// bot has no room left to carry any. Always fails, so the tree moves on (the batch's
    /// next block, other work, else the post).
    /// </summary>
    [MyBehaviorTreeAction("HH_OutOfParts", ReturnsRunning = false)]
    protected MyBehaviorTreeState OutOfParts()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a != null && m_repair != null && character != null && MyEntities.GetEntityById(a.GridId) is MyCubeGrid home)
        {
            // Parts in hand, or a store or assembler that would help, means only a walk failed this tick (vanilla's
            // first GotoUntilArrival on a new navmesh can): try again next tick rather than report.
            if (CanWeldWithWhatIHave(m_repair, character) || PartsSource(home, a.IdentityId, character) != null
                || AssemblerToQueueAt(home, a.IdentityId, character) != null)
                return MyBehaviorTreeState.FAILURE;

            var sources = CrewInventory.Sources(home, a.IdentityId).ToList();
            var stuck = new List<MySlimBlock> { m_repair };
            stuck.AddRange(m_batch.Where(b => !CanWeldWithWhatIHave(b, character) && !HasSource(b, character, sources)));
            // The stores have the parts but the bot's own load (by volume or mass) leaves no room for them.
            if (StoredButNoRoom(m_repair, character, sources))
                ReportOnce(a, "inventory-full", Missing(stuck));
            else
                ReportOnce(a, "out-of-parts", Missing(stuck));
            foreach (var block in stuck)
            {
                WaitForParts(block);
                Reservations.Release(a.IdentityId, KeyOf(block));
                m_batch.Remove(block);
            }

            m_repair = null;
            m_helping = false;
        }

        return MyBehaviorTreeState.FAILURE;
    }

    /// <summary>What the batch still needs beyond what the bot carries, block by block in working order (an item can
    /// come up more than once).</summary>
    private List<KeyValuePair<MyDefinitionId, int>> BatchNeeds(MyCharacter character)
    {
        var result = new List<KeyValuePair<MyDefinitionId, int>>();
        var carried = new Dictionary<MyDefinitionId, int>();
        var inventory = character.GetInventory();
        var missing = new Dictionary<string, int>();
        foreach (var block in Work())
        {
            missing.Clear();
            MissingParts(block, missing);
            foreach (var kv in missing)
            {
                var id = new MyDefinitionId(typeof(MyObjectBuilder_Component), kv.Key);
                if (!carried.TryGetValue(id, out var left))
                    left = CrewInventory.Count(inventory, id);
                int fromCarried = System.Math.Min(left, kv.Value);
                carried[id] = left - fromCarried;
                if (kv.Value > fromCarried)
                    result.Add(new KeyValuePair<MyDefinitionId, int>(id, kv.Value - fromCarried));
            }
        }

        return result;
    }

    /// <summary>Whether a store holds a component the block still needs that the bot can take there: it has room, or
    /// the store takes deposits and the bot carries junk to put down first (<see cref="Junk"/>).</summary>
    private bool HasSource(MySlimBlock block, MyCharacter character, List<MyTerminalBlock> sources)
    {
        var needed = StillNeeded(block, character);
        bool junk = Junk(character).Count > 0;
        return sources.Any(s => CanTakeFrom(s, needed, character, junk));
    }

    /// <summary>Whether the bot can take one of <paramref name="needed"/> from the store.</summary>
    private static bool CanTakeFrom(MyTerminalBlock store, Dictionary<MyDefinitionId, int> needed, MyCharacter character, bool junk)
    {
        var inventory = character.GetInventory();
        var stock = CrewInventory.InventoryOf(store);
        bool canDrop = junk && CrewInventory.TakesDeposits(store);
        return needed.Any(kv => CrewInventory.Count(stock, kv.Key) > 0 && (canDrop || CrewInventory.Fits(inventory, kv.Key) > 0));
    }

    /// <summary>Whether a store holds a component the block needs, though the bot has no room for any.</summary>
    private bool StoredButNoRoom(MySlimBlock block, MyCharacter character, List<MyTerminalBlock> sources)
    {
        var needed = StillNeeded(block, character);
        return !HasSource(block, character, sources)
            && needed.Any(kv => sources.Any(s => CrewInventory.Count(CrewInventory.InventoryOf(s), kv.Key) > 0));
    }

    /// <summary>What the bot carries that is neither kit nor a component its batch still needs.</summary>
    private Dictionary<MyDefinitionId, int> Junk(MyCharacter character)
    {
        var wanted = new Dictionary<string, int>();
        var missing = new Dictionary<string, int>();
        foreach (var block in Work())
        {
            missing.Clear();
            MissingParts(block, missing);
            foreach (var kv in missing)
            {
                wanted.TryGetValue(kv.Key, out var n);
                wanted[kv.Key] = n + kv.Value;
            }
        }

        var result = new Dictionary<MyDefinitionId, int>();
        foreach (var kv in Surplus())
        {
            int keep = kv.Key.TypeId == typeof(MyObjectBuilder_Component) && wanted.TryGetValue(kv.Key.SubtypeName, out var w) ? w : 0;
            if (kv.Value > keep)
                result[kv.Key] = kv.Value - keep;
        }

        return result;
    }

    /// <summary>The nearest store holding a component the picked block still needs that the bot can take there
    /// (<see cref="CanTakeFrom"/>), or null.</summary>
    private MyTerminalBlock PartsSource(MyCubeGrid home, long identityId, MyCharacter character)
    {
        var needed = StillNeeded(m_repair, character);
        bool junk = Junk(character).Count > 0;
        return CrewInventory.Nearest(CrewInventory.Sources(home, identityId), character.PositionComp.GetPosition(),
            b => CanTakeFrom(b, needed, character, junk));
    }

    /// <summary>The nearest working assembler, when something is left to queue; otherwise null.</summary>
    private MyAssembler AssemblerToQueueAt(MyCubeGrid home, long identityId, MyCharacter character)
    {
        if (ToQueue(home, identityId, character).Count == 0)
            return null;
        return CrewInventory.Nearest(CrewInventory.Assemblers(home, identityId), character.PositionComp.GetPosition(), b => true);
    }

    private bool CanWeldWithWhatIHave(MySlimBlock block, MyCharacter character)
    {
        if (MySessionCreative)
            return true;
        if (IsProjected(block))
            return character.CanStartConstruction(block.BlockDefinition); // the welder places it with the first component
        if (block.IsFullIntegrity)
            return true;
        if (m_noProgressKey == KeyOf(block))
        {
            if ((float)character.GetInventory().CurrentVolume == m_noProgressVolume)
                return false; // welding it got nowhere, and the bot carries the same as then
            m_noProgressKey = null; // it fetched something: try again (welding then moves the parts into the block)
        }
        return block.CanContinueBuild(character.GetInventory());
    }

    /// <summary>The walk to a store's use spot, the same walk as to a post.</summary>
    private MyBehaviorTreeState AimAtStore(MyTerminalBlock block)
    {
        m_store = block;
        if (block == null || AstronautTargets.Problem != null)
            return MyBehaviorTreeState.FAILURE;
        var goal = AstronautTargets.UseSpot(this, block);
        AstronautTargets.SetTerminalBlock(this, block);
        SetGridRelativeNavTarget(goal, block.CubeGrid);
        RememberGoal(block.CubeGrid, block.Min, block.Max, block.Orientation.Up, goal);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>What the block still lacks beyond what the bot carries, per component.</summary>
    private static Dictionary<MyDefinitionId, int> StillNeeded(MySlimBlock block, MyCharacter character)
    {
        var result = new Dictionary<MyDefinitionId, int>();
        var missing = new Dictionary<string, int>();
        MissingParts(block, missing);
        var carried = character.GetInventory();
        foreach (var kv in missing)
        {
            var id = new MyDefinitionId(typeof(MyObjectBuilder_Component), kv.Key);
            int need = kv.Value - CrewInventory.Count(carried, id);
            if (need > 0)
                result[id] = need;
        }

        return result;
    }

    /// <summary>What still needs building for the batch: missing, less what the bot carries, the stores hold and the
    /// group's assemblers already have queued.</summary>
    private Dictionary<MyDefinitionId, int> ToQueue(MyCubeGrid home, long identityId, MyCharacter character)
    {
        var result = new Dictionary<MyDefinitionId, int>();
        var sources = CrewInventory.Sources(home, identityId).ToList();
        var assemblers = CrewInventory.Assemblers(home, identityId).ToList();
        var needs = new Dictionary<MyDefinitionId, int>();
        foreach (var kv in BatchNeeds(character))
        {
            needs.TryGetValue(kv.Key, out var n0);
            needs[kv.Key] = n0 + kv.Value;
        }

        foreach (var kv in needs)
        {
            int stock = sources.Sum(s => CrewInventory.Count(CrewInventory.InventoryOf(s), kv.Key));
            int queued = assemblers.Sum(q => Queued(q, kv.Key));
            int n = kv.Value - stock - queued;
            if (n > 0 && ResultAmount(MyDefinitionManager.Static.TryGetBlueprintDefinitionByResultId(kv.Key), kv.Key) > 0)
                result[kv.Key] = n;
        }

        return result;
    }

    /// <summary>How many of <paramref name="item"/> an assembler's queue will make.</summary>
    private static int Queued(MyAssembler assembler, MyDefinitionId item)
    {
        return assembler.Queue.Sum(q => (int)q.Amount * ResultAmount(q.Blueprint, item));
    }

    /// <summary>How many of <paramref name="item"/> one run of the blueprint makes (0: it makes none).</summary>
    private static int ResultAmount(MyBlueprintDefinitionBase blueprint, MyDefinitionId item)
    {
        if (blueprint == null)
            return 0;
        foreach (var result in blueprint.Results)
        {
            if (result.Id == item)
                return (int)result.Amount;
        }

        return 0;
    }
}
