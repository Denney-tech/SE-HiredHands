# Helmetless crew: engine research (Phase 16, 2026-12-07)

Decompiled game 1.211 and the Workshop's Male character variety (2198705862, which the scenarios already load).
The plan's Phase 16 entry has the user's decisions; this file has the facts behind them.

## Breathing (`MyCharacterOxygenComponent.UpdateOxygen`, every 100 frames, server)
- The definition's `NeedsOxygen` seeds `NeedsOxygenFromSuit` (helmet open). With the helmet open the suit's own
  oxygen tank is never used (only `HelmetEnabled` draws on it), so bottles and refill blocks don't help.
- Where the air comes from, in order:
  - a **pressurized cockpit** the body sits in (`BlockDefinition.IsPressurized`): it breathes the seat's own
    `OxygenAmount` (survival mode only), `OxygenConsumptionRate` per update;
  - an **airtight room** of a grid around it with `OxygenAmount` above the rate: it breathes the room (and drains it);
  - a non-airtight room or open ground: the room's `EnvironmentOxygen`, else `MyOxygenProviderSystem.GetOxygenInPoint`.
- `GetOxygenInPoint` is planets only: air density × the planet's `OxygenDensity` × weather, 0 for unbreathable
  atmospheres and space. Rooms come from the grid's gas system (`GetSafeOxygenBlock(pos).Room`: `IsAirtight`,
  `OxygenLevel(gridSize)`, `Blocks`).
- **Damage:** air at or below `PressureLevelForLowDamage` (0.5 on every vanilla and variety suit) does 1 Asphyxia
  per update (~0.6 HP/s, about 2.8 min from 100 HP). No air at all does `DamageAmountAtZeroPressure` (7) per update
  (~4.2 HP/s: **about 24 s** from 100 HP). `EnableOxygen` off: no damage anywhere.
- Readable on a live body: `OxygenLevelAtCharacterLocation` and `EnvironmentOxygenLevel` (the update writes both).
  Before a spawn the plugin must work it out: the seat, else the grid room at the point, else the planet.
- `EnableOxygenPressurization` off: rooms hold no air, so only planet air and pressurized seats.

## Seats and cryo chambers
- Pressurized seats (vanilla): the cockpits with `IsPressurized` true (capacity 60: fighter, flush, industrial,
  closed sloped, cap and the large cockpit seat) and every cryo chamber (`LargeBlockCryoChamber`,
  `SmallBlockCryoChamber`, `LargeBlockCryoRoom`, `LargeBlockCryoLabVat`; capacity **1**). Beds, chairs, couches and
  passenger seats are not pressurized.
- A seat refills its oxygen from the conveyor network, from O2 bottles on the grid when below 20% with a pilot, and
  up to the planet's air at its position. A cryo chamber's 1 unit lasts about 16 updates (~26 s), so a cryo chamber
  keeps someone alive only with oxygen reachable over conveyors (the existing `SeatGivesGas` check), and power
  (`CanUse` refuses unpowered). A cockpit's 60 units last ~26 min without refill.
- A cryo chamber destroyed with someone inside kills them (`ComponentStack_IsFunctionalChanged`).

## Doors: the game's bots already open and close them
- Since 1.211 humanoid bots with `CanOpenDoors` (ours: true) walk routes through closed doors: the route marks every
  **enabled** door it crosses (`MyRDPath.DetectDoorsAlongPath`; hangar, sliding and advanced doors are all
  `MyDoorBase`), opens it within `DoorOpenDistance` (`SetOpenRequest`, access-checked: `AnyoneCanUse` or the
  owner's relation) and **closes the doors it opened** once past them, unless someone stands in the doorway
  (`MyPathSteering.CloseDoorsLeftBehind`). A door switched off is an obstacle on the navmesh, never opened.
- So walking crew already open airlock doors directly, past the buttons and timers. In a short airlock the outer
  door can open before the inner one has closed behind them, which briefly opens the base to vacuum. That matters to
  helmetless crew whoever does the walking.
- Closing a door from the plugin: the same `SetOpenRequest(false, identity)`; `IsDoorwayOccupied`-style care first.

## Buttons, timers, vents, sensors
- `MyButtonPanel.ActivateButton(index)` is the use event. Server side the plugin can do what it does with the bot's
  identity: `Toolbar.UpdateItemForIdentity`, the `IsEnabled` and group-access checks, `ActivateItemAtIndex`, then
  `PressButton` (fires the panel's own event, which event controllers and scripts hear).
- What a button does is readable: `MyToolbarItemTerminalBlock` (`BlockEntityId`, `ActionId` such as `Open`,
  `Open_On`, `Open_Off`, `TriggerNow`, `Start`, `Depressurize`) or `MyToolbarItemTerminalGroup` (a group, e.g. a
  hangar door group). Timers have their own toolbar, so a chain button → timer → doors and vent can be followed.
  A programmable-block `Run` is opaque.
- Busy signs for "don't press again": `IMyTimerBlock.IsCountingDown`, a vent's `Status` (`Pressurizing`,
  `Depressurizing`), a door's `IsOpening`/`Status` (opening or closing).
- Sensors detect bots as characters (`MySensorBlock`: `DetectPlayers` and the relation), so sensor-driven
  doors and airlocks already work for crew.

## Models
- Male character variety's `Astronaut_Nosuit` is the one helmetless model in the loaded mods: `NeedsOxygen` true, the
  player's oxygen numbers (0.063, 0.5, 7), a jetpack, and the helmet animations mapped. `SwitchHelmet` would therefore
  "close" an invisible helmet on it; the mod must never call it. No Suits (2269671355) is the other known helmetless
  pack (not downloaded).
- Today `Rules.AirProblem`, `BotFactory.HumanoidModels` and `RollLooks` keep such models out.

## What this touches in the code (for scoping)
- Core: `Rules.AirProblem` (goes), `SurvivalRules` (a breathing need for helmet-open bodies instead of suit oxygen;
  no O2 bottle in their kit), radio events, Settings threshold.
- Mod: `TrySpawn` (air check at the chosen spot before spawning, else standby with a notice), model lists, the crew
  screen's squad warning, post assignment.
- Plugin: an air reading for bodies and spawn points; the Needs branch's shelter search (rooms with air, pressurized
  seats, cryo chambers with oxygen); door closing and button pressing; airlock cycling and the busy wait; squads
  staying aboard; work, field and patient targets in vacuum skipped.
- Scenarios: `Astronaut_Nosuit` spawn refused in vacuum and allowed in a pressurized room; a breached room sends it
  to a pressurized seat; it closes a door to seal its room; it presses a door button; it cycles a timer airlock once
  and waits.
