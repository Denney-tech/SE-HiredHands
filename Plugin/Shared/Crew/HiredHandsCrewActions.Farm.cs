using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.SessionComponents;
using Sandbox.ModAPI;
using Shared.Plugin;
using SpaceEngineers.Game.Definitions;
using SpaceEngineers.Game.EntityComponents.Blocks;
using SpaceEngineers.Game.EntityComponents.GameLogic;
using VRage;
using VRage.Game;
using VRage.Game.AI;
using VRage.ObjectBuilders;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// A farmer on Duty (Phase 13; user, 2026-12-03 and 2026-12-05). It claims the nearest farm plots of its post's grid
/// group, up to its tier's count (other farmers' plots aside), harvests what is grown with its tier's bonus and clears
/// dead plants ("harvested", "crops-died"), plants the empty ones with the crop <see cref="Farming.PickCrop"/> picks,
/// fetching seeds from the stores ("no-seeds" when there are none), empties algae farms, and stores the harvest
/// ("hauled"). Its plots grow faster while it is on Duty and they are watered; a dry one with a live plant is reported
/// ("thirsty-crops"). An Agronomist also queues seed recipes at a Food Processor from produce, keeping some back for the
/// chef ("queued").
/// </summary>
public partial class HiredHandsCrewActions
{
    private enum PlotWork
    {
        None,
        Harvest,
        Plant,
        Empty,
    }

    /// <summary>How often the plots are looked over while there is nothing to do.</summary>
    private const double FarmCheckSeconds = 5;

    /// <summary>How long a farmer's claim on its plots holds without being renewed.</summary>
    private const double PlotClaimSeconds = 30;

    /// <summary>An algae farm is emptied once this full.</summary>
    private const double AlgaeEmptyRatio = 0.5;

    private static readonly FieldInfo HealthSyncField = typeof(MyFarmPlotLogic).GetField("m_plantHealthSync", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly MethodInfo TemperatureMethod = typeof(MyFarmPlotLogic).GetMethod("GetTemperatureAtPlot", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo GrowthRemainingField = typeof(MyFarmPlotLogic).GetField("m_plantGrowthTimeRemainingInFrames", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>Who holds each plot: plot block id to the farmer's identity, and when it was last renewed.</summary>
    private static readonly Dictionary<long, KeyValuePair<long, double>> s_plotClaims = new();

    private static List<Crop> s_crops;

    /// <summary>Seed id to the Food Processor blueprint that makes it from produce.</summary>
    private static Dictionary<MyDefinitionId, MyBlueprintDefinitionBase> s_seedBlueprints;

    private List<MyTerminalBlock> m_plots = new();

    private double m_plotsAt = double.NegativeInfinity;

    private double m_lastBoost = double.NegativeInfinity;

    private double m_nextFarmCheck;

    private MyTerminalBlock m_plotBlock;

    private PlotWork m_plotWork;

    private Crop m_plantCrop;

    private bool m_farmWorkLeft;

    private Crop m_seedCrop;

    private int m_seedRuns;

    /// <summary>Whether seeds of some crop are queued at a processor of the group: they are on their way.</summary>
    private bool m_seedsQueued;

    private readonly Dictionary<MyDefinitionId, int> m_harvested = new();

    /// <summary>The crops of the loaded seeds (mods' seeds too), read once.</summary>
    internal static List<Crop> Crops()
    {
        if (s_crops != null)
            return s_crops;
        s_crops = MyDefinitionManager.Static.GetPhysicalItemDefinitions().OfType<MySeedItemDefinition>()
            .Select(d => new Crop
            {
                Seed = d.Id.ToString(),
                Produce = ((MyDefinitionId)d.OutputItemDefinitionId).ToString(),
                MinYield = d.MinimumOutput,
                MaxYield = d.MaximumOutput,
            })
            .ToList();
        return s_crops;
    }

    private static Dictionary<MyDefinitionId, MyBlueprintDefinitionBase> SeedBlueprints()
    {
        if (s_seedBlueprints != null)
            return s_seedBlueprints;
        var seeds = new HashSet<string>(Crops().Select(c => c.Seed));
        s_seedBlueprints = new Dictionary<MyDefinitionId, MyBlueprintDefinitionBase>();
        foreach (var assembler in MyDefinitionManager.Static.GetAllDefinitions().OfType<MyAssemblerDefinition>())
        {
            if (assembler.BlueprintClasses == null)
                continue;
            foreach (var blueprint in assembler.BlueprintClasses.SelectMany(c => c))
            {
                if (blueprint?.Results == null || blueprint.Results.Length != 1 || blueprint.Prerequisites == null || blueprint.Prerequisites.Length != 1)
                    continue;
                var seed = blueprint.Results[0].Id;
                if (seeds.Contains(seed.ToString()) && !s_seedBlueprints.ContainsKey(seed))
                    s_seedBlueprints[seed] = blueprint;
            }
        }

        return s_seedBlueprints;
    }

    internal static MyFarmPlotLogic PlotLogic(MyTerminalBlock block)
    {
        return block != null && !block.MarkedForClose && block.Components.TryGet<MyFarmPlotLogic>(out var plot) ? plot : null;
    }

    private static bool IsAlgaeFarm(MyTerminalBlock block) => block != null && block.Components.Has<MySolarFoodGenerator>();

    /// <summary>The plots this farmer holds (nearest its post first, up to its tier's count, none another farmer holds),
    /// renewed every 5 s; its claim is kept in <see cref="s_plotClaims"/>.</summary>
    private List<MyTerminalBlock> ClaimedPlots(Assignment a, MyCubeGrid home)
    {
        if (Now - m_plotsAt < FarmCheckSeconds)
            return m_plots;
        m_plotsAt = Now;
        var post = MyEntities.GetEntityById(a.PostId) as MyCubeBlock;
        var from = post?.PositionComp.GetPosition() ?? home.PositionComp.GetPosition();
        var all = MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home)
            .SelectMany(g => g.GetFatBlocks().OfType<MyTerminalBlock>())
            .Where(b => b.IsFunctional && PlotLogic(b) != null && (b.OwnerId == 0 || b.HasPlayerAccess(a.IdentityId)))
            .OrderBy(b => Vector3D.DistanceSquared(b.PositionComp.GetPosition(), from))
            .ToList();
        var held = new HashSet<long>();
        foreach (var kv in s_plotClaims)
        {
            if (kv.Value.Key != a.IdentityId && Now - kv.Value.Value < PlotClaimSeconds && CrewRegistry.All.Any(x => x.IdentityId == kv.Value.Key))
                held.Add(kv.Key);
        }

        var ids = Farming.Claim(all.Select(b => b.EntityId).ToList(), held, a.Plots);
        foreach (var id in s_plotClaims.Where(kv => kv.Value.Key == a.IdentityId).Select(kv => kv.Key).ToList())
            s_plotClaims.Remove(id);
        foreach (var id in ids)
            s_plotClaims[id] = new KeyValuePair<long, double>(a.IdentityId, Now);
        m_plots = all.Where(b => ids.Contains(b.EntityId)).ToList();
        return m_plots;
    }

    /// <summary>
    /// Its plots grow faster than the game's pace while it is on Duty (its tier's <see cref="Assignment.GrowthPercent"/>):
    /// the extra frames come off each watered, growing plant's timer, never past the game's own last step (which rolls
    /// the harvest).
    /// </summary>
    private void BoostGrowth(Assignment a, List<MyTerminalBlock> plots)
    {
        double elapsed = Now - m_lastBoost;
        m_lastBoost = Now;
        if (GrowthRemainingField == null || a.GrowthPercent <= 100 || elapsed <= 0 || elapsed > 30)
            return;
        float extra = Farming.ExtraGrowthFrames(a.GrowthPercent, (float)(elapsed * 60));
        foreach (var block in plots)
        {
            var plot = PlotLogic(block);
            if (plot == null || !plot.IsPlantPlanted || !plot.IsAlive || plot.IsPlantFullyGrown || !Watered(block))
                continue;
            float left = (float)GrowthRemainingField.GetValue(plot);
            if (left > 1)
                GrowthRemainingField.SetValue(plot, Math.Max(1f, left - extra));
        }
    }

    /// <summary>The plant's health (0-100), read from the plot; 100 when it can't be read, so nothing waits on it.</summary>
    private static float PlantHealth(MyFarmPlotLogic plot)
    {
        var sync = HealthSyncField?.GetValue(plot);
        return sync?.GetType().GetProperty("Value")?.GetValue(sync) is float health ? health : 100f;
    }

    /// <summary>Whether the plant heals now, as the game's update has it: watered, and no extreme heat or cold at the plot
    /// (an airtight room with oxygen tempers the outside).</summary>
    private static bool Healing(MyTerminalBlock block, MyFarmPlotLogic plot)
    {
        if (!Watered(block))
            return false;
        if (TemperatureMethod?.Invoke(plot, null) is not float temperature)
            return true;
        var level = MySectorWeatherComponent.TemperatureToLevel(temperature);
        return level != MyTemperatureLevel.ExtremeFreeze && level != MyTemperatureLevel.ExtremeHot;
    }

    /// <summary>A grown or dead plant to harvest now: a grown one below full health that is healing waits
    /// (<see cref="Farming.WaitToHeal"/>).</summary>
    private static bool HarvestNow(MyTerminalBlock block, MyFarmPlotLogic plot)
    {
        return plot.IsPlantPlanted && plot.IsHarvestable && !Farming.WaitToHeal(plot.IsPlantFullyGrown, plot.IsAlive, PlantHealth(plot), Healing(block, plot));
    }

    private static bool Watered(MyTerminalBlock block)
    {
        return block.Components.TryGet<IMyResourceStorageComponent>(out var water) && water.FilledRatio > 0;
    }

    /// <summary>
    /// Picks the next plot job: a grown or dead plant to harvest, an algae farm half full, else an empty plot to plant
    /// with the crop <see cref="Farming.PickCrop"/> picks from the stores and what the farmer carries. Says
    /// "thirsty-crops" for a dry plot with a live plant and "no-seeds" for empty plots with nothing to plant. Fails with
    /// nothing to do, and then waits before looking again.
    /// </summary>
    [MyBehaviorTreeAction("HH_PickPlot", ReturnsRunning = false)]
    protected MyBehaviorTreeState PickPlot()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || a.Role != CrewRole.Farmer || character == null || HomeGrid(a) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        var plots = ClaimedPlots(a, home);
        BoostGrowth(a, plots);
        if (m_plotWork != PlotWork.None && StillPlotWork())
            return MyBehaviorTreeState.SUCCESS;
        m_plotWork = PlotWork.None;
        m_plotBlock = null;
        m_plantCrop = null;
        m_farmWorkLeft = false;
        if (Now < m_nextFarmCheck || PackFull(character))
            return MyBehaviorTreeState.FAILURE;

        var at = character.PositionComp.GetPosition();
        var empty = new List<MyTerminalBlock>();
        foreach (var block in plots.OrderBy(b => Vector3D.DistanceSquared(b.PositionComp.GetPosition(), at)))
        {
            var plot = PlotLogic(block);
            if (plot == null)
                continue;
            if (HarvestNow(block, plot))
            {
                Choose(block, PlotWork.Harvest);
                return MyBehaviorTreeState.SUCCESS;
            }

            if (!plot.IsPlantPlanted)
                empty.Add(block);
            else if (plot.IsAlive && !Watered(block))
                ReportOnce(a, "thirsty-crops", block.DisplayNameText);
            else
                CrewRegistry.ForgetReports(a.IdentityId, "thirsty-crops:" + block.DisplayNameText);
        }

        var algae = MyCubeGridGroups.Static.Mechanical.GetGroupNodes(home)
            .SelectMany(g => g.GetFatBlocks().OfType<MyTerminalBlock>())
            .Where(b => b.IsFunctional && IsAlgaeFarm(b) && b.GetInventory() is { } inv && (double)inv.CurrentVolume >= AlgaeEmptyRatio * (double)inv.MaxVolume
                && (b.OwnerId == 0 || b.HasPlayerAccess(a.IdentityId)))
            .OrderBy(b => Vector3D.DistanceSquared(b.PositionComp.GetPosition(), at))
            .FirstOrDefault();
        if (algae != null)
        {
            Choose(algae, PlotWork.Empty);
            return MyBehaviorTreeState.SUCCESS;
        }

        if (empty.Count > 0)
        {
            int perPlot = Math.Max(1, PlotLogic(empty[0]).AmountOfSeedsRequired);
            var crop = Farming.PickCrop(Crops(), Farming.Demand(Recipes()), Stocks(a, home, character), Growing(plots), a.Crop, perPlot);
            if (crop != null)
            {
                m_plantCrop = crop;
                Choose(empty[0], PlotWork.Plant);
                CrewRegistry.ForgetReports(a.IdentityId, "no-seeds:");
                return MyBehaviorTreeState.SUCCESS;
            }

            if (!a.Plans || (PickSeedRun(a, home, character, empty.Count, perPlot) == null && !m_seedsQueued))
                ReportOnce(a, "no-seeds", string.Empty);
        }

        m_nextFarmCheck = Now + FarmCheckSeconds;
        return MyBehaviorTreeState.FAILURE;
    }

    private void Choose(MyTerminalBlock block, PlotWork work)
    {
        m_plotBlock = block;
        m_plotWork = work;
        m_farmWorkLeft = true;
    }

    /// <summary>Whether the picked job still needs doing.</summary>
    private bool StillPlotWork()
    {
        if (m_plotBlock == null || m_plotBlock.MarkedForClose || !m_plotBlock.IsFunctional)
            return false;
        switch (m_plotWork)
        {
            case PlotWork.Harvest:
                return PlotLogic(m_plotBlock) is { } h && HarvestNow(m_plotBlock, h);
            case PlotWork.Plant:
                return PlotLogic(m_plotBlock) is { } p && !p.IsPlantPlanted && m_plantCrop != null;
            case PlotWork.Empty:
                return m_plotBlock.GetInventory() is { } inv && inv.GetItemsCount() > 0;
            default:
                return false;
        }
    }

    /// <summary>Seeds and produce by id: the stores of the group and what the farmer carries.</summary>
    private static Dictionary<string, int> Stocks(Assignment a, MyCubeGrid home, MyCharacter character)
    {
        var stocks = new Dictionary<string, int>();
        void Add(MyInventory inventory)
        {
            if (inventory == null)
                return;
            foreach (var item in inventory.GetItems())
            {
                string id = item.Content.GetId().ToString();
                stocks.TryGetValue(id, out var n);
                stocks[id] = n + (int)item.Amount;
            }
        }

        foreach (var s in CrewInventory.Sources(home, a.IdentityId))
            Add(CrewInventory.InventoryOf(s));
        Add(character.GetInventory());
        return stocks;
    }

    /// <summary>The produce growing on the plots, by id: what each plant is expected to give.</summary>
    private static Dictionary<string, int> Growing(List<MyTerminalBlock> plots)
    {
        var growing = new Dictionary<string, int>();
        foreach (var block in plots)
        {
            var plot = PlotLogic(block);
            if (plot == null || !plot.IsPlantPlanted || !plot.IsAlive)
                continue;
            string id = plot.OutputItem.ToString();
            var crop = Crops().FirstOrDefault(c => c.Produce == id);
            growing.TryGetValue(id, out var n);
            growing[id] = n + Farming.ExpectedYield(crop, 0);
        }

        return growing;
    }

    /// <summary>Whether it lacks the seeds for the plot it is to plant.</summary>
    [MyBehaviorTreeAction("HH_NeedsSeeds", ReturnsRunning = false)]
    protected MyBehaviorTreeState NeedsSeeds()
    {
        var character = Bot?.HumanoidEntity;
        if (character == null || m_plotWork != PlotWork.Plant || m_plantCrop == null || PlotLogic(m_plotBlock) is not { } plot)
            return MyBehaviorTreeState.FAILURE;
        return CrewInventory.Count(character.GetInventory(), MyDefinitionId.Parse(m_plantCrop.Seed)) < Math.Max(1, plot.AmountOfSeedsRequired)
            ? MyBehaviorTreeState.SUCCESS
            : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Aims the walk at the nearest store holding the seeds.</summary>
    [MyBehaviorTreeAction("HH_TargetSeedSource", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetSeedSource()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_plantCrop == null || HomeGrid(a) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        var seed = MyDefinitionId.Parse(m_plantCrop.Seed);
        return AimAtStore(CrewInventory.Nearest(CrewInventory.Sources(home, a.IdentityId), character.PositionComp.GetPosition(),
            s => CrewInventory.Count(CrewInventory.InventoryOf(s), seed) > 0));
    }

    /// <summary>Takes the seeds for its empty plots of that crop (at least one plot's) from the store in reach.</summary>
    [MyBehaviorTreeAction("HH_TakeSeeds", ReturnsRunning = false)]
    protected MyBehaviorTreeState TakeSeeds()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_plantCrop == null || m_store == null || AtStore() != MyBehaviorTreeState.SUCCESS)
            return MyBehaviorTreeState.FAILURE;
        int perPlot = Math.Max(1, PlotLogic(m_plotBlock)?.AmountOfSeedsRequired ?? 1);
        int empty = Math.Max(1, m_plots.Count(b => PlotLogic(b) is { } p && !p.IsPlantPlanted));
        var seed = MyDefinitionId.Parse(m_plantCrop.Seed);
        int want = (empty * perPlot) - CrewInventory.Count(character.GetInventory(), seed);
        int taken = CrewInventory.Move(CrewInventory.InventoryOf(m_store), character.GetInventory(), seed, want);
        m_store = null;
        return taken > 0 ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Aims the walk at the plot (or algae farm) picked.</summary>
    [MyBehaviorTreeAction("HH_TargetPlot", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetPlot()
    {
        return m_plotWork == PlotWork.None || m_plotBlock == null ? MyBehaviorTreeState.FAILURE : AimAtStore(m_plotBlock);
    }

    /// <summary>
    /// Works the plot in reach: harvests into its own inventory with its tier's bonus ("harvested"), or clears a dead
    /// plant ("crops-died"); plants the crop, taking the seeds as a player's planting does; or empties the algae farm.
    /// </summary>
    [MyBehaviorTreeAction("HH_Tend", ReturnsRunning = false)]
    protected MyBehaviorTreeState Tend()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        var inventory = character?.GetInventory();
        if (a == null || inventory == null || m_plotBlock == null || m_store != m_plotBlock || AtStore() != MyBehaviorTreeState.SUCCESS || !StillPlotWork())
            return MyBehaviorTreeState.FAILURE;
        var block = m_plotBlock;
        var work = m_plotWork;
        m_plotWork = PlotWork.None;
        m_store = null;
        switch (work)
        {
            case PlotWork.Harvest:
                return HarvestPlot(a, block, inventory);
            case PlotWork.Plant:
                return PlantPlot(a, block, inventory);
            case PlotWork.Empty:
                var taken = new Dictionary<MyDefinitionId, int>();
                var from = block.GetInventory();
                foreach (var item in from.GetItems().ToList())
                {
                    var id = item.Content.GetId();
                    int n = CrewInventory.Move(from, inventory, id, (int)item.Amount);
                    if (n > 0)
                        Note(taken, id, n);
                }

                foreach (var kv in taken)
                    Note(m_harvested, kv.Key, kv.Value);
                return taken.Count > 0 ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
            default:
                return MyBehaviorTreeState.FAILURE;
        }
    }

    private MyBehaviorTreeState HarvestPlot(Assignment a, MyTerminalBlock block, MyInventory inventory)
    {
        var plot = PlotLogic(block);
        bool alive = plot.IsAlive;
        var produce = plot.OutputItem;
        int amount = plot.OutputItemAmount;
        int before = CrewInventory.Count(inventory, produce);
        if (!plot.Harvest(inventory, true))
            return MyBehaviorTreeState.FAILURE;
        if (!alive)
        {
            ModLink.SendEvent(a.IdentityId, "crops-died", block.DisplayNameText);
            return MyBehaviorTreeState.SUCCESS;
        }

        int got = CrewInventory.Count(inventory, produce) - before;
        int extra = Math.Min(Farming.Yield(amount, a.BonusYield, true) - amount, CrewInventory.Fits(inventory, produce));
        if (extra > 0)
            inventory.AddItems((MyFixedPoint)extra, MyObjectBuilderSerializer.CreateNewObject(produce));
        Note(m_harvested, produce, got + Math.Max(0, extra));
        ModLink.SendEvent(a.IdentityId, "harvested", CrewInventory.Describe(new Dictionary<MyDefinitionId, int> { { produce, got + Math.Max(0, extra) } }));
        return MyBehaviorTreeState.SUCCESS;
    }

    private MyBehaviorTreeState PlantPlot(Assignment a, MyTerminalBlock block, MyInventory inventory)
    {
        var plot = PlotLogic(block);
        var seed = MyDefinitionId.Parse(m_plantCrop.Seed);
        int need = Math.Max(1, plot.AmountOfSeedsRequired);
        m_plantCrop = null;
        if (CrewInventory.Count(inventory, seed) < need || !plot.PlantSeed(seed))
            return MyBehaviorTreeState.FAILURE;
        inventory.RemoveItemsOfType((MyFixedPoint)need, seed);
        Common.Logger.Info($"Crew {a.CrewId}: planted {seed.SubtypeName} in {block.DisplayNameText}");
        return MyBehaviorTreeState.SUCCESS;
    }

    private static void Note(Dictionary<MyDefinitionId, int> d, MyDefinitionId id, int n)
    {
        d.TryGetValue(id, out var had);
        d[id] = had + n;
    }

    /// <summary>Whether it carries a harvest to store: its pack is full, or there is nothing left to tend.</summary>
    [MyBehaviorTreeAction("HH_HasHarvest", ReturnsRunning = false)]
    protected MyBehaviorTreeState HasHarvest()
    {
        var character = Bot?.HumanoidEntity;
        if (character == null || m_harvested.Count == 0)
            return MyBehaviorTreeState.FAILURE;
        var inventory = character.GetInventory();
        foreach (var id in m_harvested.Keys.ToList())
            m_harvested[id] = Math.Min(m_harvested[id], CrewInventory.Count(inventory, id));
        foreach (var id in m_harvested.Where(kv => kv.Value <= 0).Select(kv => kv.Key).ToList())
            m_harvested.Remove(id);
        if (m_harvested.Count == 0)
            return MyBehaviorTreeState.FAILURE;
        return PackFull(character) || !m_farmWorkLeft ? MyBehaviorTreeState.SUCCESS : MyBehaviorTreeState.FAILURE;
    }

    /// <summary>Aims the walk at the nearest cargo that takes the harvest.</summary>
    [MyBehaviorTreeAction("HH_TargetHarvestStore", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetHarvestStore()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_harvested.Count == 0 || HomeGrid(a) is not MyCubeGrid home)
            return MyBehaviorTreeState.FAILURE;
        var ids = m_harvested.Keys.ToList();
        return AimAtStore(CrewInventory.Nearest(CrewInventory.Stores(home, a.IdentityId), character.PositionComp.GetPosition(),
            s => ids.Any(id => CrewInventory.Fits(CrewInventory.InventoryOf(s), id) > 0)));
    }

    /// <summary>Puts the harvest into the store in reach ("hauled").</summary>
    [MyBehaviorTreeAction("HH_StoreHarvest", ReturnsRunning = false)]
    protected MyBehaviorTreeState StoreHarvest()
    {
        var a = Assignment;
        var character = Bot?.HumanoidEntity;
        if (a == null || character == null || m_store == null || AtStore() != MyBehaviorTreeState.SUCCESS)
            return MyBehaviorTreeState.FAILURE;
        var to = CrewInventory.InventoryOf(m_store);
        var moved = new Dictionary<MyDefinitionId, int>();
        foreach (var kv in m_harvested.ToList())
        {
            int n = CrewInventory.Move(character.GetInventory(), to, kv.Key, kv.Value);
            if (n > 0)
                moved[kv.Key] = n;
            if (n >= kv.Value)
                m_harvested.Remove(kv.Key);
            else
                m_harvested[kv.Key] = kv.Value - n;
        }

        m_store = null;
        if (moved.Count == 0)
            return MyBehaviorTreeState.FAILURE;
        ModLink.SendEvent(a.IdentityId, FieldRules.HauledEvent, CrewInventory.Describe(moved));
        return MyBehaviorTreeState.SUCCESS;
    }

    /// <summary>
    /// The crop an Agronomist makes seeds of, or null: of the crops by least cover (<see cref="Farming.PickCrop"/>'s
    /// order, the farmer's own crop only when set), the first that <see cref="Farming.SeedsToMake"/> gives runs for, with
    /// a Food Processor of the group that makes its seed.
    /// </summary>
    private Crop PickSeedRun(Assignment a, MyCubeGrid home, MyCharacter character, int emptyPlots, int perPlot)
    {
        m_seedCrop = null;
        m_seedRuns = 0;
        var stocks = Stocks(a, home, character);
        var queued = new Dictionary<MyDefinitionId, int>();
        foreach (var assembler in CrewInventory.Assemblers(home, a.IdentityId))
        {
            foreach (var q in assembler.Queue)
            {
                if (q.Blueprint?.Results != null && q.Blueprint.Results.Length == 1)
                    Note(queued, q.Blueprint.Results[0].Id, (int)q.Amount);
            }
        }

        m_seedsQueued = queued.Any(kv => kv.Value > 0 && Crops().Any(c => c.Seed == kv.Key.ToString()));

        // Every crop as if it had seeds, so PickCrop's order is the order to make them in.
        var pretend = new Dictionary<string, int>(stocks);
        var left = Crops().ToList();
        var demand = Farming.Demand(Recipes());
        while (left.Count > 0)
        {
            foreach (var c in left)
                pretend[c.Seed] = Math.Max(perPlot, stocks.TryGetValue(c.Seed, out var s) ? s : 0);
            var crop = Farming.PickCrop(left, demand, pretend, new Dictionary<string, int>(), a.Crop, perPlot);
            if (crop == null)
                break;
            left.Remove(crop);
            var seed = MyDefinitionId.Parse(crop.Seed);
            stocks.TryGetValue(crop.Seed, out var stored);
            stocks.TryGetValue(crop.Produce, out var produce);
            queued.TryGetValue(seed, out var inQueue);
            int runs = Farming.SeedsToMake(emptyPlots, perPlot, stored, inQueue, produce);
            if (runs > 0 && SeedBlueprints().TryGetValue(seed, out var blueprint) && SeedProcessor(a, home, blueprint) != null)
            {
                m_seedCrop = crop;
                m_seedRuns = runs;
                return crop;
            }
        }

        return null;
    }

    private static MyAssembler SeedProcessor(Assignment a, MyCubeGrid home, MyBlueprintDefinitionBase blueprint)
    {
        return CrewInventory.Assemblers(home, a.IdentityId).FirstOrDefault(p => p.CanUseBlueprint(blueprint) && p.HasPlayerAccess(a.IdentityId));
    }

    /// <summary>An Agronomist with seed runs to queue aims the walk at the Food Processor that makes them.</summary>
    [MyBehaviorTreeAction("HH_TargetSeedProcessor", ReturnsRunning = false)]
    protected MyBehaviorTreeState TargetSeedProcessor()
    {
        var a = Assignment;
        if (a == null || !a.Plans || m_seedCrop == null || m_seedRuns <= 0 || HomeGrid(a) is not MyCubeGrid home
            || !SeedBlueprints().TryGetValue(MyDefinitionId.Parse(m_seedCrop.Seed), out var blueprint))
            return MyBehaviorTreeState.FAILURE;
        return AimAtStore(SeedProcessor(a, home, blueprint));
    }

    /// <summary>Queues the seed runs at the processor in reach ("queued"); it draws the produce through its conveyors.</summary>
    [MyBehaviorTreeAction("HH_QueueSeeds", ReturnsRunning = false)]
    protected MyBehaviorTreeState QueueSeeds()
    {
        var a = Assignment;
        if (a == null || m_seedCrop == null || m_store is not MyAssembler processor || AtStore() != MyBehaviorTreeState.SUCCESS
            || !SeedBlueprints().TryGetValue(MyDefinitionId.Parse(m_seedCrop.Seed), out var blueprint))
            return MyBehaviorTreeState.FAILURE;
        processor.AddQueueItemRequest(blueprint, (MyFixedPoint)m_seedRuns);
        ModLink.SendEvent(a.IdentityId, "queued", Farming.CropName(m_seedCrop.Seed) + " seeds x" + m_seedRuns + " at " + processor.DisplayNameText);
        CrewRegistry.ForgetReports(a.IdentityId, "no-seeds:");
        m_store = null;
        m_seedCrop = null;
        m_seedRuns = 0;
        m_nextFarmCheck = Now + FarmCheckSeconds;
        return MyBehaviorTreeState.SUCCESS;
    }
}
