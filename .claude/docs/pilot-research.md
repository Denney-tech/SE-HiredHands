# Pilot research (Phase 8, 2026-11-27)

Research the plan asked for before building the pilot: the flight drivers, crew-owned ships, fighters flying from a
carrier, and a pilot's standby in mid-flight. Read from the decompiled game, version 1.211
(`~/.se-dev/game-code/Decompiled`).

## Flight drivers (both through ModAPI, so they work without the plugin)

- **Remote Control** (`Sandbox.ModAPI.Ingame.IMyRemoteControl`): `ClearWaypoints`, `AddWaypoint(coords, name)`,
  `FlightMode` (OneWay), `SpeedLimit`, `SetCollisionAvoidance`, `WaitForFreeWay`, `SetDockingMode` (precision), and
  `SetAutoPilotEnabled`. `CurrentWaypoint` is empty once the last waypoint is reached.
- **AI blocks** (Flight, also called "Move", plus Task "Basic"): the game's own cargo ships use them
  (`MyNeutralShipSpawner.AiBlocksWrapper`, lines 93-184):
  - the Task block's `IMyBasicMissionAutopilot` (`block.Components.TryGet`): `SetMode(OneWay)`, `ClearWaypoints`,
    `AddWaypoint(IMyGps)`, then `IsSelected = true`;
  - both blocks switched on: the game sets `MyAiBlockComponent.IsActivated`, which ModAPI only reads. A mod uses
    the blocks' terminal switch `ActivateBehavior` (`MyAiBlockComponent.CreateTerminalControls`), the one a player
    uses;
  - `IMyFlightMovementBlock`: `SpeedLimit`, `CollisionAvoidance`, `PrecisionMode`, `MinimalAltitude`,
    `CurrentWaypoint`, `IsAutoPilotEnabled`.
  - A block can't switch on while another active AI block of the same kind on the grid is one its owner may not use
    (`MyAiBlockSystem.CanActivateComponent`). That never happens with faction sharing.
- **A seated pilot doesn't block the autopilot.** Control of a grid group goes to the controller with the best
  `ControllerPriority`:
  - `AutoPilot` (1): a Remote Control with its autopilot on, and the AI Flight block always;
  - `Primary` (2): cockpits;
  - `Secondary` (3): a Remote Control without its autopilot.

  So the pilot sits at the helm and the grid's own autopilot flies (`MyGroupControlSystem.AddControllerBlock`,
  `MyAutopilotComponent.UpdateAutopilot`: it returns while another controller holds the group). Whether the cockpit
  takes control back when the autopilot stops needs a scenario.
- **Other AI missions:**
  - `IMyBasicMissionFollowPlayer.FollowPlayer(identityId)`: a ship that follows a player (an escort ship). It
    follows the player's character, so a seated player's ship needs checking.
  - `IMyBasicMissionFollowHome.GoHome(entityId | gps)`, with `MinRange`, `MaxRange` and `Wander`: return to a home
    grid.
  - `IMyOffensiveCombatBlock` (attack patterns, `TargetPriority`, `SearchEnemyComponent`) and
    `IMyDefensiveCombatBlock`: fighting ships. While the grid is in combat, a combat block's mission takes over the
    Task slot (`ActivateComponent`).

## Crew-owned ships

- **Identities:**
  - A deployed crew body has a fresh identity that is not an NPC identity (`SpawnBot`).
  - The bodiless placeholders are NPC identities (`AddNewNPCToFaction` → `CreateNewIdentity(addToNpcs: true)`).
  - Every deployment is a new identity, so ownership would have to move on deploy, standby and death, as Phase 5's
    plan had it before records took over.
- **Trash cleanup** (`MySessionComponentTrash.GetTrashState`): a grid whose big owners have all been "logged out"
  longer than `PlayerInactivityThreshold` is trash.
  - `GetIdentityLogoutTimeSeconds` is 0 for NPC identities and for identities with a live player object (a
    deployed bot).
  - It is the time since `LastLogoutTime` for every other identity, such as a dead crew body's identity left as
    owner, so a crew-owned ship could age into trash.
  - Grids owned only by NPC identities also count for `RevertCloseToNPCGrids` (voxel reverting).
- **PCU and block limits** (`MyBlockLimits.GetInitialPCU`, `MyIdentity.BlockLimits`):
  - **PER_PLAYER:** every non-NPC identity has a budget of its own (TotalPCU / MaxPlayers), so `BuiltBy` on crew
    is free PCU. Single player outside experimental mode refuses to load a world where any non-NPC identity is over
    its limits (`MySession`, line 3766).
  - **PER_FACTION:** crew share their faction's pool, so it changes nothing.
  - **NPC identities:** the pirate pool (`NPCBlockLimits.Pirate`).
  - **NONE:** no limits.
- **Our own pass** (`OwnershipPass`) hands every crew-owned block to a player within 5 minutes, so crew ships would
  need an exemption.
- **What crew ownership would give:**
  - the terminal shows the pilot as owner;
  - a ship that belongs with the hire, such as a pilot who comes with a small craft.
- **What it would cost:**
  - the ownership moves above;
  - trash ageing;
  - free PCU under PER_PLAYER, or the player's PCU going unused;
  - the player losing personal ownership (faction sharing keeps their access).
- **Without it, a player-owned, faction-shared ship already gives:**
  - the helm assignment ("Crew: Name (post)") as the link between pilot and ship;
  - PCU counted to the player who built it;
  - trash and `OwnershipPass` behaving as now.

  A "pilot with a ship" hire could spawn a small prefab owned and built by the hiring player, refused if it doesn't
  fit their PCU.

## Fighters from a carrier

- **Docked:** a fighter docks to the carrier by connector (`IMyShipConnector.Connect`/`Disconnect`) or by landing
  gear. Its pilot is posted at the fighter's helm, with a bed aboard the carrier.
- **Launch and combat:**
  1. Walk to the fighter and sit.
  2. Undock.
  3. Switch on the Offensive block and the Flight block.

  The game's own combat blocks do the fighting (attack patterns, target search), as a player's drone does.
- **Return:** `GoHome(carrierId)` or a GPS point beside the carrier.
- **Docking is the hard part:**
  1. a waypoint at the connector's approach point, in docking (precision) mode;
  2. a slow final approach;
  3. `Connect` when the connector is in range.

  It needs its own scenario work and can crash a fighter. A separate phase after plain flights.

## Standby in mid-flight

- The game removes bots that are far from every player (400 m, or the plugin's `BotRemovalRangeMeters`). A pilot
  flying away from players is removed like any bot. With nobody online, every bot goes.
- **The autopilot flies without anyone aboard.** It's the block's (cargo ships fly empty), so a flight can continue
  while its pilot is on standby.
- **Options:**
  - **(a) The flight continues while the pilot is on standby.** It still reports arrival, from the helm block. The
    pilot reappears seated at the helm when a player comes within redeploy range: a spawn into the seat, not a
    teleport. Works with and without the plugin.
  - **(b)** The plugin keeps a flying pilot's body: an exemption in `BotRemovalPatches`. Plugin only, and bodies far
    from players.
  - **(c)** The flight stops when the pilot goes to standby. The ship coasts or halts mid-route.
