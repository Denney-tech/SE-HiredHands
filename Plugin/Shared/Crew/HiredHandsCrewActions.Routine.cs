using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Engine.Physics;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.World;
using VRage.Game;
using VRage.Game.AI;
using VRage.Utils;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// The routine's places and manners (<see cref="Routine"/>, <see cref="RoutineRules"/>; user, 2026-11-26). The mod
/// sets the activity; these actions act it out.
/// <para><b>Meal:</b> a free mess seat (within 5 m of a kitchen-type block), else standing at the kitchen; eating
/// plays ConsumablesAnimated's "Eat" when that mod is loaded. <b>Lounge:</b> a free seat away from the kitchens, else
/// any free seat, else the post. <b>Sleep without a bed:</b> lie on the floor at the post (vanilla Bed_Laying_Pose
/// through the emote layer; the user judges how it looks). Seats taken are never control seats nor anyone's post or
/// bed.</para>
/// <para><b>Manners</b> (<see cref="Socialise"/>): wave at a faction player within 10 m in sight, once per player per
/// 10 minutes ("greeted"), and an idle emote every so often while standing ("emoted"); both only where the tree is
/// idle, so they never interrupt the activity. Emotes play the way the game plays a player's: the emote definition's
/// animation for this character model, through the "emote" animation event.</para>
/// </summary>
public partial class HiredHandsCrewActions
{
    /// <summary>ConsumablesAnimated (Workshop 3192135324) defines this animation; without the mod it doesn't exist.</summary>
    private const string EatAnimation = "Eat";

    private const double EatEverySeconds = 12;

    private const double PoseEverySeconds = 5;

    private const double EmoteSeconds = 4;

    private static readonly string[] IdleEmotes = { "EmoteStretching", "EmoteLookingAround", "EmoteCheckWrist" };

    private readonly GreetBook m_greetBook = new GreetBook();

    private double m_socialUntil = -1;

    private double m_nextEmoteAt = -1;

    private double m_eatAt = -1;

    private double m_poseAt = -1;

    private List<MySlimBlock> m_kitchens;

    private double m_kitchensAt = double.NegativeInfinity;

    /// <summary>Aims the vanilla walk and SitInSeat at the nearest free mess seat (within 5 m of a kitchen block).</summary>
    [MyBehaviorTreeAction("HH_TargetMessSeat", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetMessSeat()
    {
        return TargetRoutineSeat(mess: true, anyFallback: false);
    }

    /// <summary>Aims the walk at the nearest free lounge seat (away from the kitchens), else any free seat.</summary>
    [MyBehaviorTreeAction("HH_TargetLoungeSeat", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetLoungeSeat()
    {
        return TargetRoutineSeat(mess: false, anyFallback: true);
    }

    /// <summary>With no mess seat free, aims the walk at a floor spot next to the nearest kitchen block.</summary>
    [MyBehaviorTreeAction("HH_TargetKitchen", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetKitchen()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || HomeGrid(a) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        var at = character.PositionComp.GetPosition();
        foreach (var kitchen in Kitchens(home).OrderBy(k => Vector3D.DistanceSquared(Center(k), at)))
        {
            if (!StandSpot.TryFind(kitchen.CubeGrid, kitchen.Min, kitchen.Max, kitchen.Orientation.Up, out var spot))
                continue;
            AstronautTargets.ClearBlockTargets(this);
            SetGridRelativeNavTarget(spot.Translation, kitchen.CubeGrid);
            RememberGoal(kitchen.CubeGrid, kitchen.Min, kitchen.Max, kitchen.Orientation.Up, spot.Translation);
            return MyBehaviorTreeState.SUCCESS;
        }

        return MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Whether it has eaten at this meal, and when the meal last ran (a gap of a minute starts a new one).</summary>
    private bool m_ateThisMeal;

    /// <summary>When it may have its next drink or snack on a break (Phase 15).</summary>
    private double m_nextTreatAt = -1;

    /// <summary>A drink or snack a free-time break allows, at most one per <see cref="TreatEverySeconds"/>.</summary>
    private const double TreatEverySeconds = 900;

    private double m_lastMealTick = double.NegativeInfinity;

    /// <summary>Eats where it is (seated or standing): ConsumablesAnimated's eating animation every 12 s when that mod
    /// is loaded, else it just takes its time. Runs for the meal. Once a meal, when its food has room for a whole one,
    /// it eats a real one it carries, the one that fills it best without overeating (Phase 11, <see cref="Consumables.Meal"/>).</summary>
    [MyBehaviorTreeAction("HH_Eat")]
    protected MyBehaviorTreeState Eat()
    {
        var character = Bot?.HumanoidEntity;
        if (character == null)
            return MyBehaviorTreeState.FAILURE;
        ArrivedAtGoal();
        var a = Assignment;
        if (Now - m_lastMealTick > 60)
            m_ateThisMeal = false;
        m_lastMealTick = Now;
        if (!m_ateThisMeal && a != null && character.StatComp != null)
        {
            var v = ReadVitals(character);
            // iSurvival: food for its lowest group, else (none carried, or no need) a drink.
            var meal = v.Food >= 0 ? Consumables.Meal(Carried(character), v.Food, v.Health, SurvivalRules.Threshold(Need.Health, a.Survival, a.InjuredPercent), false, true)
                : (v.Diet >= 0 && v.Diet < SurvivalRules.MealtimeBelow ? Consumables.DietMeal(Carried(character), v) : null)
                    ?? (v.Water >= 0 && v.Water < SurvivalRules.MealtimeBelow ? Consumables.Drink(Carried(character), v.Water) : null);
            if (meal == null || Use(a, character, meal))
                m_ateThisMeal = true;
        }
        if (Now >= m_eatAt)
        {
            m_eatAt = Now + EatEverySeconds;
            PlayAnimation(character, EatAnimation);
        }

        return MyBehaviorTreeState.RUNNING;
    }

    /// <summary>Whether this bot has no usable bed (the tree then lies down at the post).</summary>
    [MyBehaviorTreeAction("HH_NoBed", ReturnsRunning = false)]
    protected MyBehaviorTreeState NoBed()
    {
        var a = Assignment;
        return a != null && CrewBlocks.Find(a, CrewBlockKind.Bed) == null ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Lies on the floor where it stands, in the bed's lying pose, renewed every 5 s. Runs for the night.</summary>
    [MyBehaviorTreeAction("HH_LieDown")]
    protected MyBehaviorTreeState LieDown()
    {
        var character = Bot?.HumanoidEntity;
        if (character == null || character.Parent != null)
            return MyBehaviorTreeState.FAILURE;
        ArrivedAtGoal();
        if (Now >= m_poseAt)
        {
            m_poseAt = Now + PoseEverySeconds;
            var pose = character.Gender == "Female" ? "Bed_Laying_Pose_Female" : "Bed_Laying_Pose";
            if (!PlayAnimation(character, pose) && Assignment is Assignment a)
                ReportOnce(a, "no-pose", pose);
        }

        return MyBehaviorTreeState.RUNNING;
    }

    [MyBehaviorTreeAction("HH_LieDown", MyBehaviorTreeActionType.POST)]
    protected void Post_LieDown()
    {
        m_poseAt = -1;
    }

    /// <summary>
    /// The bot's manners where its tree is idle: waves at a faction player within 10 m in sight that it hasn't greeted
    /// for 10 minutes ("greeted"; seated, it only says so), else, standing, plays an idle emote when one is due
    /// (between <paramref name="minSeconds"/> and <paramref name="maxSeconds"/> apart; "emoted"). Runs while it waves or
    /// emotes, and fails otherwise so the idle leaf after it runs.
    /// </summary>
    [MyBehaviorTreeAction("HH_Socialise")]
    protected MyBehaviorTreeState Socialise([BTParam] float minSeconds, [BTParam] float maxSeconds)
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || character.IsDead)
            return MyBehaviorTreeState.FAILURE;
        double now = Now;
        if (now < m_socialUntil)
            return MyBehaviorTreeState.RUNNING;
        if (m_nextEmoteAt < 0)
            m_nextEmoteAt = RoutineRules.NextEmoteAt(now, MyUtils.GetRandomFloat(0, 1), minSeconds, maxSeconds);

        var player = PlayerToGreet(a, character, now);
        if (player != null)
        {
            m_greetBook.Greeted(player.Value.IdentityId, now);
            ModLink.SendEvent(a.IdentityId, RadioLines.Greeted, player.Value.Character.DisplayName, player.Value.Character.Gender);
            if (character.Parent != null)
                return MyBehaviorTreeState.FAILURE;
            Bot.Navigation.AimAt(null, player.Value.Character.GetHeadMatrix(true).Translation);
            PlayAnimation(character, Bot.HumanoidDefinition?.PlayerGreetingAnimation.String is string wave && wave.Length > 0 ? wave : "Wave");
            m_socialUntil = now + EmoteSeconds;
            return MyBehaviorTreeState.RUNNING;
        }

        // Another crew mod's allied bot (user, 2026-12-09): a line written knowing it won't answer; an AiEnabled bot is
        // asked to wave back, the nearest to an answer any of them allows.
        var other = OtherBotToGreet(a, character, now);
        if (other != null)
        {
            m_greetBook.Greeted(other.Value.IdentityId, now);
            ModLink.SendEvent(a.IdentityId, OtherCrewRules.GreetEvent(other.Value.Kind), other.Value.Character.DisplayName, other.Value.Character.Gender);
            OtherCrews.WaveBack(other.Value.Character);
            if (character.Parent != null)
                return MyBehaviorTreeState.FAILURE;
            Bot.Navigation.AimAt(null, other.Value.Character.GetHeadMatrix(true).Translation);
            PlayAnimation(character, Bot.HumanoidDefinition?.PlayerGreetingAnimation.String is string wave && wave.Length > 0 ? wave : "Wave");
            m_socialUntil = now + EmoteSeconds;
            return MyBehaviorTreeState.RUNNING;
        }

        // A drink or snack it bought for its breaks (Phase 15; user, 2026-12-07).
        if (a.Activity == Routine.Lounge && now >= m_nextTreatAt && character.StatComp != null)
        {
            var treat = Carried(character).FirstOrDefault(e => Morale.IsTreat(Subtype(e.Id), a.Treats));
            if (treat != null && Use(a, character, treat))
                m_nextTreatAt = now + TreatEverySeconds;
        }

        if (character.Parent != null || now < m_nextEmoteAt)
            return MyBehaviorTreeState.FAILURE;
        m_nextEmoteAt = RoutineRules.NextEmoteAt(now, MyUtils.GetRandomFloat(0, 1), minSeconds, maxSeconds);
        var emote = IdleEmotes[MyUtils.GetRandomInt(IdleEmotes.Length)];
        if (PlayEmote(character, emote))
        {
            ModLink.SendEvent(a.IdentityId, "emoted", emote);
            m_socialUntil = now + EmoteSeconds;
            return MyBehaviorTreeState.RUNNING;
        }

        return MyBehaviorTreeState.FAILURE;
    }

    [MyBehaviorTreeAction("HH_Socialise", MyBehaviorTreeActionType.POST)]
    protected void Post_Socialise()
    {
        m_socialUntil = -1;
        Bot?.Navigation.StopAiming();
    }

    /// <summary>Plays an emote the way the game plays a player's: its animation for this character model.</summary>
    private static bool PlayEmote(MyCharacter character, string emoteSubtype)
    {
        if (!MyDefinitionManager.Static.TryGetDefinition(new MyDefinitionId(typeof(VRage.Game.ObjectBuilders.Definitions.MyObjectBuilder_EmoteDefinition), emoteSubtype), out MyEmoteDefinition emote))
            return false;
        var animation = emote.GetAnimationForCharacter(character.Definition.Id);
        return animation != null && PlayAnimation(character, animation.Id.SubtypeName);
    }

    /// <summary>Plays an animation definition through the emote layer, synced to clients; false when it doesn't exist.</summary>
    private static bool PlayAnimation(MyCharacter character, string animationSubtype)
    {
        var animation = MyDefinitionManager.Static.TryGetAnimationDefinition(animationSubtype);
        if (animation == null)
            return false;
        character.TriggerCharacterAnimationEvent("emote", true, animation.InfluenceAreas);
        character.TriggerCharacterAnimationEvent(animation.Id.SubtypeName, true, animation.InfluenceAreas);
        return true;
    }

    /// <summary>The nearest allied bot of another crew mod within 10 m in sight this bot may greet now, or null.</summary>
    private (MyCharacter Character, long IdentityId, OtherCrew Kind)? OtherBotToGreet(Assignment a, MyCharacter me, double now)
    {
        var head = me.GetHeadMatrix(true).Translation;
        (MyCharacter, long, OtherCrew)? best = null;
        double bestDistance = RoutineRules.GreetMeters;
        foreach (var other in OtherCrews.AlliedNear(head, RoutineRules.GreetMeters, a.IdentityId))
        {
            if (!m_greetBook.CanGreet(other.IdentityId, now))
                continue;
            var theirs = other.Character.GetHeadMatrix(true).Translation;
            double d = Vector3D.Distance(head, theirs);
            if (d > bestDistance || !InSight(me, other.Character, head, theirs))
                continue;
            best = other;
            bestDistance = d;
        }

        return best;
    }

    /// <summary>The nearest faction player within 10 m in sight this bot may greet now, or null.</summary>
    private (MyCharacter Character, long IdentityId)? PlayerToGreet(Assignment a, MyCharacter me, double now)
    {
        if (MySession.Static.Factions.GetPlayerFaction(a.IdentityId) is not MyFaction faction)
            return null;
        var head = me.GetHeadMatrix(true).Translation;
        (MyCharacter, long)? best = null;
        double bestDistance = RoutineRules.GreetMeters;
        foreach (long member in faction.Members.Keys)
        {
            if (member == a.IdentityId || !m_greetBook.CanGreet(member, now) || !OtherCrews.IsPlayer(member)
                || MySession.Static.Players.TryGetIdentity(member)?.Character is not MyCharacter c || c.IsDead || c.MarkedForClose)
                continue;
            var theirs = c.GetHeadMatrix(true).Translation;
            double d = Vector3D.Distance(head, theirs);
            if (d > bestDistance || !InSight(me, c, head, theirs))
                continue;
            best = (c, member);
            bestDistance = d;
        }

        return best;
    }

    private static bool InSight(MyCharacter me, MyCharacter them, Vector3D from, Vector3D to)
    {
        var hit = MyPhysics.CastRay(from, to, MyPhysics.CollisionLayers.DefaultCollisionLayer);
        var entity = hit?.HkHitInfo.GetHitEntity();
        return entity == null || entity == me || entity == them;
    }

    private MyBehaviorTreeState TargetRoutineSeat(bool mess, bool anyFallback)
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || HomeGrid(a) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        var at = character.PositionComp.GetPosition();
        var kitchens = Kitchens(home);
        MyCockpit best = null, fallback = null;
        double bestDistance = double.MaxValue, fallbackDistance = double.MaxValue;
        foreach (var seat in Seats(home))
        {
            if (!IsRoutineSeatFree(seat, a.IdentityId))
                continue;
            double d = Vector3D.DistanceSquared(seat.PositionComp.GetPosition(), at);
            bool isMess = kitchens.Any(k => Vector3D.Distance(Center(k), seat.PositionComp.WorldAABB.Center) <= RoutineRules.MessSeatMeters);
            if (isMess == mess && d < bestDistance)
            {
                best = seat;
                bestDistance = d;
            }
            else if (d < fallbackDistance)
            {
                fallback = seat;
                fallbackDistance = d;
            }
        }

        var chosen = best ?? (anyFallback ? fallback : null);
        if (chosen == null)
            return MyBehaviorTreeState.FAILURE;
        CrewRegistry.Reservations.TryReserve(a.IdentityId, SeatKey(chosen.EntityId), Now);
        var goal = chosen.GetDetectorPosition();
        SetCockpitNavTarget(chosen, goal);
        RememberGoal(chosen.CubeGrid, chosen.Min, chosen.Max, chosen.Orientation.Up, goal);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>A seat a crew member may take for a meal or free time: not a control seat, nobody in it or walking to
    /// it, not anyone's post or bed, and open to it.</summary>
    private static bool IsRoutineSeatFree(MyCockpit seat, long identityId)
    {
        if (seat.EnableShipControl || CrewBlocks.IsBed(seat) || seat.Pilot != null || !seat.IsFunctional || !seat.HasPlayerAccess(identityId)
            || CrewRegistry.Reservations.IsHeldByOther(identityId, SeatKey(seat.EntityId), Now))
            return false;
        long id = seat.EntityId;
        return !CrewRegistry.All.Any(x => x.PostId == id || x.BedId == id);
    }

    private static MyCubeGrid HomeGrid(Assignment a)
    {
        return MyEntities.GetEntityById(a.GridId) is MyCubeGrid g && !g.MarkedForClose ? g : null;
    }

    /// <summary>The home group's kitchen-type blocks, rescanned at most every 5 s.</summary>
    private List<MySlimBlock> Kitchens(MyCubeGrid home)
    {
        if (m_kitchens == null || Now - m_kitchensAt > 5)
        {
            m_kitchens = new List<MySlimBlock>();
            foreach (var node in MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home))
                m_kitchens.AddRange(node.GetBlocks().Where(b => !b.IsDestroyed && CrewBlocks.IsKitchen(b.BlockDefinition, Assignment?.KitchenBlocks)));
            m_kitchensAt = Now;
        }

        return m_kitchens;
    }

    private static Vector3D Center(MySlimBlock block)
    {
        block.ComputeWorldCenter(out var center);
        return center;
    }
}
