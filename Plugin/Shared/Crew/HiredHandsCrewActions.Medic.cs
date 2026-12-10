using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.GameSystems;
using Sandbox.Game.World;
using SpaceEngineers.Game.EntityComponents.GameLogic;
using VRage.Game;
using VRage.Game.AI;
using VRage.Game.Entity;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// The medic and injured crew (user, 2026-11-26), the player's way (<see cref="CareRules"/>).
/// <para>A medic goes to faction players and crew below half health within 25 m of its grid group, nearest first, and
/// treats them with one of its own medkits at a time (the medkit's effect on the patient, as consuming it would give)
/// until they are at the threshold again; it treats itself first. Out of medkits, it takes its tier's count from a
/// store, else reports "out-of-medkits". Medics hold different patients.</para>
/// <para>A quartermaster on duty treats the same way with its own medkits when no medic is free (<see cref="RoleDuties.Takes"/>):
/// none of the faction's medics on duty on its grid group (in a squad, in its squad) is without a patient. It fetches no
/// more medkits for it.</para>
/// <para>Injured crew without a medic coming see to it themselves (the Needs branch,
/// <see cref="HiredHandsCrewActions.SeeToNeeds"/>).</para>
/// </summary>
public partial class HiredHandsCrewActions
{
    /// <summary>The patient this medic treats now.</summary>
    private MyCharacter m_patient;

    private long m_patientId;

    /// <summary>The medics holding a patient now, for <see cref="MedicFree"/>.</summary>
    private static readonly HashSet<long> s_treating = new();

    private static string PatientKey(long identityId) => "patient:" + identityId;

    /// <summary>A quartermaster with a medkit picks a patient as a medic does, when no medic is free
    /// (<see cref="RoleDuties.Takes"/>; user, 2026-11-28). Fails otherwise, letting go of any patient.</summary>
    [MyBehaviorTreeAction("HH_PickPatientIfNoMedic", ReturnsRunning = false)]
    protected MyBehaviorTreeState PickPatientIfNoMedic()
    {
        var a = Assignment;
        if (a == null)
            return MyBehaviorTreeState.FAILURE;
        var home = MyEntities.GetEntityById(a.GridId) as MyCubeGrid;
        if (HasMedkit() != MyBehaviorTreeState.SUCCESS || !RoleDuties.Takes(a.Role, Duty.Treat, MedicFree(a, home)))
        {
            if (m_patient != null)
                DropPatient(a.IdentityId);
            return MyBehaviorTreeState.FAILURE;
        }

        return PickPatient();
    }

    /// <summary>Whether a medic of the faction is on duty and holds no patient: on the helper's grid group, or in its
    /// squad when it is on an away team.</summary>
    private static bool MedicFree(Assignment a, MyCubeGrid home)
    {
        var group = home == null ? null : new HashSet<long>(MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home).Select(g => g.EntityId));
        foreach (var m in CrewRegistry.All)
        {
            if (m.Role != CrewRole.Medic || m.IdentityId == a.IdentityId || !(string.IsNullOrEmpty(m.Activity) || m.Activity == Routine.Duty))
                continue;
            bool near = a.InSquad ? m.InSquad && m.LeaderIdentityId == a.LeaderIdentityId : !m.InGroup && group != null && group.Contains(m.GridId);
            var body = near ? MySession.Static.Players.TryGetIdentity(m.IdentityId)?.Character : null;
            if (body != null && !body.IsDead && !s_treating.Contains(m.IdentityId))
                return true;
        }

        return false;
    }

    /// <summary>Picks the patient: itself when injured, else the nearest injured faction member near the grid group that
    /// no other medic treats and whose last medkit has worked; in a squad, its leader and the squad first, near the
    /// leader, with or without a grid (<see cref="SquadPeople"/>). Fails when nobody needs treating.</summary>
    [MyBehaviorTreeAction("HH_PickPatient", ReturnsRunning = false)]
    protected MyBehaviorTreeState PickPatient()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var home = a != null ? MyEntities.GetEntityById(a.GridId) as MyCubeGrid : null;
        if (a == null || character == null || (home == null && !a.InSquad))
            return MyBehaviorTreeState.FAILURE;

        double now = Now;
        if (m_patient != null && (!NeedsTreating(m_patient, m_patientId, now) || !Reservations.TryReserve(a.IdentityId, PatientKey(m_patientId), now)
            || (m_patient != character && !Patients(a, home, character).Any(p => p.IdentityId == m_patientId))))
            DropPatient(a.IdentityId);

        if (m_patient == null)
        {
            var from = character.PositionComp.GetPosition();
            var candidates = new List<(MyCharacter Character, long IdentityId)> { (character, a.IdentityId) };
            candidates.AddRange(a.InSquad
                ? Patients(a, home, character)
                : People(home, a.IdentityId).OrderBy(p => Vector3D.DistanceSquared(from, p.Character.PositionComp.GetPosition())));
            foreach (var p in candidates)
            {
                if (NeedsTreating(p.Character, p.IdentityId, now) && !Reservations.IsHeldByOther(a.IdentityId, PatientKey(p.IdentityId), now)
                    && Reservations.TryReserve(a.IdentityId, PatientKey(p.IdentityId), now))
                {
                    m_patient = p.Character;
                    m_patientId = p.IdentityId;
                    break;
                }
            }
        }

        if (a.Role == CrewRole.Medic && m_patient != null)
            s_treating.Add(a.IdentityId);
        return m_patient != null ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Who the medic may treat: for an away team its squad first, then any ally near it (user, 2026-11-27);
    /// else the faction's people on its grid group.</summary>
    private static IEnumerable<(MyCharacter Character, long IdentityId)> Patients(Assignment a, MyCubeGrid home, MyCharacter medic)
    {
        if (!a.InSquad)
            return People(home, a.IdentityId);
        var squad = SquadPeople(a, home).ToList();
        return squad.Concat(AlliesNear(medic, a.IdentityId).Where(p => squad.All(q => q.IdentityId != p.IdentityId))
            .OrderBy(p => Vector3D.DistanceSquared(medic.PositionComp.GetPosition(), p.Character.PositionComp.GetPosition())));
    }

    /// <summary>Players and crew of the medic's faction or an allied one (Friends) within
    /// <see cref="SquadRules.JobMeters"/> of the medic, on foot, on a grid or not; other mods' NPCs excepted.</summary>
    private static IEnumerable<(MyCharacter Character, long IdentityId)> AlliesNear(MyCharacter medic, long medicIdentity)
    {
        var sphere = new BoundingSphereD(medic.PositionComp.GetPosition(), SquadRules.JobMeters);
        foreach (var e in MyEntities.GetEntitiesInSphere(ref sphere))
        {
            if (e is not MyCharacter c || c == medic || c.IsDead || c.MarkedForClose || c.Parent != null)
                continue;
            long id = c.GetPlayerIdentityId();
            if (id == 0 || id == medicIdentity || MyIDModule.GetRelationPlayerPlayer(medicIdentity, id) != MyRelationsBetweenPlayers.Allies)
                continue;
            if (CrewRegistry.Get(id) == null && MySession.Static.Players.IdentityIsNpc(id))
                continue; // another mod's NPC
            yield return (c, id);
        }
    }

    /// <summary>Whether the medic carries something that heals.</summary>
    [MyBehaviorTreeAction("HH_HasMedkit", ReturnsRunning = false)]
    protected MyBehaviorTreeState HasMedkit()
    {
        var inventory = Bot?.HumanoidEntity?.GetInventory();
        return inventory != null && (BestHealer(inventory.GetItems().Select(i => i.Content.GetId())) != null || RadiationKitOf(inventory) != null)
            ? MyBehaviorTreeState.SUCCESS
            : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Aims the walk at where the patient stands (again every tick, so it follows them); nothing for itself.</summary>
    [MyBehaviorTreeAction("HH_TargetPatient", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetPatient()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var home = a != null ? MyEntities.GetEntityById(a.GridId) as MyCubeGrid : null;
        if (a == null || m_patient == null || character == null || AstronautTargets.Problem != null || (home == null && !a.InSquad))
            return MyBehaviorTreeState.FAILURE;
        if (m_patient == character)
            return MyBehaviorTreeState.SUCCESS;
        AimAtCharacter(home, m_patient);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Whether the medic is within 2 m of its patient (or is its own patient).</summary>
    [MyBehaviorTreeAction("HH_AtPatient", ReturnsRunning = false)]
    protected MyBehaviorTreeState AtPatient()
    {
        var character = Bot?.HumanoidEntity;
        if (m_patient == null || character == null || m_patient.MarkedForClose)
            return MyBehaviorTreeState.FAILURE;
        if (m_patient != character && Vector3D.Distance(character.PositionComp.GetPosition(), m_patient.PositionComp.GetPosition()) > CareRules.TreatMeters)
            return MyBehaviorTreeState.FAILURE;
        ArrivedAtGoal();
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>
    /// Uses up one of its medkits on the patient: the medkit's effect works on them as if they had consumed it
    /// ("treated"). The patient gets no other until it has worked; then, still injured, another.
    /// </summary>
    [MyBehaviorTreeAction("HH_Treat", ReturnsRunning = false)]
    protected MyBehaviorTreeState Treat()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || AtPatient() != MyBehaviorTreeState.SUCCESS || m_patient.StatComp == null)
            return MyBehaviorTreeState.FAILURE;
        var inventory = character.GetInventory();
        // A medkit for the injured, else a radiation kit for the irradiated (Phase 11).
        var kit = Injured(m_patient) ? BestHealer(inventory.GetItems().Select(i => i.Content.GetId())) : RadiationKitOf(inventory);
        if (kit == null || CrewInventory.Count(inventory, kit.Id) <= 0)
            return MyBehaviorTreeState.FAILURE;

        inventory.RemoveItemsOfType(1, kit.Id);
        m_patient.StatComp.Consume(1, kit);
        double seconds = kit.Stats.Select(s => (double)s.Time).DefaultIfEmpty(1).Max();
        CrewRegistry.Treatments.Start(m_patientId, Now, seconds);
        string whom = m_patient == character ? "itself" : MySession.Static.Players.TryGetIdentity(m_patientId)?.DisplayName ?? m_patient.DisplayName;
        ModLink.SendEvent(a.IdentityId, "treated", kit.DisplayNameText + " to " + whom);
        DropPatient(a.IdentityId);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Aims the walk at the nearest store holding something that heals, when the medic has room.</summary>
    [MyBehaviorTreeAction("HH_TargetMedkitSource", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetMedkitSource()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        return AimAtStore(MedkitSource(home, a.IdentityId, character));
    }

    /// <summary>Takes medkits from the store in reach, up to its tier's count, the strongest first ("fetched").</summary>
    [MyBehaviorTreeAction("HH_TakeMedkits", ReturnsRunning = false)]
    protected MyBehaviorTreeState TakeMedkits()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || AtStore() != MyBehaviorTreeState.SUCCESS)
            return MyBehaviorTreeState.FAILURE;
        var from = CrewInventory.InventoryOf(m_store);
        var to = character.GetInventory();
        int want = SupplyRules.MedicTopUp(a, KitCount(to, KitItem.Medkit));
        var taken = new Dictionary<MyDefinitionId, int>();
        foreach (var id in from.GetItems().Select(i => i.Content.GetId()).Where(id => IsKitItem(KitItem.Medkit, id)).Distinct()
            .OrderByDescending(id => Consumables.Gain(EffectOf(id), Need.Health)).ToList())
        {
            if (want <= 0)
                break;
            int n = CrewInventory.Move(from, to, id, want);
            want -= n;
            if (n > 0)
                taken[id] = n;
        }

        if (taken.Count == 0)
            return MyBehaviorTreeState.FAILURE;
        ModLink.SendEvent(a.IdentityId, "fetched", CrewInventory.Describe(taken) + " from " + m_store.DisplayNameText);
        m_store = null;
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>No medkit in hand or in store: reports "out-of-medkits" once and lets go of the patient. Always fails.</summary>
    [MyBehaviorTreeAction("HH_OutOfMedkits", ReturnsRunning = false)]
    protected MyBehaviorTreeState OutOfMedkits()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || MyEntities.GetEntityById(a.GridId) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        if (HasMedkit() == MyBehaviorTreeState.SUCCESS || MedkitSource(home, a.IdentityId, character) != null)
            return MyBehaviorTreeState.FAILURE; // only a walk failed this tick
        ReportOnce(a, "out-of-medkits", string.Empty);
        DropPatient(a.IdentityId);
        return MyBehaviorTreeState.FAILURE;
    }

    private void DropPatient(long owner)
    {
        s_treating.Remove(owner);
        if (m_patientId != 0)
            Reservations.Release(owner, PatientKey(m_patientId));
        m_patient = null;
        m_patientId = 0;
    }

    /// <summary>Alive, unseated, injured (by the medic's threshold, the server's setting) or irradiated past the
    /// survival threshold while the medic carries a radiation kit, and its last kit has worked.</summary>
    private bool NeedsTreating(MyCharacter c, long identityId, double now)
    {
        if (c == null || c.IsDead || c.MarkedForClose || c.StatComp == null || CrewRegistry.Treatments.IsUnderTreatment(identityId, now))
            return false;
        return Injured(c) || (Irradiated(c) && RadiationKitOf(Bot?.HumanoidEntity?.GetInventory()) != null);
    }

    private bool Injured(MyCharacter c)
    {
        return CareRules.NeedsMedkit(c.StatComp.HealthRatio, false, CareRules.Threshold(Assignment));
    }

    private bool Irradiated(MyCharacter c)
    {
        var a = Assignment;
        double radiation = Share(c, RadiationStat);
        return a != null && radiation >= 0 && SurvivalRules.Level(Need.Radiation, radiation, SurvivalRules.Threshold(Need.Radiation, a.Survival, a.InjuredPercent), 0) != NeedLevel.Ok;
    }

    /// <summary>The kit that lowers radiation most of those carried (not food), or null.</summary>
    private static MyConsumableItemDefinition RadiationKitOf(MyInventory inventory)
    {
        if (inventory == null)
            return null;
        var kit = Consumables.Kit(inventory.GetItems().Select(i => i.Content.GetId()).Where(id => id.TypeId == typeof(MyObjectBuilder_ConsumableItem)).Distinct().Select(EffectOf), Need.Radiation);
        return kit != null && MyDefinitionId.TryParse(kit.Id, out var id) ? MyDefinitionManager.Static.GetPhysicalItemDefinition(id) as MyConsumableItemDefinition : null;
    }

    /// <summary>The medkit (any item whose main benefit is health, <see cref="KitItems"/>) that heals most of these, or
    /// null.</summary>
    private static MyConsumableItemDefinition BestHealer(IEnumerable<MyDefinitionId> ids)
    {
        var best = ids.Distinct().Where(id => IsKitItem(KitItem.Medkit, id)).OrderByDescending(id => Consumables.Gain(EffectOf(id), Need.Health)).FirstOrDefault();
        return best.TypeId.IsNull ? null : MyDefinitionManager.Static.GetPhysicalItemDefinition(best) as MyConsumableItemDefinition;
    }

    private MyTerminalBlock MedkitSource(MyCubeGrid home, long identityId, MyCharacter character)
    {
        var inventory = character.GetInventory();
        return CrewInventory.Nearest(CrewInventory.Sources(home, identityId), character.PositionComp.GetPosition(),
            s => CrewInventory.InventoryOf(s).GetItems().Any(i => IsKitItem(KitItem.Medkit, i.Content.GetId()) && CrewInventory.Fits(inventory, i.Content.GetId()) > 0));
    }

    /// <summary>Working medical rooms and survival kits of the group that heal and that this crew member may use.</summary>
    private static IEnumerable<MyTerminalBlock> LifeSupport(MyCubeGrid home, long identityId)
    {
        foreach (var grid in MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home))
        {
            if (grid.MarkedForClose || grid.Projector != null)
                continue;
            foreach (var fat in grid.GetFatBlocks())
            {
                if (fat is MyTerminalBlock block && CanHealAt(block, identityId))
                    yield return block;
            }
        }
    }

    /// <summary>A working block that heals (IMyLifeSupportingBlock.HealingAllowed) and is friendly to this identity,
    /// the check the block's own RequestSupport makes.</summary>
    private static bool CanHealAt(MyTerminalBlock block, long identityId)
    {
        return !block.MarkedForClose && block.IsWorking && block is IMyLifeSupportingBlock life && life.HealingAllowed
            && block.GetUserRelationToOwner(identityId).IsFriendly() && block.Components.Get<MyLifeSupportingComponent>() != null;
    }

    /// <summary>Aims the walk at where a character stands, on the home grid's frame.</summary>
    private void AimAtCharacter(MyCubeGrid home, MyCharacter target)
    {
        var feet = target.PositionComp.GetPosition();
        if (home == null)
        {
            // Off any grid (an away team on foot): a plain walk, which the stuck watch doesn't follow.
            AstronautTargets.ClearBlockTargets(this);
            SetGridRelativeNavTarget(feet, null);
            return;
        }

        var cell = home.WorldToGridInteger(feet);
        var up = Base6Directions.GetClosestDirection((Vector3)Vector3D.TransformNormal(target.WorldMatrix.Up, home.PositionComp.WorldMatrixNormalizedInv));
        AstronautTargets.ClearBlockTargets(this);
        SetGridRelativeNavTarget(feet, home);
        RememberGoal(home, cell, cell, up, feet);
    }
}
