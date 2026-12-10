using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Blocks;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.Weapons;
using Sandbox.Game.World;
using VRage;
using VRage.Game;
using VRage.Game.AI;
using VRage.Game.Entity;
using VRage.Game.ModAPI;
using VRage.Utils;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// The quartermaster (user, 2026-11-26), the player's way. It stocks weapons, reactors and O2/H2 generators that the
/// conveyor doesn't keep stocked (<see cref="SupplyRules"/>, <see cref="SupplyWatch"/>), and people of its faction
/// within 25 m of its grid group: magazines for every gun they carry, and for players medkits, energy kits and food
/// when low or asked for (<c>/hh supply</c>); medics get their tier's medkits, and crew whatever a low need calls for that
/// they don't carry (Phase 11: food, bottles, kits; <see cref="AddCrewKit"/>). A trip serves up to 1, 2 or 4 jobs by
/// tier, weapons first, then people, reactors, generators, nearest first within each, as far as its inventory holds.
/// It takes what the trip needs from the group's stores, walks it to each block (into it from within a player's
/// reach) or person (into their inventory from within 2 m). Its own kit is never given away. With nothing in store it queues the items at an assembler
/// that builds them, else it reports "out-of-supplies". Quartermasters hold different jobs.
/// </summary>
public partial class HiredHandsCrewActions
{
    /// <summary>The group is scanned for low blocks and people at most this often while there is no trip.</summary>
    private const double SupplyScanSeconds = 2;

    /// <summary>A job nothing could be found for is left alone this long.</summary>
    private const double SupplyWaitSeconds = 30;

    private static readonly MyStringHash HealthStat = MyStringHash.GetOrCompute("Health");

    private static readonly MyStringHash EnergyStat = MyStringHash.GetOrCompute("BatteryCharge");

    private static readonly MyStringHash FoodStat = MyStringHash.GetOrCompute("Food");

    /// <summary>This trip's jobs, in priority and walking order, each reserved.</summary>
    private readonly List<SupplyJob> m_trip = new();

    /// <summary>The job being delivered now (one whose items the bot carries).</summary>
    private SupplyJob m_supplying;

    private readonly Dictionary<string, double> m_supplyWaitUntil = new();

    private double m_nextSupplyScan;

    /// <summary>
    /// Keeps or plans this trip's jobs: blocks that need supply (<see cref="SupplyWatch"/>) and people who need
    /// something, that no other quartermaster holds and that aren't waiting. Fails when there is nothing to supply.
    /// </summary>
    [MyBehaviorTreeAction("HH_PickSupply", ReturnsRunning = false)]
    protected MyBehaviorTreeState PickSupply()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;

        double now = Now;
        var sources = CrewInventory.Sources(home, a.IdentityId).ToList();
        for (int i = m_trip.Count - 1; i >= 0; i--)
        {
            var job = m_trip[i];
            if (!StillWanted(job, home, a, sources, now) || !Reservations.TryReserve(a.IdentityId, job.Key, now))
                DropSupplyJob(a.IdentityId, i);
        }

        if (m_trip.Count == 0 && now >= m_nextSupplyScan)
        {
            m_nextSupplyScan = now + SupplyScanSeconds;
            PlanTrip(home, a, character, sources, now);
        }

        return m_trip.Count > 0 ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Whether the bot carries something for a job of the trip; that job is delivered next.</summary>
    [MyBehaviorTreeAction("HH_HasSupply", ReturnsRunning = false)]
    protected MyBehaviorTreeState HasSupply()
    {
        var inventory = Bot?.HumanoidEntity?.GetInventory();
        m_supplying = inventory == null ? null : m_trip.FirstOrDefault(j => j.Items.Any(kv => Spare(inventory, kv.Key) > 0));
        return m_supplying != null ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Aims the walk at the job being delivered: a block's use spot, as for a store, or where the person stands
    /// (aimed again every tick, so the walk follows them).</summary>
    [MyBehaviorTreeAction("HH_TargetSupplied", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetSupplied()
    {
        var job = m_supplying;
        if (job == null)
            return MyBehaviorTreeState.FAILURE;
        if (job.Block != null)
            return AimAtStore(job.Block);

        m_store = null;
        var a = Assignment;
        if (a == null || AstronautTargets.Problem != null || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        AimAtCharacter(home, job.Person);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Whether the bot can hand over: within a player's reach of the block, or 2 m of the person.</summary>
    [MyBehaviorTreeAction("HH_AtSupplied", ReturnsRunning = false)]
    protected MyBehaviorTreeState AtSupplied()
    {
        var job = m_supplying;
        var character = Bot?.HumanoidEntity;
        if (job == null || character == null)
            return MyBehaviorTreeState.FAILURE;
        if (job.Block != null)
            return m_store == job.Block ? AtStore() : MyBehaviorTreeState.FAILURE;
        if (job.Person.MarkedForClose || Vector3D.Distance(character.PositionComp.GetPosition(), job.Person.PositionComp.GetPosition()) > SupplyRules.HandOverMeters)
            return MyBehaviorTreeState.FAILURE;
        ArrivedAtGoal();
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Puts what the job takes into the block or the person's inventory ("supplied"); a job with nothing
    /// left to give is done.</summary>
    [MyBehaviorTreeAction("HH_Supply", ReturnsRunning = false)]
    protected MyBehaviorTreeState Supply()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var job = m_supplying;
        if (a == null || character == null || job == null || AtSupplied() != MyBehaviorTreeState.SUCCESS
            || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;

        var to = job.Block != null ? job.Block.GetInventory(0) : job.Person.GetInventory();
        var given = new Dictionary<MyDefinitionId, int>();
        foreach (var kv in job.Items)
        {
            var from = character.GetInventory();
            int n = CrewInventory.Move(from, to, kv.Key, System.Math.Min(kv.Value, Spare(from, kv.Key)));
            if (n > 0)
                given[kv.Key] = n;
        }

        m_store = null;
        m_supplying = null;
        if (given.Count > 0)
            ModLink.SendEvent(a.IdentityId, "supplied", CrewInventory.Describe(given) + " to " + job.Name);
        int index = m_trip.IndexOf(job);
        if (index >= 0 && (given.Count == 0 || !StillWanted(job, home, a, CrewInventory.Sources(home, a.IdentityId).ToList(), Now)))
        {
            if (job.Block != null)
                CrewRegistry.SupplyWatch.Forget(job.Block.EntityId);
            else
                CrewRegistry.SupplyRequests.Served(job.PersonId); // nothing left to bring them
            DropSupplyJob(a.IdentityId, index);
        }

        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Aims the walk at the nearest store holding something the trip still needs that the bot has room for.</summary>
    [MyBehaviorTreeAction("HH_TargetSupplySource", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetSupplySource()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_trip.Count == 0 || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        return AimAtStore(SupplySource(home, a.IdentityId, character));
    }

    /// <summary>Takes what the trip still needs from the store in reach, its first job first ("fetched").</summary>
    [MyBehaviorTreeAction("HH_TakeSupply", ReturnsRunning = false)]
    protected MyBehaviorTreeState TakeSupply()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_trip.Count == 0 || AtStore() != MyBehaviorTreeState.SUCCESS)
            return MyBehaviorTreeState.FAILURE;

        var from = CrewInventory.InventoryOf(m_store);
        var to = character.GetInventory();
        var taken = new Dictionary<MyDefinitionId, int>();
        foreach (var kv in TripNeeds(character))
        {
            int n = CrewInventory.Move(from, to, kv.Key, kv.Value);
            taken.TryGetValue(kv.Key, out var before);
            if (n > 0)
                taken[kv.Key] = before + n;
        }

        if (taken.Count == 0)
            return MyBehaviorTreeState.FAILURE;
        ModLink.SendEvent(a.IdentityId, "fetched", CrewInventory.Describe(taken) + " from " + m_store.DisplayNameText);
        m_store = null;
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Aims the walk at the nearest working assembler that builds something the trip lacks and no store
    /// holds or assembler has queued.</summary>
    [MyBehaviorTreeAction("HH_TargetSupplyAssembler", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetSupplyAssembler()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_trip.Count == 0 || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        return AimAtStore(SupplyAssembler(home, a.IdentityId, character));
    }

    /// <summary>Queues what the trip lacks at the assembler in reach, what it builds ("queued").</summary>
    [MyBehaviorTreeAction("HH_QueueSupply", ReturnsRunning = false)]
    protected MyBehaviorTreeState QueueSupply()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_store is not MyAssembler assembler || AtStore() != MyBehaviorTreeState.SUCCESS
            || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;

        var queued = new Dictionary<MyDefinitionId, int>();
        foreach (var kv in SupplyToQueue(home, a.IdentityId, character))
        {
            var blueprint = MyDefinitionManager.Static.TryGetBlueprintDefinitionByResultId(kv.Key);
            int perRun = ResultAmount(blueprint, kv.Key);
            if (perRun <= 0 || !Builds(assembler, blueprint))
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
    /// Nothing to deliver, fetch or queue: reports "out-of-supplies" (what the trip lacks) once, or "inventory-full"
    /// when a store has it but the bot has no room, leaves those jobs alone for 30 s and lets go of them. Always fails.
    /// </summary>
    [MyBehaviorTreeAction("HH_OutOfSupply", ReturnsRunning = false)]
    protected MyBehaviorTreeState OutOfSupply()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_trip.Count == 0 || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        // Something in hand, or a store or assembler that would help, means only a walk failed this tick.
        if (HasSupply() == MyBehaviorTreeState.SUCCESS || SupplySource(home, a.IdentityId, character) != null
            || SupplyAssembler(home, a.IdentityId, character) != null)
            return MyBehaviorTreeState.FAILURE;

        var needs = TripNeeds(character).GroupBy(kv => kv.Key).ToDictionary(g => g.Key, g => g.Sum(kv => kv.Value));
        var sources = CrewInventory.Sources(home, a.IdentityId).ToList();
        bool stored = needs.Keys.Any(id => sources.Any(s => CrewInventory.Count(CrewInventory.InventoryOf(s), id) > 0));
        ReportOnce(a, stored ? "inventory-full" : "out-of-supplies", CrewInventory.Describe(needs));
        double until = Now + SupplyWaitSeconds;
        for (int i = m_trip.Count - 1; i >= 0; i--)
        {
            m_supplyWaitUntil[m_trip[i].Key] = until;
            DropSupplyJob(a.IdentityId, i);
        }

        return MyBehaviorTreeState.FAILURE;
    }

    private void DropSupplyJob(long owner, int index)
    {
        var job = m_trip[index];
        Reservations.Release(owner, job.Key);
        m_trip.RemoveAt(index);
        if (m_supplying == job)
            m_supplying = null;
    }

    /// <summary>Picks the trip: jobs by priority, then distance, as many as the tier serves and the bot can carry the
    /// items for (what it already carries counts).</summary>
    private void PlanTrip(MyCubeGrid home, Assignment a, MyCharacter character, List<MyTerminalBlock> sources, double now)
    {
        var from = character.PositionComp.GetPosition();
        var candidates = new List<(SupplyJob Job, double Distance)>();
        // A chef hands out meals only, and only when no quartermaster is on duty there (RoleDuties, Phase 12).
        if (!RoleDuties.Main(a.Role, Duty.SupplyPeople) && !RoleDuties.Takes(a.Role, Duty.SupplyPeople, QuartermasterOnDuty(a, home)))
            return;
        foreach (var block in RoleDuties.Main(a.Role, Duty.SupplyPeople) ? SupplyBlocks(home, a.IdentityId) : Enumerable.Empty<MyTerminalBlock>())
        {
            if (!NearLeader(a, block.PositionComp.WorldAABB.Center) || !TryBlockJob(block, out var job, out bool low, out bool conveyor))
                continue;
            if (!CrewRegistry.SupplyWatch.Needs(block.EntityId, low && job.Items.Count > 0, conveyor, now) || !Free(job, a.IdentityId, now))
                continue;
            candidates.Add((job, Vector3D.DistanceSquared(from, block.PositionComp.WorldAABB.Center)));
        }

        foreach (var person in a.InSquad ? SquadPeople(a, home) : People(home, a.IdentityId))
        {
            if (PersonJob(a, person.Character, person.IdentityId, sources, character.GetInventory(), now, out var job) && Free(job, a.IdentityId, now))
                candidates.Add((job, Vector3D.DistanceSquared(from, person.Character.PositionComp.GetPosition())));
        }

        var inventory = character.GetInventory();
        double freeVolume = (double)(inventory.MaxVolume - inventory.CurrentVolume);
        double freeMass = (double)(inventory.MaxMass - inventory.CurrentMass);
        var carried = new Dictionary<MyDefinitionId, int>();
        int jobs = SupplyRules.JobsPerTrip(a);
        foreach (var c in candidates.OrderBy(c => c.Job.Kind).ThenBy(c => c.Distance))
        {
            if (m_trip.Count >= jobs)
                break;
            int load = 0;
            double volume = 0, mass = 0;
            foreach (var kv in c.Job.Items)
            {
                var item = MyDefinitionManager.Static.GetPhysicalItemDefinition(kv.Key);
                if (item == null)
                    continue;
                if (!carried.TryGetValue(kv.Key, out var have))
                    have = Spare(inventory, kv.Key);
                int fromCarried = System.Math.Min(have, kv.Value);
                carried[kv.Key] = have - fromCarried;
                int fits = (int)System.Math.Min(item.Volume > 0 ? (freeVolume - volume) / item.Volume : int.MaxValue,
                    item.Mass > 0 ? (freeMass - mass) / item.Mass : int.MaxValue);
                int fetch = System.Math.Min(kv.Value - fromCarried, System.Math.Max(0, fits));
                volume += fetch * item.Volume;
                mass += fetch * item.Mass;
                load += fromCarried + fetch;
            }

            if (load <= 0 && m_trip.Count > 0)
                continue; // no room for it on this trip
            freeVolume -= volume;
            freeMass -= mass;
            Reservations.TryReserve(a.IdentityId, c.Job.Key, now);
            m_trip.Add(c.Job);
        }

        m_supplying = null;
    }

    /// <summary>How many of an item the quartermaster carries beyond its own kit: only that is for others.</summary>
    private int Spare(MyInventory inventory, MyDefinitionId item)
    {
        int kit = 0;
        m_kit?.TryGetValue(item, out kit);
        return System.Math.Max(0, CrewInventory.Count(inventory, item) - kit);
    }

    private bool Free(SupplyJob job, long owner, double now)
    {
        return !(m_supplyWaitUntil.TryGetValue(job.Key, out var until) && now < until) && !Reservations.IsHeldByOther(owner, job.Key, now);
    }

    /// <summary>Whether a trip job is still worth doing, with its items brought up to date.</summary>
    private bool StillWanted(SupplyJob job, MyCubeGrid home, Assignment a, List<MyTerminalBlock> sources, double now)
    {
        SupplyJob current;
        if (job.Block != null)
        {
            var block = job.Block;
            if (block.MarkedForClose || !block.IsFunctional || !block.HasPlayerAccess(a.IdentityId)
                || !MyCubeGridGroups.Static.Mechanical.HasSameGroup(home, block.CubeGrid) || !NearLeader(a, block.PositionComp.WorldAABB.Center)
                || !TryBlockJob(block, out current, out _, out _))
                return false;
        }
        else if (!(a.InSquad ? SquadPeople(a, home) : People(home, a.IdentityId)).Any(p => p.IdentityId == job.PersonId)
            || !PersonJob(a, job.Person, job.PersonId, sources, Bot?.HumanoidEntity?.GetInventory(), now, out current))
            return false;

        if (current.Items.Count == 0)
            return false;
        job.Items = current.Items;
        return true;
    }

    /// <summary>The group's blocks a quartermaster may supply: working weapons, reactors and generators it may open.</summary>
    private static IEnumerable<MyTerminalBlock> SupplyBlocks(MyCubeGrid home, long identityId)
    {
        foreach (var grid in MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home))
        {
            if (grid.MarkedForClose || grid.Projector != null)
                continue;
            foreach (var fat in grid.GetFatBlocks())
            {
                if (fat is MyFunctionalBlock block && (block is MyUserControllableGun || block is MyReactor || block is MyGasGenerator)
                    && block.Enabled && block.IsFunctional && block.HasInventory && block.HasPlayerAccess(identityId))
                    yield return block;
            }
        }
    }

    /// <summary>
    /// What a block would take now (<see cref="SupplyRules"/>): the item and how many, whether it is low, and whether it
    /// uses the conveyor. False for blocks a quartermaster doesn't supply.
    /// </summary>
    private static bool TryBlockJob(MyTerminalBlock block, out SupplyJob job, out bool low, out bool usesConveyor)
    {
        job = null;
        low = false;
        usesConveyor = block is VRage.Game.ModAPI.Ingame.IMyInventoryOwner owner && owner.UseConveyorSystem;
        var inventory = block.GetInventory(0);
        if (inventory == null)
            return false;
        double current = (double)inventory.CurrentVolume;
        double max = (double)inventory.MaxVolume;
        double fill = max > 0 ? current / max : 1;
        SupplyKind kind;
        MyDefinitionId item;
        int units;

        if (block is MyUserControllableGun && block is IMyGunObject<MyGunBase> gun && gun.GunBase != null && gun.GunBase.HasAmmoMagazines
            && block.BlockDefinition is MyWeaponBlockDefinition weapon)
        {
            kind = SupplyKind.Weapon;
            item = gun.GunBase.AmmoMagazineIdToPull;
            double target = weapon is MyLargeTurretBaseDefinition turret ? turret.InventoryFillFactorMax : 1.0;
            low = SupplyRules.IsLow(fill, weapon.InventoryFillFactorMin);
            units = SupplyRules.UnitsToFill(current, max, target, VolumeOf(item));
        }
        else if (block is MyReactor && block.BlockDefinition is MyReactorDefinition reactor && reactor.FuelInfos != null && reactor.FuelInfos.Length > 0)
        {
            var fuel = reactor.FuelInfos[0];
            double perMinute = fuel.ConsumptionPerSecond_Items * 60;
            double amount = (double)inventory.GetItemAmount(fuel.FuelId);
            kind = SupplyKind.Reactor;
            item = fuel.FuelId;
            low = SupplyRules.ReactorLow(amount, perMinute);
            units = SupplyRules.ReactorUnits(amount, perMinute);
        }
        else if (block is MyGasGenerator && block.BlockDefinition is MyOxygenGeneratorDefinition generator)
        {
            kind = SupplyKind.Generator;
            item = GeneratorFuel(generator);
            low = SupplyRules.IsLow(fill, generator.InventoryFillFactorMin);
            units = SupplyRules.UnitsToFill(current, max, generator.InventoryFillFactorMax, VolumeOf(item));
        }
        else
            return false;

        job = new SupplyJob { Block = block, Kind = kind, Key = "supply:" + block.EntityId, Name = block.DisplayNameText };
        if (units > 0)
            job.Items.Add(new KeyValuePair<MyDefinitionId, int>(item, units));
        return true;
    }

    /// <summary>A person's job for this helper: a quartermaster's whole job, a chef's meals only
    /// (<see cref="RoleDuties.SuppliesOnly"/>). What the helper carries counts as on offer, so a job stays wanted after
    /// it has fetched the store's last items.</summary>
    private static bool PersonJob(Assignment a, MyCharacter person, long identityId, List<MyTerminalBlock> sources, MyInventory helper, double now, out SupplyJob job)
    {
        if (!TryPersonJob(person, identityId, sources, helper, now, out job))
            return false;
        job.Items.RemoveAll(kv => !Hands(a.Role, kv.Key));
        return job.Items.Count > 0;
    }

    /// <summary>Whether a helper of <paramref name="role"/> hands out the item.</summary>
    private static bool Hands(CrewRole role, MyDefinitionId item)
    {
        foreach (var kind in Provisions.All)
        {
            if (IsKitItem(kind, item))
                return RoleDuties.SuppliesOnly(role, kind);
        }

        return RoleDuties.Main(role, Duty.SupplyPeople);
    }

    /// <summary>Whether a quartermaster is on duty where this helper works: in its squad or escort, or posted on its
    /// grid group.</summary>
    private static bool QuartermasterOnDuty(Assignment a, MyCubeGrid home)
    {
        var group = new HashSet<long>(MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home).Select(g => g.EntityId));
        return CrewRegistry.All.Any(x => x.Role == CrewRole.Quartermaster && x.IdentityId != a.IdentityId
            && (string.IsNullOrEmpty(x.Activity) || x.Activity == Routine.Duty)
            && (a.InGroup ? x.InGroup && x.GroupLeaderIdentityId == a.GroupLeaderIdentityId : !x.InGroup && group.Contains(x.GridId)));
    }

    /// <summary>
    /// What a person of the faction would take now: magazines for every gun they carry; for a player, kits and food
    /// for what is low or asked for; for a medic, its tier's medkits. False when they need nothing.
    /// </summary>
    private static bool TryPersonJob(MyCharacter person, long identityId, List<MyTerminalBlock> sources, MyInventory helper, double now, out SupplyJob job)
    {
        job = new SupplyJob
        {
            Person = person, PersonId = identityId, Kind = SupplyKind.Person, Key = "supply-person:" + identityId,
            Name = MySession.Static.Players.TryGetIdentity(identityId)?.DisplayName ?? person.DisplayName,
        };
        var inventory = person.GetInventory();
        if (inventory == null)
            return false;
        bool asked = CrewRegistry.SupplyRequests.IsAsked(identityId, now);
        var crew = CrewRegistry.Get(identityId);

        var handled = new HashSet<MyDefinitionId>();
        foreach (var gunId in inventory.GetItems().Select(i => i.Content.GetId()).Where(id => id.TypeId == typeof(MyObjectBuilder_PhysicalGunObject)).Distinct().ToList())
        {
            if (MyDefinitionManager.Static.GetPhysicalItemDefinition(gunId) is not MyWeaponItemDefinition gunItem
                || !MyDefinitionManager.Static.TryGetWeaponDefinition(gunItem.WeaponDefinitionId, out var weapon) || !weapon.HasAmmoMagazines())
                continue;
            var magazines = weapon.AmmoMagazinesId;
            if (!handled.Add(magazines[0]))
                continue; // another gun takes the same magazines
            int have = magazines.Sum(m => CrewInventory.Count(inventory, m));
            int n = SupplyRules.Magazines(have, asked);
            if (n > 0)
                job.Items.Add(new KeyValuePair<MyDefinitionId, int>(PickMagazine(magazines, inventory, sources), n));
        }

        if (crew == null)
        {
            // A player, or another crew mod's allied bot: what its stats and suit actually use.
            var stats = person.StatComp;
            AddKits(job, inventory, Offered(sources, helper), KitItem.Medkit, stats != null && stats.HealthRatio < SupplyRules.HealthLow, asked);
            if (!Traits(person).UnlimitedEnergy)
                AddKits(job, inventory, Offered(sources, helper), KitItem.Powerkit, person.SuitEnergyLevel < SupplyRules.EnergyLow, asked);
            if (stats != null && stats.TryGetStat(FoodStat, out var food) && food.MaxValue > 0)
                AddKits(job, inventory, Offered(sources, helper), KitItem.Meal, food.Value / food.MaxValue < SupplyRules.FoodLow, asked);
        }
        else if (crew != null)
        {
            if (crew.Role == CrewRole.Medic)
            {
                int n = SupplyRules.MedicTopUp(crew, KitCount(inventory, KitItem.Medkit));
                var medkit = Offered(sources, helper).Where(id => IsKitItem(KitItem.Medkit, id))
                    .OrderByDescending(id => Consumables.Gain(EffectOf(id), Need.Health)).Cast<MyDefinitionId?>().FirstOrDefault() ?? KitItems.Id(KitItem.Medkit);
                if (n > 0 && medkit.HasValue)
                    job.Items.Add(new KeyValuePair<MyDefinitionId, int>(medkit.Value, n));
            }

            // Crew too (Phase 11): what a low need calls for and it doesn't carry, a kit's worth.
            AddCrewKit(crew, person, Offered(sources, helper), job.Items);
        }

        return job.Items.Count > 0;
    }

    /// <summary>The items on offer for a person's job: what the stores hold and what the helper carries.</summary>
    private static List<MyDefinitionId> Offered(List<MyTerminalBlock> sources, MyInventory helper)
    {
        var ids = sources.SelectMany(s => CrewInventory.InventoryOf(s).GetItems()).Select(i => i.Content.GetId());
        if (helper != null)
            ids = ids.Concat(helper.GetItems().Select(i => i.Content.GetId()));
        return ids.Distinct().ToList();
    }

    /// <summary>Adds kits of one kind (<see cref="KitItems"/>): the one on offer (<see cref="Offered"/>) that does most
    /// for its need, else the kind's usual item (to queue or report; none for meals).</summary>
    private static void AddKits(SupplyJob job, MyInventory inventory, List<MyDefinitionId> offered, KitItem kind, bool low, bool asked)
    {
        // Meals counted for a person's food are what fills the Food stat (a mod's water-only drink isn't food).
        int have = kind == KitItem.Meal
            ? inventory.GetItems().Where(i => IsKitItem(kind, i.Content.GetId()) && EffectOf(i.Content.GetId()).Food > 0).Sum(i => (int)i.Amount)
            : KitCount(inventory, kind);
        int n = SupplyRules.Kits(low, asked, have);
        if (n <= 0)
            return;
        MyDefinitionId? best = null;
        double bestEffect = 0;
        foreach (var id in offered.Where(id => IsKitItem(kind, id)))
        {
            double effect = Consumables.Gain(EffectOf(id), Provisions.For(kind));
            if (effect > bestEffect)
            {
                best = id;
                bestEffect = effect;
            }
        }

        var chosen = best ?? (kind == KitItem.Meal ? null : KitItems.Id(kind));
        if (chosen.HasValue)
            job.Items.Add(new KeyValuePair<MyDefinitionId, int>(chosen.Value, n));
    }

    /// <summary>The magazine to bring for a gun: the kind they carry most of, else one a store holds, else its first.</summary>
    private static MyDefinitionId PickMagazine(MyDefinitionId[] magazines, MyInventory inventory, List<MyTerminalBlock> sources)
    {
        var carried = magazines.OrderByDescending(m => CrewInventory.Count(inventory, m)).First();
        if (CrewInventory.Count(inventory, carried) > 0)
            return carried;
        foreach (var m in magazines)
        {
            if (sources.Any(s => CrewInventory.Count(CrewInventory.InventoryOf(s), m) > 0))
                return m;
        }

        return magazines[0];
    }

    /// <summary>
    /// The quartermaster's faction members, crew and players, standing within 25 m of its grid group's bounds, alive and
    /// not seated (no one hands a seated pilot a magazine); lying in a bed or cryopod is fine (a starving crew member
    /// rests there until food comes, user 2026-12-03).
    /// </summary>
    private static IEnumerable<(MyCharacter Character, long IdentityId)> People(MyCubeGrid home, long identityId)
    {
        if (MySession.Static.Factions.GetPlayerFaction(identityId) is not MyFaction faction)
            yield break;
        var box = BoundingBoxD.CreateInvalid();
        foreach (var grid in MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home))
            box.Include(grid.PositionComp.WorldAABB);
        box = box.GetInflated(SupplyRules.PersonRangeMeters);
        var seen = new HashSet<long>();
        foreach (long member in faction.Members.Keys.ToList())
        {
            if (member == identityId || MySession.Static.Players.TryGetIdentity(member)?.Character is not MyCharacter character
                || character.IsDead || character.MarkedForClose || (character.Parent != null && character.Parent is not MyCryoChamber)
                || box.Contains(character.PositionComp.GetPosition()) == ContainmentType.Disjoint)
                continue;
            seen.Add(member);
            yield return (character, member); // another mod's bot in our faction (Living Crews can) is a crewmate too
        }

        // Other crew mods' bots in a faction friendly to ours (mod compatibility, user 2026-12-09).
        var center = box.Center;
        foreach (var other in OtherCrews.AlliedNear(center, box.HalfExtents.Length(), identityId))
        {
            if (seen.Add(other.IdentityId) && (other.Character.Parent == null || other.Character.Parent is MyCryoChamber)
                && box.Contains(other.Character.PositionComp.GetPosition()) != ContainmentType.Disjoint)
                yield return (other.Character, other.IdentityId);
        }
    }

    /// <summary>The ore a generator turns into gas (its input constraint's first ore; vanilla: ice).</summary>
    private static MyDefinitionId GeneratorFuel(MyOxygenGeneratorDefinition generator)
    {
        var constraint = generator.InputInventoryConstraint;
        if (constraint != null)
        {
            foreach (var id in constraint.ConstrainedIds)
            {
                if (id.TypeId == typeof(MyObjectBuilder_Ore))
                    return id;
            }
        }

        return new MyDefinitionId(typeof(MyObjectBuilder_Ore), "Ice");
    }

    private static double VolumeOf(MyDefinitionId item)
    {
        return MyDefinitionManager.Static.GetPhysicalItemDefinition(item)?.Volume ?? 0;
    }

    /// <summary>What the trip still needs beyond what the bot carries, job by job (an item can come up more than once).</summary>
    private List<KeyValuePair<MyDefinitionId, int>> TripNeeds(MyCharacter character)
    {
        var result = new List<KeyValuePair<MyDefinitionId, int>>();
        var carried = new Dictionary<MyDefinitionId, int>();
        var inventory = character.GetInventory();
        foreach (var kv in m_trip.SelectMany(j => j.Items))
        {
            if (!carried.TryGetValue(kv.Key, out var left))
                left = Spare(inventory, kv.Key);
            int fromCarried = System.Math.Min(left, kv.Value);
            carried[kv.Key] = left - fromCarried;
            if (kv.Value > fromCarried)
                result.Add(new KeyValuePair<MyDefinitionId, int>(kv.Key, kv.Value - fromCarried));
        }

        return result;
    }

    /// <summary>The nearest store holding something the trip still needs that the bot has room for, or null.</summary>
    private MyTerminalBlock SupplySource(MyCubeGrid home, long identityId, MyCharacter character)
    {
        var needed = TripNeeds(character).Select(kv => kv.Key).Distinct().ToList();
        var inventory = character.GetInventory();
        return CrewInventory.Nearest(CrewInventory.Sources(home, identityId), character.PositionComp.GetPosition(),
            s => needed.Any(id => CrewInventory.Count(CrewInventory.InventoryOf(s), id) > 0 && CrewInventory.Fits(inventory, id) > 0));
    }

    /// <summary>The nearest working assembler that builds something left to queue, or null.</summary>
    private MyAssembler SupplyAssembler(MyCubeGrid home, long identityId, MyCharacter character)
    {
        var toQueue = SupplyToQueue(home, identityId, character);
        if (toQueue.Count == 0)
            return null;
        var blueprints = toQueue.Keys.Select(id => MyDefinitionManager.Static.TryGetBlueprintDefinitionByResultId(id)).ToList();
        return CrewInventory.Nearest(CrewInventory.Assemblers(home, identityId), character.PositionComp.GetPosition(),
            asm => blueprints.Any(bp => Builds(asm, bp)));
    }

    /// <summary>What the trip lacks that some working assembler of the group builds: needed, less what the stores hold
    /// and the assemblers have queued.</summary>
    private Dictionary<MyDefinitionId, int> SupplyToQueue(MyCubeGrid home, long identityId, MyCharacter character)
    {
        var result = new Dictionary<MyDefinitionId, int>();
        var sources = CrewInventory.Sources(home, identityId).ToList();
        var assemblers = CrewInventory.Assemblers(home, identityId).ToList();
        foreach (var g in TripNeeds(character).GroupBy(kv => kv.Key))
        {
            var blueprint = MyDefinitionManager.Static.TryGetBlueprintDefinitionByResultId(g.Key);
            if (ResultAmount(blueprint, g.Key) <= 0 || !assemblers.Any(asm => Builds(asm, blueprint)))
                continue;
            int stock = sources.Sum(s => CrewInventory.Count(CrewInventory.InventoryOf(s), g.Key));
            int queued = assemblers.Sum(q => Queued(q, g.Key));
            int n = g.Sum(kv => kv.Value) - stock - queued;
            if (n > 0)
                result[g.Key] = n;
        }

        return result;
    }

    /// <summary>Whether the assembler's blueprint classes include the blueprint (no refinery work at an assembler).</summary>
    private static bool Builds(MyAssembler assembler, MyBlueprintDefinitionBase blueprint)
    {
        return blueprint != null && assembler.BlockDefinition is MyProductionBlockDefinition definition
            && definition.BlueprintClasses.Any(c => c.ContainsBlueprint(blueprint));
    }

    /// <summary>One job: a block's supply, or a person's; the items it takes now and how many.</summary>
    private sealed class SupplyJob
    {
        public MyTerminalBlock Block;

        public MyCharacter Person;

        public long PersonId;

        public SupplyKind Kind;

        /// <summary>The reservation and waiting key.</summary>
        public string Key;

        public string Name;

        public List<KeyValuePair<MyDefinitionId, int>> Items = new();
    }
}
