# Farming research (Phase 13, 2026-12-03; decompiled 1.211)

Engine facts for the Farmer role, and the food chain the Chef (Phase 12) cooks from. Sources: `MyFarmPlotLogic`,
`MyFarmPlotLogicDefinition`, `MyUseObjectFarmPlot`, `MyCollector`, `MyForageableEntity`, `EntityComponents.sbc`,
`CubeBlocks_Production.sbc`, `PhysicalItems_Food.sbc`, `Blueprints_Food.sbc`.

## Blocks
- **Farm Plot** (`LargeBlockFarmPlot`, a functional block with `MyFarmPlotLogic`): one plant at a time; 0.02 MW;
  stores water (`GasProperties/Water`, capacity 180, kept between 55% and 100%) from its conveyors.
- **Irrigation System** (`OxygenGenerator/IrrigationSystem`): turns ice into water (10 ice/s, 1:1, 0.25 MW) for the
  conveyor network. It is an O2/H2 generator type, so the quartermaster's generator stocking already feeds it ice.
- **Algae Farm** (`LargeBlockAlgaeFarm`): grows Algae by itself in sunlight (`SolarFoodGenerator`, one every 180 s)
  into a 0.06 m³ inventory the conveyors can pull from. Nothing to plant.
- **Food Processor** (Assembler type): meal recipes (below) and seed recipes (one produce makes one seed of it).

## Growing (`UpdateAfterSimulation100`, server only)
- **No light needed.** A plant needs water, power and a tolerable temperature. Nothing else.
- **Water:** each 100 frames the plot uses `PlantWaterConsumptionPerMinute` (10 by default) × seeds × the seed's
  `WaterConsumptionMultiplier` (fully grown: × 0.1) from its storage. With none, the plant loses
  `DamagePerMinuteWithoutWater` (10) health per minute and stops growing.
- **Temperature:** extreme freeze or heat costs 50 health per 3 s. An airtight room with oxygen moderates the
  outside temperature (`GetTemperatureAtPlot`).
- **Health** recovers by the seed's `HealthRecoveryRate` while watered. A plant at 0 is dead
  (cause: `LowWater`, `TemperatureExposure`); a dead plant is "harvestable" only to clear it.
- **Growth time:** `PlantGrowthMinutes` (20 in vanilla) × the seed's `GrowthTimeMultiplier`: mushrooms 12 min,
  vegetables 20, grain 30, fruit 35.
- **Yield:** 2-4 of the seed's produce (random at full growth) × `SeedsRequired` (1) when health is 100 at harvest,
  else `MinimumOutput` (2).
- Seeds allowed: `SeedItem/Fruit`, `Grain`, `Mushrooms`, `Vegetables` (the definition's whitelist; mods can add
  seeds and plots).

## Server calls (ModAPI `Sandbox.ModAPI.IMyFarmPlotLogic`, from the block's components)
- `PlantSeed(seedId)`: plants and starts growing; it does **not** take the seed, so the caller removes
  `AmountOfSeedsRequired` from the planter's inventory (as the player's `PlantSeed_Server` does).
- `Harvest(inventory, removeDeadPlant)`: puts the produce into any inventory if it fits, and clears the plot; a
  dead plant is cleared and gives nothing.
- `RemovePlant(playEffects)`.
- State: `IsPlantPlanted`, `IsAlive`, `IsPlantFullyGrown`, `IsHarvestable`, `OutputItem`, `OutputItemAmount`,
  `AmountOfSeedsRequired`. The water level is the block's `IMyResourceStorageComponent.FilledRatio`.
- A player does the same through `MyUseObjectFarmPlot` (keys Harvest and Plant, or the plant management screen),
  which call `HarvestIntoPlayersInventory_Server` and `PlantSeed_Server`. The crew's way is the server calls above
  while standing at the plot, as the engineer welds and the miner picks up.
- **Collectors** already harvest a harvestable plot in front of them into their own inventory, dead plants
  included (`MyCollector`): a player's automation the farmer should leave alone.

## Food chain (`Blueprints_Food.sbc`, 8 s each at a Food Processor)
- Produce: Grain, Vegetables, Fruit, Mushrooms from plots; Algae from algae farms; raw mammal and insect meat from
  hunting (cooked 1:1).
- Meals by input:
  - Kelp Crisp: 4 algae;
  - Fruit Bar, Garden Slaw, Red Pellets, Chili, Flatbread, Fruit Pastry, Curry: grain, vegetables and fruit only;
  - Veggie Burger, Dumplings, Spaghetti: these add mushrooms;
  - Ramen: algae;
  - Green Pellets, Frontier Stew, Seared Sabiroid: insect meat;
  - Lasagna, Burrito, Steak Dinner: mammal meat.
- Seeds: 1 Fruit, Grain or Vegetables makes 1 seed of it; 1 Mushrooms makes 1 spore. So a farm keeps itself going
  by setting a little produce aside.

## Wild food
- `MyForageableEntity` (planet bushes and the like, `Forageable` environment items) gives food when foraged
  (`Forage(collectorId)`); a squad farmer could forage on planets as a field job.

## Proposal (decisions on the card)
- **Farmer** (ninth role, support with a pistol). Posts: a farm plot or an irrigation system; it tends every
  functional faction farm plot on its post grid's group.
- On Duty it walks the plots:
  - harvests what is grown, and clears dead plants, into its own inventory;
  - plants an empty plot from seeds in the stores, taking the seed as a player's planting does;
  - carries produce to a cargo container or the Food Processor's input;
  - reports plots without water, power or a safe temperature ("thirsty-crops", "crops-died") and keeps the
    irrigation system's ice topped up from the stores, overlapping the quartermaster;
  - empties algae farms into stores.
- **Seeds:** with fewer seeds than empty plots in reach, it queues seed recipes at a Food Processor from produce,
  keeping enough back for the chef. This is the engineer's parts run.
- **What to plant:** balanced for the meals the chef can cook from the faction's stocks, with an override like the
  miner's ore (a crop picked on the crew screen or with `/hh plant <crop>` aimed at its grid).
- **The chef** (Phase 12) cooks what the farmer grows. Both draw on the same recipes, read from the blueprints
  (mods' recipes and crops count).
- **Squads** (later): foraging wild plants on planets as a fourth field job.
