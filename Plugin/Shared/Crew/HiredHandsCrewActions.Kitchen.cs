using System;
using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.World;
using VRage;
using VRage.Game;
using VRage.Game.AI;
using VRage.ObjectBuilders;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// A chef on duty (Phase 12; user, 2026-12-03) keeps <see cref="Assignment.MealsPerCrew"/> meals in the stores for
/// each crew member on its grid group, choosing them by <see cref="Cooking.Pick"/> (its own meal, else the menu). At a
/// working Food Processor post it queues the runs the stock lacks there, less what is queued already. Otherwise it is
/// the processor: it takes a run's ingredients from the stores, cooks at the nearest kitchen block of any kind for the
/// recipe's time at its tier's speed ("cooked"), and carries the meals to the nearest cargo. With nothing to cook from
/// it reports "no-ingredients" once. Recipes are read from every assembler's blueprint classes, so mods' count.
/// </summary>
public partial class HiredHandsCrewActions
{
    /// <summary>How long a full stock, or nothing to cook, keeps the chef from looking again.</summary>
    private const double CookCheckSeconds = 10;

    /// <summary>The most runs a chef carries the ingredients for at a time.</summary>
    private const int MaxCarriedRuns = 5;

    private static readonly Dictionary<MyDefinitionId, bool> s_cooksMeals = new();

    private static List<Recipe> s_recipes;

    private static Dictionary<string, MyBlueprintDefinitionBase> s_recipeBlueprints;

    /// <summary>The recipe picked for this round, the runs the stock lacks, and when to look again.</summary>
    private Recipe m_cookRecipe;

    private int m_cookRuns;

    private double m_nextCookCheck;

    /// <summary>The kitchen block cooked at, when the current run is done, and when the run was last worked on.</summary>
    private MySlimBlock m_cookAt;

    private double m_cookDone;

    private double m_cookTick = double.NegativeInfinity;

    /// <summary>Meals this chef cooked and still carries, to go to the stores (its own kit is apart).</summary>
    private readonly Dictionary<MyDefinitionId, int> m_cooked = new();

    /// <summary>Whether it carries meals it cooked and has nothing left to cook with: time to store them.</summary>
    [MyBehaviorTreeAction("HH_HasCooked", ReturnsRunning = false)]
    protected MyBehaviorTreeState HasCooked()
    {
        var character = Bot?.HumanoidEntity;
        if (character == null || m_cooked.Count == 0)
            return MyBehaviorTreeState.FAILURE;
        var inventory = character.GetInventory();
        foreach (var id in m_cooked.Keys.ToList())
            m_cooked[id] = Math.Min(m_cooked[id], CrewInventory.Count(inventory, id));
        foreach (var id in m_cooked.Where(kv => kv.Value <= 0).Select(kv => kv.Key).ToList())
            m_cooked.Remove(id);
        if (m_cooked.Count == 0)
            return MyBehaviorTreeState.FAILURE;
        return m_cookRecipe != null && m_cookRuns > 0 && CarriedRuns(m_cookRecipe, character) > 0
            ? MyBehaviorTreeState.FAILURE
            : MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Aims the walk at the nearest cargo that takes the meals.</summary>
    [MyBehaviorTreeAction("HH_TargetMealStore", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetMealStore()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_cooked.Count == 0 || HomeGrid(a) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        var id = m_cooked.Keys.First();
        return AimAtStore(CrewInventory.Nearest(CrewInventory.Stores(home, a.IdentityId), character.PositionComp.GetPosition(),
            s => CrewInventory.Fits(CrewInventory.InventoryOf(s), id) > 0));
    }

    /// <summary>Puts the meals it cooked into the store in reach.</summary>
    [MyBehaviorTreeAction("HH_StoreMeals", ReturnsRunning = false)]
    protected MyBehaviorTreeState StoreMeals()
    {
        var character = Bot?.HumanoidEntity;
        if (character == null || m_store == null || AtStore() != MyBehaviorTreeState.SUCCESS)
            return MyBehaviorTreeState.FAILURE;
        var to = CrewInventory.InventoryOf(m_store);
        int moved = 0;
        foreach (var kv in m_cooked.ToList())
        {
            int n = CrewInventory.Move(character.GetInventory(), to, kv.Key, kv.Value);
            moved += n;
            if (n >= kv.Value)
                m_cooked.Remove(kv.Key);
            else
                m_cooked[kv.Key] = kv.Value - n;
        }

        m_store = null;
        return moved > 0 ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>
    /// Picks what to cook when the stock is short: the meals stored and queued on the grid group against
    /// <see cref="Assignment.MealsPerCrew"/> for each crew member assigned there, the recipe by
    /// <see cref="Cooking.Pick"/> from the stores and what the chef carries. Reports "no-ingredients" once when it
    /// can cook nothing. Fails with a full stock or nothing to cook, and then waits before looking again.
    /// </summary>
    [MyBehaviorTreeAction("HH_PickMeal", ReturnsRunning = false)]
    protected MyBehaviorTreeState PickMeal()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || HomeGrid(a) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        if (m_cookRecipe != null && m_cookRuns > 0 && CarriedRuns(m_cookRecipe, character) > 0)
            return MyBehaviorTreeState.SUCCESS;
        if (Now < m_nextCookCheck)
            return MyBehaviorTreeState.FAILURE;

        m_cookRecipe = null;
        m_cookRuns = 0;
        var recipes = Recipes();
        var meals = new HashSet<string>(recipes.Select(r => r.Meal.Id));
        var sources = CrewInventory.Sources(home, a.IdentityId).ToList();
        int stored = 0;
        var stores = new Dictionary<string, int>();
        foreach (var s in sources)
        {
            foreach (var item in CrewInventory.InventoryOf(s).GetItems())
            {
                string id = item.Content.GetId().ToString();
                int n = (int)item.Amount;
                if (meals.Contains(id))
                    stored += n;
                stores.TryGetValue(id, out var have);
                stores[id] = have + n;
            }
        }

        foreach (var item in character.GetInventory().GetItems())
        {
            string id = item.Content.GetId().ToString();
            stores.TryGetValue(id, out var have);
            stores[id] = have + (int)item.Amount;
        }

        int queued = CrewInventory.Assemblers(home, a.IdentityId).Sum(q => q.Queue.Sum(x => QueuedMeals(x.Blueprint, (int)x.Amount)));
        var group = new HashSet<long>(MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home).Select(g => g.EntityId));
        int fed = CrewRegistry.All.Count(x => group.Contains(x.GridId));
        int shortBy = Cooking.StockShort(a.MealsPerCrew, fed, stored, queued);
        if (shortBy <= 0)
        {
            m_nextCookCheck = Now + CookCheckSeconds;
            return MyBehaviorTreeState.FAILURE;
        }

        var pick = Cooking.Pick(recipes, stores, a.Survival.FoodPercent / 100.0, a.Meal, a.Plans);
        if (pick == null)
        {
            m_nextCookCheck = Now + CookCheckSeconds;
            ReportOnce(a, "no-ingredients", string.IsNullOrEmpty(a.Meal) ? "a meal" : a.Meal);
            return MyBehaviorTreeState.FAILURE;
        }

        m_cookRecipe = pick;
        m_cookRuns = Cooking.RunsFor(shortBy, pick);
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>At a Food Processor post that works and can make the meal, aims the walk at it.</summary>
    [MyBehaviorTreeAction("HH_TargetProcessor", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetProcessor()
    {
        var a = Assignment;
        if (a == null || m_cookRecipe == null || BlueprintOf(m_cookRecipe) is not MyBlueprintDefinitionBase blueprint
            || MyEntities.GetEntityById(a.PostId) is not MyAssembler processor || !processor.IsWorking || processor.DisassembleEnabled
            || !processor.CanUseBlueprint(blueprint) || !processor.HasPlayerAccess(a.IdentityId))
            return MyBehaviorTreeState.FAILURE;
        return AimAtStore(processor);
    }

    /// <summary>Queues the runs the stock lacks at the processor in reach ("queued"); the processor draws the
    /// ingredients through its conveyors, as a player's queue does.</summary>
    [MyBehaviorTreeAction("HH_QueueMeals", ReturnsRunning = false)]
    protected MyBehaviorTreeState QueueMeals()
    {
        var a = Assignment;
        if (a == null || m_cookRecipe == null || m_store is not MyAssembler processor || AtStore() != MyBehaviorTreeState.SUCCESS
            || BlueprintOf(m_cookRecipe) is not MyBlueprintDefinitionBase blueprint)
            return MyBehaviorTreeState.FAILURE;
        processor.AddQueueItemRequest(blueprint, (MyFixedPoint)m_cookRuns);
        ModLink.SendEvent(a.IdentityId, "queued", m_cookRecipe.Name + " x" + (m_cookRuns * m_cookRecipe.Amount) + " at " + processor.DisplayNameText);
        CrewRegistry.ForgetReports(a.IdentityId, "no-ingredients:");
        m_store = null;
        m_cookRecipe = null;
        m_cookRuns = 0;
        m_nextCookCheck = Now + CookCheckSeconds;
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Whether the chef carries the ingredients for a run of the picked recipe.</summary>
    [MyBehaviorTreeAction("HH_HasIngredients", ReturnsRunning = false)]
    protected MyBehaviorTreeState HasIngredients()
    {
        var character = Bot?.HumanoidEntity;
        return character != null && m_cookRecipe != null && CarriedRuns(m_cookRecipe, character) > 0
            ? MyBehaviorTreeState.SUCCESS
            : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Aims the walk at the nearest store holding an ingredient the chef still lacks.</summary>
    [MyBehaviorTreeAction("HH_TargetIngredients", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetIngredients()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_cookRecipe == null || HomeGrid(a) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        var lacking = Lacking(m_cookRecipe, character, 1);
        return AimAtStore(CrewInventory.Nearest(CrewInventory.Sources(home, a.IdentityId), character.PositionComp.GetPosition(),
            s => lacking.Keys.Any(id => CrewInventory.Count(CrewInventory.InventoryOf(s), id) > 0)));
    }

    /// <summary>Takes the ingredients for as many runs as the stock lacks (up to <see cref="MaxCarriedRuns"/>) from the
    /// store in reach.</summary>
    [MyBehaviorTreeAction("HH_TakeIngredients", ReturnsRunning = false)]
    protected MyBehaviorTreeState TakeIngredients()
    {
        var character = Bot?.HumanoidEntity;
        if (character == null || m_cookRecipe == null || m_store == null || AtStore() != MyBehaviorTreeState.SUCCESS)
            return MyBehaviorTreeState.FAILURE;
        var from = CrewInventory.InventoryOf(m_store);
        int taken = 0;
        foreach (var kv in Lacking(m_cookRecipe, character, Math.Min(m_cookRuns, MaxCarriedRuns)))
            taken += CrewInventory.Move(from, character.GetInventory(), kv.Key, kv.Value);
        m_store = null;
        return taken > 0 ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Aims the walk at a floor spot beside the nearest kitchen block of the grid group (any kind: the
    /// non-terminal Kitchen, sink and counters too).</summary>
    [MyBehaviorTreeAction("HH_TargetCookKitchen", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetCookKitchen()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || HomeGrid(a) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        var at = character.PositionComp.GetPosition();
        foreach (var kitchen in Kitchens(home).Where(k => k.IsFullIntegrity).OrderBy(k => Vector3D.DistanceSquared(Center(k), at)))
        {
            if (!StandSpot.TryFind(kitchen.CubeGrid, kitchen.Min, kitchen.Max, kitchen.Orientation.Up, out var spot))
                continue;
            m_cookAt = kitchen;
            AstronautTargets.ClearBlockTargets(this);
            SetGridRelativeNavTarget(spot.Translation, kitchen.CubeGrid);
            RememberGoal(kitchen.CubeGrid, kitchen.Min, kitchen.Max, kitchen.Orientation.Up, spot.Translation);
            return MyBehaviorTreeState.SUCCESS;
        }

        return MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Whether the chef stands within a player's reach of its kitchen block.</summary>
    [MyBehaviorTreeAction("HH_AtKitchen", ReturnsRunning = false)]
    protected MyBehaviorTreeState AtKitchen()
    {
        var character = Bot?.HumanoidEntity;
        if (character == null || m_cookAt == null || m_cookAt.IsDestroyed || m_cookAt.CubeGrid.MarkedForClose)
            return MyBehaviorTreeState.FAILURE;
        m_cookAt.GetWorldBoundingBox(out var box);
        if (box.Distance(character.GetHeadMatrix(true).Translation) > CrewInventory.UseReach)
            return MyBehaviorTreeState.FAILURE;
        ArrivedAtGoal();
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>Cooks one run at the kitchen block in reach: works for the recipe's time at its tier's speed (and the
    /// world's assembler speed), then turns the ingredients it carries into the meals ("cooked"). Running until done.</summary>
    [MyBehaviorTreeAction("HH_Cook")]
    protected MyBehaviorTreeState Cook()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_cookRecipe == null || AtKitchen() != MyBehaviorTreeState.SUCCESS
            || CarriedRuns(m_cookRecipe, character) <= 0)
            return MyBehaviorTreeState.FAILURE;
        var inventory = character.GetInventory();
        var meal = MyDefinitionId.Parse(m_cookRecipe.Meal.Id);
        if (CrewInventory.Fits(inventory, meal) < m_cookRecipe.Amount)
            return MyBehaviorTreeState.FAILURE;

        // A run left off (a fight, a meal break) starts over.
        if (Now - m_cookTick > 2)
        {
            double world = Math.Max(0.01, MySession.Static?.AssemblerSpeedMultiplier ?? 1f);
            m_cookDone = Now + (Cooking.CookSeconds(m_cookRecipe, a.CookSpeedPercent) / world);
        }

        m_cookTick = Now;
        if (Now < m_cookDone)
            return MyBehaviorTreeState.RUNNING;

        foreach (var kv in m_cookRecipe.Inputs)
            inventory.RemoveItemsOfType((MyFixedPoint)kv.Value, MyDefinitionId.Parse(kv.Key));
        inventory.AddItems((MyFixedPoint)m_cookRecipe.Amount, MyObjectBuilderSerializer.CreateNewObject(meal));
        m_cooked.TryGetValue(meal, out var before);
        m_cooked[meal] = before + m_cookRecipe.Amount;
        m_cookRuns--;
        m_cookTick = double.NegativeInfinity;
        CrewRegistry.ForgetReports(a.IdentityId, "no-ingredients:");
        ModLink.SendEvent(a.IdentityId, "cooked", m_cookRecipe.Name + (m_cookRecipe.Amount > 1 ? " x" + m_cookRecipe.Amount : string.Empty));
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>With nothing to cook from or nowhere to cook, lets the post have the chef. Always fails.</summary>
    [MyBehaviorTreeAction("HH_NoCooking", ReturnsRunning = false)]
    protected MyBehaviorTreeState NoCooking()
    {
        m_cookRecipe = null;
        m_cookRuns = 0;
        m_nextCookCheck = Now + CookCheckSeconds;
        return MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Every recipe that makes a meal, read once from the assemblers' blueprint classes: one result that is
    /// food (<see cref="Cooking.IsMeal"/>), at the speed of the assembler that has it.</summary>
    internal static List<Recipe> Recipes()
    {
        if (s_recipes != null)
            return s_recipes;
        var recipes = new List<Recipe>();
        var blueprints = new Dictionary<string, MyBlueprintDefinitionBase>();
        foreach (var assembler in MyDefinitionManager.Static.GetAllDefinitions().OfType<MyAssemblerDefinition>())
        {
            if (assembler.BlueprintClasses == null)
                continue;
            foreach (var blueprint in assembler.BlueprintClasses.SelectMany(c => c))
            {
                if (blueprint?.Results == null || blueprint.Results.Length != 1 || blueprint.Prerequisites == null
                    || blueprint.Prerequisites.Length == 0 || blueprints.ContainsKey(blueprint.Id.ToString()))
                    continue;
                var r = new Recipe
                {
                    Id = blueprint.Id.ToString(),
                    Meal = EffectOf(blueprint.Results[0].Id),
                    Amount = Math.Max(1, (int)Math.Round((double)blueprint.Results[0].Amount)),
                    Seconds = blueprint.BaseProductionTimeInSeconds / Math.Max(0.01f, assembler.AssemblySpeed),
                };
                foreach (var p in blueprint.Prerequisites)
                {
                    string id = p.Id.ToString();
                    r.Inputs.TryGetValue(id, out var n);
                    r.Inputs[id] = n + Math.Max(1, (int)Math.Ceiling((double)p.Amount));
                }

                if (!Cooking.IsMeal(r))
                    continue;
                recipes.Add(r);
                blueprints[r.Id] = blueprint;
            }
        }

        s_recipeBlueprints = blueprints;
        s_recipes = recipes;
        return recipes;
    }

    /// <summary>Whether a block definition is an assembler whose blueprint classes make a meal (<see cref="Recipes"/>).</summary>
    internal static bool CooksMeals(MyCubeBlockDefinition definition)
    {
        if (definition is not MyAssemblerDefinition assembler || assembler.BlueprintClasses == null)
            return false;
        if (!s_cooksMeals.TryGetValue(definition.Id, out var cooks))
        {
            Recipes();
            cooks = assembler.BlueprintClasses.SelectMany(c => c).Any(b => b != null && s_recipeBlueprints.ContainsKey(b.Id.ToString()));
            s_cooksMeals[definition.Id] = cooks;
        }

        return cooks;
    }

    /// <summary>The blueprint a recipe was read from.</summary>
    private static MyBlueprintDefinitionBase BlueprintOf(Recipe r)
    {
        Recipes();
        return r != null && s_recipeBlueprints.TryGetValue(r.Id, out var blueprint) ? blueprint : null;
    }

    /// <summary>Meals a queue entry will make (0 for anything else).</summary>
    internal static int QueuedMeals(MyBlueprintDefinitionBase blueprint, int runs)
    {
        var r = blueprint == null ? null : Recipes().FirstOrDefault(x => x.Id == blueprint.Id.ToString());
        return r == null ? 0 : r.Amount * runs;
    }

    /// <summary>Whole runs of the recipe the chef's own ingredients make.</summary>
    private static int CarriedRuns(Recipe r, MyCharacter character)
    {
        var inventory = character.GetInventory();
        int runs = int.MaxValue;
        foreach (var kv in r.Inputs)
            runs = Math.Min(runs, CrewInventory.Count(inventory, MyDefinitionId.Parse(kv.Key)) / Math.Max(1, kv.Value));
        return runs == int.MaxValue ? 0 : runs;
    }

    /// <summary>What the chef still lacks for <paramref name="runs"/> runs, per ingredient.</summary>
    private static Dictionary<MyDefinitionId, int> Lacking(Recipe r, MyCharacter character, int runs)
    {
        var result = new Dictionary<MyDefinitionId, int>();
        var inventory = character.GetInventory();
        foreach (var kv in r.Inputs)
        {
            var id = MyDefinitionId.Parse(kv.Key);
            int need = (kv.Value * Math.Max(1, runs)) - CrewInventory.Count(inventory, id);
            if (need > 0)
                result[id] = need;
        }

        return result;
    }
}
