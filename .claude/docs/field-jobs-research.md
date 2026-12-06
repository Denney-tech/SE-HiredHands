# Crew field jobs research (2026-11-27)

Research the plan asked for before building field jobs (user, 2026-11-27): support crew mining with a hand drill,
scavenging by grinding wrecks, and exploring, as new jobs for a player's squad working an area. The facts are read
from the decompiled game, version 1.211 (`~/.se-dev/game-code/Decompiled`, `Content/Data`), and from Workshop mods
read in place. The user's decisions are recorded in the plan.

## Hand drill (mining)

- **Using it** is a held tool, like the engineer's welder (`HiredHandsCrewActions.Engineer`): `SwitchToWeapon`, aim,
  `BeginShoot(PrimaryAction)`. The secondary action drills without collecting.
  - `MyHandDrill.CanShoot` needs suit power: 40 W (4E-05 MW, `MyHandDrill.cs:338`). It refuses in safe zones
    without the Drilling permission.
  - The sensor is a ray from -0.5 to 2.7 m ahead of the tool (`MyDrillSensorRayCast`). The cut-out sphere is
    0.35 m × DistanceMultiplier.
- **Where the ore goes.** The hand drill sets `OutputInventory = null` (`MyHandDrill.OnControlAcquired`), so
  `MyDrillBase` spawns all ore as floating pieces at the hit point (`SpawnOrePieces`, 1.5-4 m/s away from the
  face). A player picks them up with "use" (`MyFloatingObject.IMyUseObject.Use` →
  `MyInventory.PickupItem`) within 3 m (`FLOATING_OBJ_INTERACTIVE_DISTANCE`).
  - The plugin can make the same server call for a bot standing that close: a real pickup, no teleporting.
  - In gravity the pieces fall at the bot's feet. In zero g they drift away.
- **Yield:** ore = removed content / 255 × 0.009 (`VoxelHarvestRatio`) × the material's `MinedOreRatio`. Every vanilla
  ore takes 0.37 L per kg.
  - A character carries a player's inventory, 400 L at the world's ×1 inventory size (about 1,080 kg of ore), so a
    miner makes trips like a player.
- **Tiers** (`HandItems.sbc`):

  | Drill | Speed | Reach | Harvest |
  |---|---|---|---|
  | HandDrill | ×1 | ×1 | ×1 |
  | HandDrill2 (Enhanced) | 1.2 | 1.2 | 1 |
  | HandDrill3 (Proficient) | 1.4 | 1.4 | 1.2 |
  | HandDrill4 (Elite) | 1.4 | 1.6 | 1.4 |

- **Finding ore.** The hand drill has its own ore detector, 20 m (`MyOreDetectorComponent`, `DetectionRadius = 20`).
  Its results go only to the local HUD's ore markers (`MyOreDepositGroup` → `MyHud.OreMarkers`), so a server can't
  read them.
  - The server equivalent is reading the voxel materials around the bot (`Storage.ReadRange` with material data,
    then each material's `MinedOre`) within the same 20 m.
  - On planets ore lies in patches below the surface, so a miner digs down, as players do.
- **Walking into what it dug.** On planets the navmesh is re-baked where voxels change
  (`MyNavmeshManager.VoxelMapRangeChanged`), so a bot can walk down a ramp it dug, though not a sheer shaft.
- **Asteroids:** away from planets the pathfinder has navigation areas only for grids
  (`MyRDPathfinding.GetNavigationArea`), so a bot can't walk an asteroid.
  - Version 1.211's jetpack autopilot can fly a bot there: `MyBotNavigation.FlyTo`, `HoverInPlace`, and `Land`,
    which in zero g lands only along a grid's up.
  - Hired Hands crew have the character autopilot component and `AllowRouteFlight`.
  - Mining in space would mean hovering at the face and chasing ore that drifts off. That is unproven and needs a
    scenario first.

## Angle grinder (scavenging)

- **Using it** works the same way as the welder (`MyAngleGrinder : MyEngineerToolBase`).
  - It grinds 2 integrity/s × the tier's speed × the world's `GrinderSpeedMultiplier` × the character's
    `GrindingSpeedMultiplier`.
  - Blocks whose owner is Enemies or Neutral to the grinder go at `HackSpeedMultiplier` (`MyAngleGrinder.Grind`).
  - It refuses in safe zones, on `Immune` grids, and on grids that aren't `Editable`.
- **Parts:** `DecreaseMountLevel` and `MoveItemsFromConstructionStockpile` put the parts straight into the
  holder's inventory. When the inventory is full, the rest drops as floating objects when the block is razed.
  - Tiers: AngleGrinder, then 2, 3 and 4, at speed 1.5, 2.25 and 3.25 and reach 1.2, 1.4 and 1.6, as for welders.
- **Reputation:** grinding someone else's grid calls `DamageFactionPlayerReputation(grinder, the grid's main owner,
  GrindingWelding)`.
  - With `propagate: false`, that lowers only the grinding identity's standing with the owner's faction, and the
    pirates' if they own it.
  - For crew that identity is the bot's. Each deployment gets a new identity, so the loss never reaches the player.
    Crew could strip a neutral NPC station at no cost to anyone, which is a cheat. Grinding an NPC faction's grid
    should be refused, or the loss charged to the leader (a decision).
- **What a wreck is.** The game has no wreck flag.
  - Vanilla salvage contracts spawn their wrecks owned by the offering NPC faction's founder
    (`MyContractWithSpawnableGrid.GetSpawnOwner`; `SpawnGridFactionTag` can override it).
  - Unknown-signal pods and many encounter wrecks belong to nobody.
  - So "unowned" covers most wrecks, but not contract salvage.
- **Prior art:**
  - **AiEnabled** (2596208372, 170k subscribers, updated 2026-11-22): its RepairBot grinds blocks the player has
    painted a chosen "grind colour", even on friendly grids. It also welds, and uses the best grinder it carries.
  - **Ratwork Salvage Laser** (3845593301): a turret that by default salvages unowned wrecks within 300 m. Enemy
    and neutral grids are switches, both on by default. It never touches your own or your faction's grids unless
    named "SALVAGE". It empties containers first, and skips a block that someone is sitting in or standing next
    to.

## Exploring

- **What a player has:** eyes (line of sight, the view range), the hand drill's 20 m ore markers, and antennas and
  beacons on the HUD. A scout as a player would be is a crew member who walks or drives a loop around the area and
  reports what it sees.
  - **Ore** within 20 m of its path: the same voxel read as for mining. It only finds ore near the surface it
    passes over, as a player does.
  - **Grids** in line of sight: unowned or hostile ones, with their names and block counts.
  - **Threats:** enemies it sees, as the escort's watch does.
- **Reports:** GPS markers given to the leader (`MyAPIGateway.Session.GPS.AddGps` from the mod's server, as the
  pilot panel reads them), plus radio lines.

## Prior art for helper crews

- AiEnabled's helpers (Repair, Scavenger, Crew and Combat bots) use the mod's own pathfinding.
  - Its ScavengerBot (a robot dog) "digs" up random items and picks up floating objects. That is invented loot,
    not mining.
  - None of its helpers mine with a hand drill.
- JSAssistant (3752251565, a helper drone): the player's own ranged welder, grinder and drill tools. The drill
  harvests ore straight into the inventory.
- Block-based alternatives (Nanobot Drill and Fill 1879455650, Resource Node Miner 3746220940, AMP drones
  3751490635, JC SCAVENGER salvage drones 3770489487) automate mining and salvage with blocks or drones, not people.
- Wreck sources to test with: vanilla salvage contracts, GX Planetside Salvage (3802954416) and Vanilla Salvage
  Expanded (3792962393).
- Nothing on the Workshop has hired crew mining with a hand drill or grinding by hand. Hired Hands would be the
  first to do it the way a player does.

## What fits Hired Hands (proposal)

The plan supersedes this: the user's decisions of 2026-11-28 added a Miner role, and miners, not engineers, do the
mining.

- **New squad orders** use the leader's aim, as Attack does: `/hh mine [ore]` (aim at the ground), `/hh salvage`
  (aim at a grid) and `/hh explore` (around where the leader stands). The orders come with keys and radio lines.
  Fighters keep guarding while support crew work; combat comes first, as always.
- **The work area** is the order's point plus a radius (a setting, about 30 m to mine, the grid itself to salvage,
  about 150 m to explore). Crew leave the area only to haul.
- **Hauling:** full crew carry their load to a faction cargo container on the leader's vehicle (or the nearest
  faction cargo within the area). They deposit as the engineer does today, then come back. With no cargo in reach
  they say so and stop.
- **Tools:** a drill and a grinder of the role's tier, like the engineer's welder; or the player supplies them
  (crew take them from the cargo, as parts runs do). This is a decision.
- **Power:** a full suit lasts about 15 minutes of drilling. The bot recharges at a survival kit or medical room
  (the injured branch already walks there) or seated in a powered cockpit, as a player does.
- **Planets and moons first.** Walking, falling ore and the re-baked navmesh all work there. Asteroids and wrecks
  in open space need the jetpack autopilot and a scenario first.
- **Scenarios:** a moon spawned in code (as for rovers):
  - an engineer mines a patch the scenario writes into the voxels and hauls to a rover's cargo;
  - salvage of an unowned Workshop wreck blueprint;
  - refusal for a neutral NPC grid;
  - a scout's ore and grid markers.
