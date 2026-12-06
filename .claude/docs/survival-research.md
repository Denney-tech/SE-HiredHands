# Survival research (Phase 11, decompiled 1.211, 2026-11-28)

What the game does for a player's six needs, and what Hired Hands reuses for crew. DESIGN.md "Survival" is the
current truth for what the mod and plugin do; this file keeps the engine facts behind it.

## Stats and scripts
- The player's stat component is `Default_Astronaut` (EntityComponents.sbc): `SpaceCharacterHealth`,
  `SpaceCharacterRadiation`, `SpaceCharacterRadiationImmunity`, `SpaceCharacterFood`; scripts `SpaceStatEffect`,
  `RadiationStat`, `FoodStat`. The NPC component `NPC_Character` has Health and `SpaceStatEffect` only.
- Stats are keyed by their `Name` ("Health", "Food", "Radiation", "RadiationImmunity"), so a copy with another
  subtype works with the same scripts. `MyConsumableItemDefinition` looks the immunity stat up by subtype
  (`SpaceCharacterRadiationImmunity`), so the crew suits use that one unchanged.
- None of the scripts check for players:
  - `MyFoodStat`: decays food by `DecayRate × FoodConsumptionRate` (0 turns hunger off), skips a character in a cryo
    chamber, slows it below 20%, damages at 0.
  - `MyRadiationStat`: damage from `CriticalLevel` 0.745 up, decays while not exposed (`DecayWhenNotAffected`).
  - `MySpaceStatEffect`: regenerates health up to 70 (absolute, `MAX_REGEN_HEALTH_RATIO × 100`) when `EnableOxygen`
    and `AutoHealing` are on and `max(environment O2, suit O2)` (with pressurization) is above 0.75.
- `ReducedOnSpawnValue` (health 25, food 20) applies on `OnAddedToContainer` when `EnableReducedStatsOnRespawn` is on,
  at every body creation; the crew suits keep it (user 2026-11-28: like players). The battery's `ReducedEnergyOnSpawn`
  (0.2) applies in `MyBattery` under the same setting unless spawned in a cockpit.
- Mod whitelist (MDK2 probe, 2026-11-28): `MyInventory.ConsumeItem` (on the server it invokes the consume event
  locally, so the permission check passes), `MyCharacterStatComponent` stats and `TryGetScript<MySpaceStatEffect>`,
  `HasAnyComsumableEffect`, `MyConsumableItemDefinition.Stats`, `MyCharacterDefinition`'s suit fields and the session
  settings are allowed; `MyRadiationStatDefinition` is not (use the default damage level). The mod can't set suit
  energy or gas.

## Suit (Characters.sbc against Characters_Npc.sbc)
- The NPC suit differs from the player's only in `UnlimitedSuitEnergy`, `Jetpack.UnlimitedPower`, no jetpack
  `FuelId` (battery) and `OxygenConsumption` 0.0 (player 0.063; tanks: oxygen 30, hydrogen 125).
- `MyBattery` and `MyJetpackThrustComponent` honour those flags. Energy is `RemainingCapacityByType(Electricity) / 1E-05`.
- Gas levels: `MyCharacterOxygenComponent.GetGasFillLevel` / `UpdateStoredGasLevel(ref id, level)`.

## Refills
- The suit's gas sink is the suit battery's resource sink. A life-support block (`MyLifeSupportingComponent.ProvideSupport`
  with `RefuelAllowed`) or any seat (`MyCockpit.AttachPilot`) connects it to the grid, which recharges the battery and
  refills O2/H2 from its conveyor network.
- Seats (user, 2026-12-03, confirmed in code): `AttachPilot` plugs the suit's sink into `MyShipController`'s
  `m_rechargeSocket` with the seat as `TemporaryConnectedEntity`. Electricity needs no conveyor, but gas groups are
  conveyor-bound (`MyResourceDistributorComponent.IsConveyorConnectionRequired`, `GetConveyorEndpointBlock` of the
  connected entity, `Reachable`). Every cockpit has a `MyMultilineConveyorEndpoint`, but a chair, couch or passenger
  seat has no ports, so it recharges energy only. A conveyored cockpit or cryopod refills O2/H2 too. Beds
  (`LargeBlockBed`, `HalfBed`, `InsetBed`) are `CryoChamber` blocks: they recharge energy, and `MyFoodStat.Decay`
  skips anyone whose `UsingEntity` is a `MyCryoChamber`, so beds and cryopods both stop hunger. Refill stations are MedicalRoom blocks with `HealingAllowed` false and
  `RefuelAllowed` true; survival kits always refuel; medical rooms heal and refuel by definition.
- Bottles: `RefillSuitGassesFromBottles` refills any character on the server from bottles in its inventory once a
  tank is below 50% (no player check).

## Items
- `MyInventory.InventoryConsumeItem_Implementation(amount, itemId, consumerEntityId)` is the server half of a player
  using an item: it refuses while a consumable effect works (`HasAnyComsumableEffect`, the breathable-air regeneration
  aside), plays the use sound, applies the battery and stat effects (`MyCharacterStatComponent.Consume`), removes
  the item and counts food eaten. It checks the event sender (`CheckCanAddItems`), so the plugin calls it inside
  `MyEventContext.Set(default, null, true)` (locally invoked).
- Effects are value × time as a share of the stat. Medkit health +25%, Powerkit `BatteryCharge` +25%, RadiationKit
  radiation −100% and immunity +100%.
- Vanilla food (PhysicalItems_Food.sbc): every meal also heals, +5% (drinks, fruit, vegetables, cooked meat, Kelp
  Crisp) or +10% (meal packs). Food runs from +3% (Clang Cola, Cosmic Coffee) to +100% (Seared Sabiroid, Steak
  Dinner, Banana Beef, Unknown, Clang Crunchies). No vanilla food lowers radiation. Raw meat and Expired Slop have
  negative food (health −40%, food −30%); Clang Crunchies health −20%, Hardtack −10%.

## Radiation
- `MyHazardExposureComponent` (session component, server only) holds the sources: planetary (by altitude band),
  weather, block, solar (when `SolarRadiationIntensity` > 0) and the weather health hazard. It returns early without
  `EnableRadiation`, and applies sources only to `GetOnlineHumanPlayers`: one player-source pair per frame, each
  every 100 frames, scaled by frames/60 when `IsExposureScalingNeeded`, ignored below
  `SourcesIgnoredExposureLowerThreshold` (private `m_exposureLowerThreshold`).
- The interfaces are public ModAPI: `IMyHazardExposureComponent.GetCurrentlyProcessedSources`, `IMyHazardSource`,
  `IMyHazardReceiver` (the character stat component). `CanBeAffected` is false in a pressurized cockpit or when the
  character's position is in an airtight room (`GasSystem.GetSafeOxygenBlock(position).Room.IsAirtight`).

## World settings
`EnableOxygen`, `EnableOxygenPressurization`, `AutoHealing`, `EnableJetpack`, `FoodConsumptionRate`,
`EnableRadiation`, `SolarRadiationIntensity`, `EnableReducedStatsOnRespawn`. The DS template "Empty World" (the
scenario world) has oxygen, pressurization, auto-healing, jetpack and radiation on, solar intensity 0 and food 0.

## Combat state
`MyCombatAstronautActions.m_targetLastSeenMs` (private) is when the bot last saw its target; the plugin counts a
bot as fighting for 10 s after.

## Cooking and farming (Phases 12 and 13)
- The Food Processor is an Assembler type (blueprint classes `FoodProcessorRations`, `FoodProcessorSeeds`;
  Blueprints_Food.sbc turns produce into meal packs).
- Kitchen decor: LargeBlockKitchen, LargeBlockInsetKitchen, the Contact pack's sink, oven, microwave, fridge, coffee
  machine.
- Farm plots run `MyFarmPlotLogic`; the server-side `IMyFarmPlotLogic.PlantSeed` and `Harvest(inventory)` exist.
  Growth needs (water or ice, light, seeds) are researched at the start of Phase 13.
