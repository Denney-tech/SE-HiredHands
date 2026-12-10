# Plan: Hired Hands, a crew that really works (mod + server plugin)

## Context

The mod (`~/Projects/SE-Mercenaries`, "NPC Mercenaries") hires one kind of NPC today: a combat bot that guards a grid.
The user wants a hireable **crew**:
- roles with tailored jobs, posts on different parts of a ship or base, and an idle life;
- per-role equipment tiers that cost more when better;
- per-role settings;
- crew who can go out with a player.

"Mercenaries" sounds like combat only, so the mod becomes **Hired Hands**. Mercenary stays as one role.

Crew must do **real work the way a player would**, not cheat. Everything that needs new bot actions comes from a
**plugin built first**, so nothing waits on it.

### Decisions (user, 2026-11-21)
- **Name:**
  - The mod is **Hired Hands**, renamed everywhere (folder, namespaces, scripts, SBCs, deploy folder, storage
    scope, docs).
  - No Workshop mod uses the name. Crew mods to tell apart from: Crew Enabled, MyCrew, Living Crews, Controllable
    Crew (Pepco Crew Framework) and JSDefenseCrew.
- **Roles:**
  - **Security:** defends the grid it's posted to, as a guard squad.
  - **Mercenary:** forms a tactical squad with a player and takes the player's commands.
  - **Engineer:** repairs and queues parts.
  - **Medic:** treats others with its own medkits.
  - **Quartermaster:** carries ammo.
  - **Pilot:** flies the ship with the grid's AI Flight + AI Task blocks or its Remote Control, whichever exists.
    It stays seated in a fight.
- **Tiers:** a tier list per role in `Settings.xml`. Models are grouped by their stats (maximum health), other mods'
  models included, and the model choice is limited to the bot's role and tier. The mod defines its own weapon tiers.
- **Posts:** assigned with a **Crew button on each eligible block**, beds and seats included.
- **Assignments are recorded, not owned** (changed 2026-11-22): the crew record holds the post and bed block ids,
  and the block's control-panel info shows the crew member. Block ownership was the first idea, but no vanilla bed
  can have an owner (see "Posts, beds, seats" below).
- **Bots far from players** (decided 2026-11-26): the game removes any bot more than 400 m from every player every
  2 minutes (every bot with nobody online), and near fauna planets any bot more than 1 km away. The plugin config
  gets one range, `BotRemovalRangeMeters` (default 400, the game's), applied to **all bots**; fauna cleanup is always
  600 m further out. `KeepCrewWhenNobodyOnline` (default off) keeps crew on an empty server. The mod's
  `RedeployRangeMeters` is capped at the removal range minus 150 m, default 250. Details: DESIGN.md.
- **Engineers waiting for parts** (decided 2026-11-26): skip a block they can't supply and retry it every 30 s or
  when its parts reach a store; report a queue that hasn't produced for 30 s, naming the missing ingots; idle at
  the post now, in the routine once it exists.
- **Engineer batches** (decided 2026-11-26): an engineer plans as many blocks as its inventory holds the parts for,
  even if the stores can't supply them all, so a large build goes between plate runs; engineers take different
  blocks and help on the same one only when nothing else is left. "One block per technician" now means one block
  welded at a time.
- **Projection welding** (decided 2026-11-26): only on a player's order, the projector's "Crew: weld projection"
  checkbox. An order lasts until the projection is finished, removed or another blueprint loads. Engineers may prompt
  once per projector per blueprint, never for projections a ship welder reaches (printers, shipyards). Each block is
  welded to completion before the next is placed. Bots place blocks with the real hand welder (a Harmony patch lets
  its own projection code run for crew bots) and the welder decides the owner as for anyone.
- **Crew-owned blocks** (decided 2026-11-26): welding can make a crew identity a block's owner (repairs that make a
  block functional again; projection placement). A low-priority pass every 5 min, spread over time, gives such
  blocks, owner and BuiltBy, to the grid's biggest non-crew owner, else the faction leader, shared with faction.
- **Quartermaster** (decided 2026-11-26):
  - **Jobs, in priority order:** weapons (turret and fixed-weapon ammo), people, reactor uranium, generator ice.
    Nearest first within each kind.
  - **Blocks:** with "Use conveyor" on, a block must stay low for 10 s first, since the conveyor may still fill it.
    - **Turrets:** below the definition's `InventoryFillFactorMin` (where the game's conveyor pull starts), filled
      to `InventoryFillFactorMax`.
    - **Fixed guns and rocket launchers:** below `InventoryFillFactorMin`, filled to full.
    - **Reactors:** below 30 minutes of full-power use, topped up to 60 minutes.
    - **O2/H2 generators:** as the conveyor does, below `InventoryFillFactorMin`, filled to `InventoryFillFactorMax`
      (about 6.5 t of ice for a large one, many trips).
  - **People:** crew and faction players within 25 m of the quartermaster's grid group. Items go straight into their
    inventory from within 2 m.
    - **Magazines:** for every gun they carry (flare gun, pistol, rifle, launcher), up to 5 when they have fewer
      than 2.
    - **Kits** (players only): medkits when health is below the injured threshold, and powerkits (or another
      energy consumable) when energy is below 25 %, up to 2 of each.
    - **On request** (`/hh supply`): magazines up to 5 and up to 2 of each kit, whatever they have.
    - **Medics:** only medics apply medkits to crew; the quartermaster keeps each medic at its tier's medkit count.
  - **Tiers:** the jobs served per trip, 1 / 2 / 4, as far as the inventory holds.
  - **No stock:** when no store holds an item, it queues it at an assembler that can build it, as engineers do.
  - **In a fight** it keeps resupplying and uses its sidearm only when attacked.
- **Medic** (decided 2026-11-26):
  - **Patients:** faction players and crew below the injured threshold (50 %) within 25 m of its grid group's
    bounds, nearest first.
  - **Treatment:** one of its own medkits at a time (the medkit's effect applied to the patient), until the patient
    is at or above the threshold; the medical room does the rest. An injured medic uses its own medkit on itself.
  - **In a fight** it keeps treating. If attacked it seeks cover and tries to disengage, to heal allies safely, and
    fights only as a last resort.
- **Squads** (decided 2026-11-26):
  - **Follow:** a wedge behind the leader, slots fanning out behind and to the sides of its facing, 4–8 m away, so
    the line of fire ahead stays clear.
  - **Hold:** shoot anything in sight from the hold point, moving at most 10 m from it (for cover), then return.
  - **Boarding:** any free seat that isn't a control seat (passenger seats, couches, benches, beds), never a cockpit.
  - **Attack:** once the target is down, back to the order before (Follow, or Hold at its point), with "Target down".
- **Routine** (decided 2026-11-26):
  - **Equal thirds** of the world's day: Duty, Lounge (free time), Sleep. Lunch comes in the middle of the duty
    shift and doesn't count against it: the shift runs that much longer and free time is that much shorter.
  - **Three watches**, a third of a day apart; each crew member's watch is set per assignment.
  - **Lunch** lasts 1/24 of the day (one in-game hour). The player picks each crew member's watch when assigning it.
  - **Missing places:** the nearest fallback (meal: stand at a kitchen block; lounge: any free faction seat, else
    idle at the post). No bed: lie on the floor with vanilla `Bed_Laying_Pose`; the user judges it in game, and if
    it looks wrong the fallback is staying on duty.
  - **Other mods** may be marked as dependencies (e.g. ConsumablesAnimated 3192135324 for eating), but never
    re-used or re-uploaded without the author's express permission and a good reason. Our own animations come
    later, only for what no usable mod provides.
  - **Greetings:** a faction player within 10 m in sight gets one wave and line from each crew member, at most
    every 10 minutes. **Idle emotes** every 1–3 minutes, never while walking, working or seated.
  - **Chat:** our own radio lines (the mod's radio-line system, not vanilla's squad chat), one line set per role,
    with a Settings.xml switch per category (greetings, banter, work reports), on by default. For reference,
    vanilla's squad chat speaks one idle line per squad every 45–90 s, at most 3 per player per visit, within 200 m.
  - **Emotes** may happen at any time, never interrupting the current activity, and crew send sociable chat lines.
    In combat too where they fit: a leader issuing squad orders points or signals (vanilla PointForward, PointLeft,
    PointRight, PointBack, Charge).
- **Hiring and limits** (decided 2026-11-26):
  - **Offers:** roles equally likely; within a role, tiers 60 / 30 / 10 % (offer weights 6 / 3 / 1).
  - **Per grid:** Security 4; Engineer, Medic and Quartermaster 2 each; Pilot 1; Mercenaries go in squads
    (`MaxSquadSize` 4) and aren't posted (MaxPerGrid 0). The grid total `MaxAssignedPerGrid` (4) applies on top.
  - **Totals:** `MaxCrewPerFaction` 16, `OffersPerStation` 4.
  - **The plugin goes away** (a server stops running it): crew in roles that need it stay hired and deployed but
    only guard (vanilla behaviour), and the crew screen says their job needs the plugin. Roles that need it are
    offered only while the handshake reports it ready.
- **Progression** (decided 2026-11-26): crew get their faction's progression (what its players have unlocked), as
  the game's "share progression" does, kept up to date.
- **Inventory across standby** (decided 2026-11-26): a removed body's inventory is lost and each deploy gets the
  spawn kit again, which stays so ("refill the kit each deploy"). To save what crew picked up:
  - **Surplus** is anything beyond what the bot spawned with, counted per item type (kit included tools added
    after spawn), so a deposit never duplicates the refilled kit.
  - **Pre-standby, at the redeploy cap** (no player within removal range − 150 m): crew stop work, walk to the
    nearest reachable conveyor-connected cargo or connector, deposit surplus from within a player's reach, then
    return to work. Shares the walk-and-transfer code with the engineer fetching parts.
  - **At removal range − 50 m:** whatever surplus is left moves into the grid's cargo (the allowed item teleport),
    in case the walk didn't finish. Plugin only; without it only Security and Pilot exist.
- **No cheating:**
  - no item teleporting, and no remote welding, healing or transfers;
  - welding only within hand-welder range, one block per technician;
  - characters navigate on foot.
  - **Teleports** happen only when a bot is stuck, or left behind because its ship flew or jumped without it aboard
    or seated.
- **Engineers:** repair the whole grid and its subgrids, and queue missing components at an assembler. Support
  roles carry a sidearm and defend themselves.
- **Idle life:** working at the station, meals in the galley, lounge time, and sleep in an assigned bed. It runs on
  the world's day length with staggered shifts.
- **Injured crew:** seek medical attention.
- **Squads:**
  - Mercenaries, plus any other crew sent along as an away team, attach to a specific player.
  - They board the leader's ship with the leader, and teleport only when left behind.
- **The plugin comes first:**
  - It loads through **Pulsar** (single player and listen hosts) and **Magnetar** (dedicated servers).
  - The user allowed installing the **SE Dedicated Server** and building **SE Offline-Server**, a headless test
    host for server code and the Magnetar plugin.

## Rename to Hired Hands (first step, before any feature work)

| Thing | From | To |
|---|---|---|
| Project folder | `~/Projects/SE-Mercenaries` | `~/Projects/SE-HiredHands` |
| Scripts | `Data/Scripts/Mercenaries/`, namespace `Mercenaries.*` | `Data/Scripts/HiredHands/`, namespace `HiredHands.*` |
| Data files | `*_Mercenaries.sbc`, bot subtype `Mercenary` | `*_HiredHands.sbc`; `Mercenary` stays a subtype of the Mercenary role |
| Tools | `Mercenaries.Mdk.csproj`, `Mercenaries.Harness.csproj`, `Deploy.ps1` target | `HiredHands.*`, deploy to `%APPDATA%\SpaceEngineers\Mods\Hired Hands` |
| Code names | `MercRecord`, `MaxMercsPerFaction`, contract "Mercenary for hire" | `CrewRecord`, `MaxCrewPerFaction`, "*Role* for hire" |
| Docs | CLAUDE.md, DESIGN.md, README, `.claude/docs` | the new name, in the same pass |

- **How:** `git mv` if the folder is a repo, otherwise a plain move. Then a repo-wide search for
  `Mercenar|Merc[A-Z]` keeps only role uses.
- **Checks:** all four gates green, and the old deploy folder `NPC Mercenaries` deleted after confirming no game is
  running.
- **Network:** channel 28761 stays. The storage scope changes with the script assembly, which is harmless because no
  world has run the mod.

## Architecture
- **Mod (ModAPI, whitelisted).** It keeps:
  - UI and networking;
  - hiring, settings and records;
  - posts and assignments, the routine schedule;
  - squads and their orders;
  - the pilot's flight orders (RC or AI-block autopilot, the same thing a player does);
  - radio lines.

  It publishes each crew member's **assignment** to the plugin with `MyAPIGateway.Utilities.SendModMessage`, as
  `Core/TextCodec` text. The assignment holds identity, role, tier, post block, bed, current activity, leader, squad
  order and the reserved target.
- **Plugin (server side; Pulsar and Magnetar builds from one codebase).**
  - It adds a behaviour type, `HiredHandsCrew`: a class derived from `MyCombatAstronautActions` with
    `[MyBehaviorDescriptor("HiredHandsCrew")]`. The game's bot factory registers behaviour classes from plugin
    assemblies (`MyBotFactoryBase.cs:81-87`), so all vanilla actions stay available and new ones are added.
  - The actions read the assignment registry. They answer a version **handshake**, and report events back (out of
    parts, treated a patient, arrived, target down), which the mod turns into radio lines.
- **Fallback without the plugin.** If the server has no plugin, only Security and Pilot are offered and work; both
  use vanilla actions. The crew screen says the other roles need the server plugin.
- **SE Offline-Server** (`~/Projects/SE-Offline-Server`). Like SE Offline, it runs the game's own code headlessly,
  here the dedicated server's:
  - load a test world, the mod and the plugin;
  - tick the simulation for N frames;
  - run scripted scenarios with checks, then exit.

  It writes errors to stderr and never shows a dialog. A spike decides between two hosting approaches: hosting the
  game code in-process, or driving the real server process headlessly with a test plugin that runs the scenarios.
  This lifts "no runtime tests" for automated checks. The user still does the in-game testing.

## Engine facts (decompiled 1.211; this session's research)
- **No mod API steers a bot.**
  - A bot's post is where it first stands (`RememberPostPosition`, `MyCombatAstronautActions.cs:497`).
  - `SpawnBot` bots get no home seat; home seats are set only by `MyGridBotPopulator.cs:632`.
  - The mod therefore spawns a bot beside its post block. Plugin actions then navigate it to specific blocks.
- **Navigation primitives the plugin builds on:** `Bot.Navigation` with goto, aim and stuck detection,
  `RecoverToNavmesh`, `GotoUntilArrival`, and `MyAiTargetManager` reservations (`TryReserveEntity`).
- **Unanchored bots:** a squad-0 bot is always inside its leash (`IsWithinLeash`), so Mercenary squads never
  despawn by distance from a grid.
- **Real tools:** `EquipItem` switches a bot to any hand tool (`MyHumanoidBotActions.cs:33`). Shooting a held tool
  is `BeginShoot(PrimaryAction)`, and a hand welder takes components from the holder's inventory.
- **Weapon selection:** tools count as "guns" in the idle weapon choice (`MyBotWeaponPolicy.TryFindGun`). The plugin
  keeps the gun ahead of tools in inventory order and equips tools only for work.
- **Healing at a medical room or survival kit:** a player uses `MyLifeSupportingComponent.OnSupportRequested`
  (`MyLifeSupportingComponent.cs:49`), and the plugin calls the same thing for a bot standing at the block.
- **Medkit:** a consumable with Health +0.025/s for 10 s (`PhysicalItems.sbc:1305`). A medic applies it to a patient
  and uses up its own medkit.
- **Seats:** beds (cryo chambers), couches, benches and passenger seats are all `MyCockpit`. Crew reach them with
  `GotoUntilArrival` plus `SitInSeat`. `IMyCockpit.AttachPilot` and `RemovePilot` exist; they are used only for the
  left-behind teleport into a seat.
- **Armour is data.**
  - Maximum health is the `MaxValue` of the stat named `Health` in the character's stat component (`Stats.sbc`;
    `EntityContainers.sbc:2370`).
  - The mod adds stat definitions with higher maximums, a stat component, and armoured copies of `NPC_Astronaut`
    and `NPC_Astronaut_Female`.
  - It reads any model's maximum health through whitelisted definitions: container → stat component →
    `MyEntityStatDefinition` (`MySpaceGameDefaultIlChecker.cs:135,140`).
- **Bot survival needs:** NPC characters have only a Health stat and `NeedsOxygen=false`.
- **Flying:**
  - **Remote Control:** `IMyRemoteControl` waypoints and autopilot.
  - **AI blocks:** an `IMyFlightMovementBlock` with an AI Task block's `IMyBasicMissionAutopilot`. The game's own
    `MyNeutralShipSpawner.cs:85-178` drives that pair. Activation from a mod goes through terminal properties,
    which the pilot phase looks up.
- **Engineer queueing:** `GetMissingComponents`, `TryGetBlueprintDefinitionByResultId` and
  `IMyProductionBlock.AddQueueItem`/`GetQueue`.

## Design

### Roles, tiers, settings (mod Core)
- **`Settings.xml`:** a global section plus `<Roles><Role>` entries. Each role has `Enabled`, `OfferWeight`,
  `MaxPerFaction`, `MaxPerGrid` and `<Tiers><Tier>`.
- **Tier fields:** `Name`, `Price`, `OfferWeight`, `BotSubtype`, `WeaponsContainer`, `Tool`, `Carry`, `MaxSpeed`,
  and a health band `MinHealth`/`MaxHealth`.
- **Global fields:** offers, refresh, price variance, total cap, leader rules, redeploy range, `MaxSquadSize` (4),
  `InjuredThresholdPercent` (50).

**Default tiers:**

| Role | Tiers | Tiers change | Price (SC) |
|---|---|---|---|
| Security | Guard / Sergeant / Warden | weapon containers Light/Medium/Heavy; health bands to 100 / 101–150 / 151+ | 15k/30k/60k |
| Mercenary | Recruit / Veteran / Elite | weapon containers Medium/Heavy/Heavy plus rockets, better aim and sight; health bands to 100 / 101–150 / 151+ | 25k/50k/100k |
| Engineer | Apprentice / Technician / Chief | `Welder` / `Welder2` / `Welder4` hand welder | 20k/40k/80k |
| Medic | Orderly / Nurse / Doctor | medkits carried 2 / 4 / 8 | 20k/40k/80k |
| Quartermaster | Clerk / Supply Officer / Logistics Chief | jobs per trip 1 / 2 / 4, within inventory volume and mass | 15k/30k/60k |
| Pilot | Cadet / Navigator / Ace | speed limit 30 / 60 / 100 m/s | 25k/50k/100k |

- **Hiring:** offers are weighted by role and tier, and their text names both. Records gain `Role`, `Tier`,
  `Assignment` (Post or Squad), `LeaderIdentityId`, the squad order and the pilot's order. Posts and beds are in the
  record as block ids (below).

### Security vs Mercenary
- **Security** is posted to a grid, joins that grid's guard squad and defends it:
  - alerts, cover and the leash;
  - a watch rotation on top of the routine.

  It never leaves the grid.
- **Mercenaries** are hired to fight alongside players. From the crew screen, a player takes Mercenaries (and any
  other crew as an away team) into **their squad**, up to `MaxSquadSize`. The squad's leader gives orders:
  - **Follow:** move 4–8 m from the leader in a spread formation; board with the leader.
  - **Hold:** keep position at the spot where the order was given, and engage what comes into sight.
  - **Attack:** engage the target the leader is aiming at (a character or block); the client raycasts it, and the
    server checks it.
  - **Regroup:** break off and return to the leader, then Follow.
  - **Stand down:** leave the squad and walk back to their post grid, or go to reserve if there is none.
- **Giving orders:**
  - chat commands `/hh follow|hold|attack|regroup|standdown`;
  - a Squad panel in the crew screen;
  - a keybind the player sets: **Ctrl+Alt+F/H/A/R** by default, read with `MyAPIGateway.Input` on the client.
    Each order goes through `Rules`.
- **Squad radio lines:** "[TAG] Name: Holding position", "...: Target down", "...: Regrouping". They are heard per
  RadioReach.
- **Combat comes first** in every squad branch, using the vanilla target selection with `FindVisibleTarget`. Attack
  overrides that target with the leader's.

### Models, armour, equipment
- **`ModelCatalog`** (Game) classifies every humanoid model by its maximum health, other mods' included.
- **`Core/ModelGroups`** limits each role and tier to its band. The crew screen offers only those models, and the
  server rejects any other.
- **Data files:**
  - armoured characters `HH_Armored` (150) and `HH_Heavy` (200), male and female, built from stats, a stat
    component and containers;
  - the mod's own weapon containers per tier (`ContainerTypes_HiredHands.sbc`).
- **Tools:** role tools and medkits go into the bot's inventory after spawn, behind the gun.

### Posts, beds, seats: the crew record holds them (mod)
**Changed 2026-11-22 (user decision): record everything, no block ownership.** The game gives a block an owner only
when its components include a Computer (`MyCubeBlock.InitOwnership`). No vanilla bed has one, nor 19 of 50 seats
(desks, couches, bathroom, toilet), the kitchen, planters or ladders. The scenario showed `ChangeOwner` on a bed
silently does nothing. So every assignment is recorded instead.
- **Assigning:** the Crew button on a block offers "Assign post to…" or, on a bed, "Assign bed to…". The server
  stores the block's entity id in the crew record (`PostId`, `BedId`) and publishes it in the `Assignment` the
  plugin reads. Block owners are never changed.
- **Shown in the control panel:** an assigned block's detailed info gets a line such as "Crew: Name (post)" or
  "Crew: Name (bed)", through the terminal's custom-info hook, on every client. Beds are cryo-chamber terminal
  blocks, so they appear in the control panel like any other.
- **One crew member per block:** two guards need two posts. Security can be posted at any terminal block:
  - a door, a turret, a button panel, a seat, a medical room.
  - Programmable blocks, event controllers and timers are excluded, to keep crew away from scripted logic.
- **Identity changes:** every deployment is a new identity (DESIGN.md: no squad reassignment); the record's block
  ids don't change with it.
- **Releasing a block:** death, dismissal or unassignment clears the id. A block that is removed, destroyed or
  changes id (grid split, merge or paste) releases it too: a new Reconciler decision, **PostGone**. With no post
  left, the crew member goes to reserve; losing a bed only drops sleep from the routine.
- **Mess and lounge seats need no tags.** They are faction seats that no crew record holds:
  - within 5 m of a kitchen-type block (the list is checked against the SBCs in Phase 6) is a mess seat;
  - any other is a lounge seat.
- **Post kinds:** Security (any eligible terminal block), Crew (medical room, survival kit), Engineering (assembler,
  refinery, ship welder), Cargo (cargo, connector), Helm (cockpit, remote control).
- **Spawning:** at the respawn point when the post is a medical room or survival kit. Elsewhere,
  `Core/StandSpot.FindNear` searches the grid cells around the post block (empty cell, floor below, room for the
  character's height, front first). With no spot, assignment is refused.
- **Squad members** without a body spawn at the leader's nearest faction medical room or survival kit, then walk to
  the leader.

### Plugin actions (`HiredHandsCrew`)
- **Movement:**
  - `GotoBlock(kind)` walks to the assigned post, bed, a mess or lounge seat, or the reserved target, reaching
    within the given use distance.
  - `SitInAssignedSeat`.
  - `IsActivity(name)` and `IsSquadOrder(name)` check what the bot should be doing now.
- **Stuck and left behind:** a stuck watch, with teleport rules:
  - **Stuck:** no progress for 20 s after `RecoverToNavmesh` → teleport to the nearest stand spot toward the goal.
  - **Left behind:** the bot's grid (or its leader's seated grid) moved more than 100 m away or jumped, and the bot is
    neither aboard nor seated → teleport to a free seat or stand spot aboard.
- **Squad:**
  - `FollowLeader` uses a formation slot per member.
  - `HoldAt` keeps the bot at its hold point.
  - `AttackLeaderTarget` sets the bot's target to the ordered one.
  - `BoardLeaderShip`: when the leader sits, each member walks to a free passenger seat and sits.
  - `LeaveSeatWithLeader`: when the leader gets out, the members get out too.
- **Engineer:**
  1. `FindRepairTarget` covers the whole grid group (or, in a squad, the faction grid it stands on), skips blocks
     another technician has reserved, and reserves its pick.
  2. If the bot lacks the parts, `HasComponentsFor` → `FetchComponents`: walk to conveyor-connected cargo and take
     the parts into its own inventory, within volume and while standing at the container.
  3. Walk within welder reach of the block, `EquipItem(<tier welder>)`, then `WeldReservedBlock`: aim and hold
     fire with the real hand welder until the block is full, or the bot runs out of parts or is interrupted.
  4. `QueueMissingComponents`: walk to an assembler connected to the cargo and queue what's missing minus stock and
     existing queues. It reports what was queued.
- **Quartermaster** (jobs and rules: the 2026-11-26 decision above): `HH_PickSupply` plans the trip's jobs → walk
  to a store → `HH_TakeSupply` → walk to each block or person → `HH_Supply`; else queue at an assembler; else report.
- **Medic and injured crew:**
  - **Medic:** `FindPatient` finds faction players or crew below the threshold, nearest first; in a squad, squad
    members first. Then walk to the patient → `TreatWithMedkit` applies the medkit's effect and uses one up.
    `RestockMedkits` fetches more from cargo.
  - **Injured crew:** `IsInjured` and no threat in sight → walk to the nearest working faction medical room or
    survival kit → `UseLifeSupport` until healed. A medic coming to them takes priority. Squad members wait for
    the squad medic instead, if there is one.
- **Routine:** the mod sets each posted member's activity from the world's day length (`SunRotationIntervalMinutes`),
  with staggered shifts:
  - **Duty:** role work, otherwise loitering at the post with console emotes.
  - **Meal:** a mess seat.
  - **Lounge:** a lounge seat, or greeting players.
  - **Sleep:** the assigned bed.

  Combat and alerts always come first, using the vanilla branches. Squad members skip the routine while in a squad.

### Behaviour trees and definitions (mod data)
- **Trees with the plugin:**
  - `HHSecurity`, `HHEngineer`, `HHMedic` and `HHQuartermaster`: the combat branches, then injured handling, then
    the role job while on duty, then the routine activity.
  - `HHMercenary`: combat, then the squad order, then follow.
  - `HHPilot`: helm seat, otherwise the routine.
  - `HHAwayTeam`: other roles while in a squad: combat, the squad order, then the role job near the leader.
- **Fallback trees:** `HHFallbackSecurity` is the vanilla `CombatBehavior`, and `HHFallbackPilot` sits in a nearby
  cockpit.
- **Definitions:** one per role, tier and plugin mode in `Bots_HiredHands.sbc`, with BehaviorType `HiredHandsCrew`
  or `CombatAstronaut`. `BotFactory` handles several subtypes.

### Pilot (mod; same as a player)
- **The pilot panel**, opened from the Crew button at a cockpit, has:
  - GPS markers from the player's list;
  - a speed limit capped by the tier;
  - Fly and Stop buttons.
- **The flight:** the server uses the grid's AI Flight + Task pair, otherwise its Remote Control. It sets a OneWay
  waypoint, the speed and collision avoidance.
- **Supervision:** the order aborts if the pilot isn't seated. Arrival and abort messages go out as radio lines.

## Phases (each ends with all gates green)
0. **Rename to Hired Hands**, as in the table above, plus the doc updates. Gates green.
1. **Test host:**
   - Install the SE Dedicated Server with SteamCMD (anonymous, app 298740) into
     `C:\My Program Files\SE Dedicated Server`, and install Magnetar.
   - Spike SE Offline-Server: boot the server code headless on a generated test world, load mod and plugin, tick,
     and run a scenario "spawn a combat bot and keep it alive for 600 frames". Pick the in-process or
     process-plus-test-plugin approach from the result.
   - Record both installs and the new tool in `~/.claude/docs/se-tooling.md` and `SE-Tools-Catalog.md`.
2. **Plugin skeleton:**
   - `~/Projects/SE-HiredHands/Plugin/`, with Pulsar Interim net10 and Legacy net48 builds plus a Magnetar build,
     using the `se-dev-plugin` templates. Pulsar builds deploy only through the build itself.
   - The `HiredHandsCrew` descriptor, the registry, the handshake and the event channel.
   - SE Offline's `bt-check` learns the plugin's actions.
   - Offline-Server scenario: a `HiredHandsCrew` bot runs a tree with a plugin action.
3. **Plugin actions:** movement, stuck and left-behind, squad, engineer, quartermaster, medic and injured, routine
   (done 2026-11-26).
   Each has a harness check for its pure logic and an Offline-Server scenario:
   - follow keeps formation, hold stays put, attack switches target;
   - weld progress uses inventory parts, one block per technician;
   - ammo is carried, and medkits are used up;
   - a bot sits in its bed;
   - a teleport happens only when stuck or left behind.
4. **Mod roles, tiers, settings, offers and records**, with harness checks (done 2026-11-26; DESIGN.md "Roles and
   tiers"). Records carry each crew member's watch (0–2, the player picks it when assigning). Settings get the chat
   switches (greetings, banter, work reports, on by default), and the mod gets one radio-line set per role. The mod
   says greetings and work reports now; banter waits for the Phase 5 schedule, and `CrewAssignment.From` for the
   Phase 5 registry messages.
5. **Mod posts** (done 2026-11-27; DESIGN.md "Posts, beds and banter"). User decisions, 2026-11-27: posts per role,
   engineers also at power blocks; crew first appear at the medical room, later at their bed, else the medical room,
   with neither beside the post; banter as conversations in clusters with a pause between lines; a scenario hook,
   off by default, in-process only, switched on by Settings.xml. SE Offline-Server got `--world-file` for it.
   - The Crew button per kind and `StandSpot`.
   - Records: assign, release, the PostGone decision, and the "Crew: Name" line in the block's control-panel info.
   - Spawning at a post, the assignment registry messages. The mod sets each posted member's activity from
     `Core/Routine` (its watch, the world's day length) and republishes it at `Routine.NextChange`; the plugin
     already finds mess and lounge seats (Phase 3).
   - Radio lines for the plugin's routine events: "greeted" (the greeting line), plus banter per role.
   - The crew screen: role and tier columns, post and bed actions.
   - Harness checks for the record decisions. Offline-Server scenario: assign, deploy, standby and death keep the
     record right, and removing the block releases it.
6. **Mod data:** plugin trees and fallback trees, definitions, armoured models, weapon containers, `ModelCatalog`
   and the model groups, tools after spawn. Run `bt-check` and `bot-model` for every definition. (Done 2026-11-27;
   DESIGN.md "Bot data".) Deviations:
   - The data is generated by `tools/botdata/Build-BotData.py` from the game's own definitions plus
     `CrewBranches.xml`.
   - One tree `HHCrew` for all roles (roles branch inside it, `HH_IsRole`), instead of one tree per role.
   - Definitions by suit (`HH_Crew`, `HH_CrewArmored`, `HH_CrewHeavy`), each with a `_Vanilla` twin as the
     fallback; the fallback tree is the vanilla `CombatBehavior` itself.
   - Sight, fire range and aim stay vanilla for every tier.
   - The model groups are health bands per tier (`Core/HealthBand`) rather than a separate `ModelGroups` file.
   - Added the same day (user): crew looks, a model and a vanilla skin rolled per tier, with soft support for three
     Workshop character mods (DESIGN.md "Crew looks").
7. **Squads:** (Done 2026-11-27; DESIGN.md "Squads".) Deviations: no leader emotes (the leader is a player); the
   Squad panel is the screen's squad button and status line, with orders by chat and keys.
   - **Mod:** join and leave in the crew screen, the Squad panel, `/hh` chat commands, the keybinds, the client
     target raycast, and the orders in the registry.
   - **Offline-Server scenarios:** follow, hold, attack, board and left-behind (plugin side done in Phase 3).
   - **Reconciler first:** since Phase 5 a deployed record without a usable post is `PostGone`. Squad members have no
     post, so their branch must skip the post and bed checks (and say what ends a squad member's deployment).
   - Emotes in combat where they fit: a leader issuing squad orders points or signals (vanilla Point*, Charge).
   - User decisions, 2026-11-27:
     - **Joining:** crew appear at the leader's nearest working faction medical room or survival kit within 1 km,
       then walk over; refused when there's none. Deployed crew within 1 km walk from where they are.
     - **No leader** (logged off, dead, or over 1 km away on foot): members hold where they are and wait, bodies
       kept, until the leader is back within 1 km. A body the game removes anyway reappears as on joining.
     - **Stand down:** back to the post: walk if it's within 200 m, else stand by there; crew without a post
       (Mercenaries) go to reserve.
     - **Away team:** roles other than Security and Mercenary do their jobs around the leader (the leader's grid,
       about 30 m around the leader: engineers repair, medics treat the squad first, quartermasters supply it;
       pilots fly in Phase 8). They fight defensively everywhere: they shoot what is in range and never chase or
       go seeking alerts, and an Attack order leaves them supporting the squad.
   - Work order: Core (requests, rules, reconciler, chat words, the squad view and screen panel) with harness checks;
     the server (join, spawn near the leader, the leader's grid, wait and resume, stand down); the client (chat,
     keys from a local file, the attack raycast); the plugin (left-behind only on Follow/Regroup, `HH_MayChase`,
     squad jobs) and the tree; scenarios with a bot standing in for the leader.
7b. **Escorts: crew-led squads that protect a VIP** (user decisions 2026-11-27, before the pilot). (Done 2026-11-27;
   DESIGN.md "Escorts".) Calls made in building it: the close guard never chases (`MayChase`) and 10 m is its
   documented leash; `/hh standdown escort` (and the leader's button) stands the whole escort down; the VIP's Attack
   order goes to squad and escort together. A player can lead
   their own squad (Phase 7) and have one escort at the same time: say the player's squad is support crew working an
   area while the escort patrols nearby and rushes to defend them.
   - **Leaders:** Security and Mercenaries of a higher tier (Sergeant, Warden, Veteran, Elite: tier 1 and up) can
     lead; the top tier (Warden, Elite) leads MaxSquadSize + 2 members, the others MaxSquadSize (the leader not
     counted). One escort per VIP.
   - **Setup:** "Escort me" on a leader in the crew screen. The leader recruits itself, at the start and to refill as
     members are lost: first members of this escort left without a leader, then reserve Security and Mercenaries,
     then posted Security (taken off their post, which they keep for standing down). Recruits follow the joining
     rules: deployed within 1 km walk over, the others appear at a faction medical room or survival kit within 1 km
     of the VIP. Without one, no backup arrives. The leader joins the same way.
   - **The VIP** is the player; the protected group is the VIP, the VIP's own squad and the escort itself.
   - **Patrols, the leader's call:** one or two members (the leader may be one) guard close, within 5 m of the VIP,
     fighting within 10 m of it; the rest patrol a perimeter about 40 m out, spread around it, walking their arc on
     ground they can reach (on the VIP's grid group, or the planet surface; in open space the perimeter pulls in).
     The leader decides the split and who goes where, and splits again when members come and go, announcing it with
     a radio line and an emote (EmotePointLeft/Right/Forward/Back toward the perimeter; EmoteAssistCome when formed).
   - **Rushing in:** when anyone in the protected group takes damage, or a hostile character comes within 60 m of
     them, the perimeter patrol goes for the attacker (as an Attack, then back to patrolling); the close guard stays
     and fights by the VIP. The leader calls it (EmoteCharge or EmotePointAggressive, and a radio line).
   - **Orders:** the escort takes only the player's Attack (`/hh attack` and its key also send the escort, Security
     and Mercenaries all fighters); otherwise the leader decides. `/hh squad` reports the escort too;
     `/hh standdown escort` and the crew screen's Stand down on the leader send the whole escort back, on a member
     that member only. Stand down is as in Phase 7: post within 200 m walk, else standby there, else reserve.
   - **VIP away** (logged off, dead, over 1 km on foot): the escort holds and waits, as squads do; boards the VIP's
     ship as squads do; the VIP leaving the faction stands the escort down.
   - **The leader dies:** the highest-tier member who can lead takes over (the size follows its tier); members beyond
     that size carry on leaderless, patrolling and defending the VIP, and are the first recruited back when a slot
     opens. With no member able to lead, the escort stands down.
   - **Records:** members point to the leader's record (crew identities change on every deployment); the server
     publishes the leader's current identity, the VIP, and each member's patrol (close or perimeter, and its place).
   - **Medics in a squad** (same day): their own squad first, then any player or crew of the faction or an allied
     faction (Friends; peace alone makes factions Neutral) near the medic, on a grid or not.
   - Work order: Core (records, escort rules: who leads, size, the split, refill order, takeover; the reconciler;
     requests and chat) with harness checks; the server; the plugin (close guard, perimeter patrol, the threat watch,
     rushing in, leader emotes) and the tree; the client (screen button, `/hh standdown escort`); scenarios (forming
     and recruiting at a kit, the split, the perimeter patrol, rushing to an attacked VIP, takeover when the leader
     dies, the medic treating an ally).
8. **Pilot:** both flight drivers and the panel. Offline-Server scenario: an RC-driven flight to a GPS point with a
   seated pilot. (Done 2026-11-27; DESIGN.md "Pilots".) Deviations and additions:
   - **Deck walk:** near a planet the game can't path on moving grids at all, so the plugin's `HH_GotoUntilArrival`
     walks the floor cells.
   - **Stuck pilots** are put into the helm seat (user).
   - **Rovers** measure distance along the ground.
   - **The pilot switches on the AI blocks it flies with.** The helm's own grid wins over subgrids.
   - **Teleported seating** records no exit inside the seat.
   - **Scenarios fly Workshop vehicles** (user), small and large grid: two rovers and a fighter on a moon spawned
     in code, and two large ships in space, readied by their owner with thrusters on.
   - **Researched 2026-11-27** (.claude/docs/pilot-research.md). User decisions, 2026-11-27:
     - **Ships stay player-owned**, shared with the faction. The helm assignment links pilot and ship; no crew
       ownership, `BuiltBy` unchanged.
     - **Standby in flight:** the flight continues and arrival is still reported. The pilot reappears seated at the
       helm when a player comes within redeploy range.
     - **Carrier fighters** (launch, fight, return, dock) are a later phase.
     - **Squad pilots** fly the leader's ship or drive the leader's rover. A squad pilot stays in the vehicle when
       the leader gets out, unless the squad is ordered to disembark (`/hh disembark`: everyone aboard gets out,
       the pilot too). Its vehicle can be ordered to hold a position or follow the player: while the pilot is at
       a helm, the squad's Hold and Follow apply to the vehicle. My calls: Regroup brings the vehicle to the leader;
       Attack closes in as an escort vehicle rushes; `/hh fly <GPS>` flies it to a marker with the leader aboard.
     - **Escort pilots** only crew a posted ship or rover as part of the escort. The leader decides: the vehicle
       holds a defensive position covering the VIP while the VIP stays put, and patrols a wider ring while the VIP
       moves (rover 100 m, ship 200 m).
     - **Rushing a threat:** a vehicle closes in, strafing and zigzagging to avoid incoming fire while avoiding
       collisions; its turrets do the fighting.
     - **Rovers:** the game's autopilot drives thrusters and gyros only, never wheels, so the seated pilot works the
       cockpit's controls (`MoveAndRotate`, a player's keys). It steers straight at the goal, slows on slopes,
       brakes when a ray ahead hits something, and reports "can't get through" after 15 s without progress.
   - **Drivers, my calls:** the AI Flight + Task pair if the grid has both, else a Remote Control, else the rover
     driver for a grid with wheels in natural gravity. The mod drives all three (they work without the plugin).
   - Work order:
     1. Core: the flight order (destination, speed capped by tier, driver, state), rules, chat words (`/hh fly`,
        `/hh stop`), records and assignment fields, standby with a flight, the escort vehicle's hold, ring and rush
        points. Harness checks.
     2. Server: the three drivers, supervision (seated or on standby, helm alive, arrival, abort), radio lines, the
        redeploy into the helm seat, escort vehicles.
     3. Client: the crew screen's pilot panel (the viewer's GPS markers, speed, Fly and Stop), chat.
     4. Plugin and tree: a pilot stays seated while flying; a squad pilot takes a free helm when the leader boards.
     5. Scenarios: an RC flight with a seated pilot, an AI-block flight, a rover drive on a spawned planet, standby
        in flight, a squad pilot flying the leader's ship, an escort vehicle's patrol.
   - **Research first: crew-owned ships** (user, 2026-11-26). Example: a pilot owning a single-passenger ship with
     no player owner, as a player's escort. Do a detailed research and creative pass on which features this
     approach gives, compared with others (such as a faction-shared ship that a player owns), and on what crew
     ownership should achieve: owner, `BuiltBy` (PCU and block limits), or both. Constraints known now:
     - `OwnershipPass` would hand a fully crew-owned grid to the faction leader within 5 min, so crew ships would
       need an exemption;
     - each deployment is a new identity, so ownership would have to move on deploy, standby and death;
     - trash removal and PCU rules for NPC-owned grids need checking in the game code.
   - **Also to research then** (user, 2026-11-26): fighter pilots flying from a carrier ship, and standby and
     deployment for a pilot in active flight (today a bot without a player near goes to standby).
   - **Later phase, research first: crew field jobs** (user, 2026-11-27): support crew mining (hand drill),
     scavenging (grinding wrecks) and exploring, as new jobs for a player's squad working an area.
     **Researched 2026-11-27:** .claude/docs/field-jobs-research.md (engine facts, prior art, a proposal).
     User decisions, 2026-11-28:
     - **A seventh role, Miner** (user). It is support crew with a pistol, like the others.
       - Tiers: Prospector 15k with a basic HandDrill, Driller 30k with HandDrill3 (harvest ×1.2), Foreman 60k with
         HandDrill4 (×1.4).
       - It can be posted at a refinery, an ore detector, a cargo container or a connector (one crew member per
         block).
       - **Posted**, on Duty it mines the ore set for it within an area around its post grid on a planet, and hauls
         to that grid's cargo. Meals, free time and sleep are as for other crew.
       - My calls: the ore is set on the crew screen or with `/hh mine <ore>` aimed at its grid; the area is a
         setting of about 100 m.
     - **Squad orders** are aimed like Attack: `/hh mine [ore]`, `/hh salvage` and `/hh explore`, with keys and radio
       lines. Combat comes first.
       - Jobs by role: Miners mine, Engineers salvage, Quartermasters pick up loose ore and parts and haul loads,
         Medics keep treating, fighters guard. Anyone scouts.
     - **Mining:** a named ore is found within 20 m of the area by reading the voxels, as a hand drill's detector
       does. Without a name, the crew dig what is at the aimed point. Ore is picked up from the ground with the
       player's own pickup call.
     - **Salvage** covers unowned grids and grids of factions at war with the leader's. The reputation the game takes
       for grinding is charged to the leader, as if the leader ground it. Neutral and friendly grids are refused.
     - **Tools come from the tier,** like the engineer's welder: the Miner's drills above, and a grinder of the
       engineer's tier level (basic, Enhanced, Elite).
     - **Hauling** goes to a faction cargo container on the leader's vehicle, else the nearest faction cargo within
       the area. With none, the crew say so and stop.
     - **Exploring:** every scout reports ore deposits (within 20 m of its path), unowned or hostile grids it sees
       (GPS markers) and threats (radio). Its role decides what it seeks first and reports in most detail:
       - fighters sweep wide for threats;
       - engineers look for wrecks;
       - quartermasters and miners look for ore;
       - medics stay closer and report threats near the squad;
       - pilots scout from their vehicle on a wider ring.
     - **Planets and moons first.** Asteroids and wrecks in open space come later, after a jetpack-autopilot
       scenario.
     - Suit power: crew recharge at a kit, a medical room or a powered seat, as players do (about 15 minutes of
       drilling per charge).
     **Built 2026-11-28 (Phase 10)**, DESIGN.md "Field jobs": the Miner role, posted mining and hauling, the three
     squad orders with keys and radio lines, salvage with the leader's reputation, Explore markers, recharging at
     life support; scenarios `PostedMinerMinesAndHauls` and `SquadFieldJobsOnMoon`. Finished 2026-12-03: recharging
     in a powered seat (built in Phase 11; scenario `LowEnergyRechargesInSeat`; O2/H2 only from a conveyored cockpit
     or cryopod, user), and `/hh mine <ore>` aimed at a grid setting its posted miners' ore (checked in
     `PostedMinerMinesAndHauls`).
9. **Docs and release:** (Done 2026-11-27, but for the ConsumablesAnimated dependency, which waits on the user's in-game
   check. The docs are updated, the finds are in the catalog, the mod is deployed to the local Mods folder and the plugin
   to Pulsar Legacy and Interim. There is no Workshop upload; it was not part of the plan.)
   - Update DESIGN.md, README and CLAUDE.md. CLAUDE.md's "no runtime tests" becomes "Offline-Server scenarios yes,
     the user does in-game tests".
   - Record the Workshop finds in the catalog: NPC Provider (BB) 3099943209, SEDivers NPC Framework 3218526897, AE
     NPC Dummies 2289675817, Nanobot Build and Repair (Maintained) 2111073562/3099489876, NE Build and Repair
     3654243388, rearth NPC's 2141716945, NPC Android Crew 1633058917, Crew Enabled 2803081060, MyCrew 3588218990,
     Living Crews 3842780236, Controllable Crew (Pepco Crew Framework) 3785733248, JSDefenseCrew 3841658261;
     emotes and animations (2026-11-26): ConsumablesAnimated 3192135324 (eating, drinking, medkit and powerkit
     animations, March 2024), EmoteFix 3250613272, SE gestures & new emotes 2101296835 (2020), Virakotxa's Lay Down
     Pose 311790454 (2014, outdated).
   - Mark ConsumablesAnimated 3192135324 as a Workshop dependency of the mod (eating at lunch), once the user has
     confirmed in game that it works today; never re-upload it.
   - Deploy the mod and the plugin, only when no SE process is running.
11. **Survival like players** (user, 2026-11-28; research in `.claude/docs/survival-research.md`). Crew have a
    player's six needs (health, energy, oxygen, hydrogen, food, radiation), by the world's settings and the suit's
    definition, and replenish them the player's way, only as needed. User decisions: needs carry over through
    standby; a squad member in critical need shelters alone; every crew member keeps a small kit, the quartermaster,
    medic and chef keep extras; thresholds in Settings with player-like defaults (energy, O2, H2 25%, food 30%,
    radiation 40%, health `InjuredThresholdPercent`); meals chosen by their effects without overeating; outside a
    fight medical supplies are spared (free regeneration, a healing meal, a block, then a kit; shelter before a
    radiation kit); support roles overlap and specialists get the bonus on their own duty.
    **Built 2026-11-28 (Phase 11)**, DESIGN.md "Survival": the crew suits with a player's needs, worn by the `_Vanilla`
    twins too (user: crew are like players with or without the plugin; the mod eats and uses kits on the spot without
    it), `SurvivalRules`, `Consumables`, `Provisions`, `RoleDuties`, `Vitals`; the plugin's needs watch, Needs
    branch, kit top-up and `CrewHazards`; the quartermaster supplying crew, the medic treating radiation, real meals,
    levels through standby; radio lines; scenarios `CrewEatsWhenHungry`, `HurtCrewEatsBeforeMedkit`,
    `LowEnergyRechargesAtKit`, `LowEnergyRechargesInSeat`, `CrewSuitUsesOxygen`. Added 2026-12-03 (user): defensive
    combat and falling back to recover, firing back, when a need other than hydrogen is low (`CrewFallsBackFromFight`),
    and a starving crew member resting in a bed or cryopod until food comes (`StarvingCrewRestsInBed`). Not covered by a scenario: radiation and shelter (the run's
    world has no solar radiation), squads sheltering, the supply roles for crew, the kit top-up and standby
    carry-over (DESIGN.md "Untested").
12. **Chef** (eighth role; tiers and prices picked when the phase starts). Posts: a Food Processor (queues ration
    recipes from produce in faction stores, as the engineer queues parts) or any kitchen decor block (the chef is the
    processor: it takes a recipe's ingredients from stores, works the recipe's time less its tier bonus, and stores
    the meal). Keeps a meal stock near the mess; in a squad carries extra meals and hands them to members in need,
    overlapping the quartermaster. Harness rules for recipes and stock; a scenario at a kitchen and at a processor.
    User decisions, 2026-12-03:
    - **Tiers:** Cook 15k, Chef 30k, Head Chef 60k. At a kitchen they cook at 1×, 1.5× and 2× a Food Processor's
      speed; the Head Chef also plans the menu for the crew's best meals.
    - **Menu:** the best meals the stores allow, for the crew it feeds, cooking the meals they eat whole (the rules
      they eat by), with a per-chef recipe override.
    - **Stock:** 4 meals per deployed crew member on its grid group (a Settings value), in faction cargo near the
      mess.
    - Ordering ingredients or whole meals comes with the Broker (Phase 14).
    - **Posts:** a chef posts at a Food Processor or a terminal kitchen block (`PostKind.Kitchen`; the inset kitchen,
      fridge, microwave, oven, food dispenser, vending machine) and cooks at the nearest kitchen block of any kind on
      its grid group, the non-terminal Kitchen, coffee machine, sink and bar counters included. The Food Processor is
      a chef's post only: engineers can no longer be posted there (one already posted keeps it).
    - **Work order:**
      - **Core:** `CrewRole.Chef = 7`; `PostKind.Kitchen = 10`; tiers with `CookSpeedPercent` (100, 150, 200) and
        `PlansMenu` (since renamed `Plans`); `Settings.MealsPerCrew`; the record's `Recipe` override; `Cooking` (meals worth cooking from
        each recipe's effects, cookable runs, the lower tiers' best meal now, the Head Chef's plan that gets the most
        meal value out of the stores, the stock still needed, the cooking time); `RoleDuties` (Cook main; meals for
        people secondary; extra meals).
      - **Mod:** `PostBlocks.Kind`; assignment fields; the crew screen's recipe button and `/hh cook <meal>`.
      - **Plugin:** recipes read from every assembler's blueprint classes whose result is food; at a working Food
        Processor post it queues the runs the stock lacks (less those already queued); else it fetches one run's
        ingredients, cooks at the nearest kitchen block for the recipe's time and stores the meals.
      - **Radio:** "cooked" and "no-ingredients". **Scenarios:** a chef cooking at a kitchen, and one queueing at a
        processor.
    **Built 2026-12-03 (Phase 12)**, DESIGN.md "Chef": the role, the Kitchen post, `Cooking` and `Recipe`, the Meal
    button and `/hh cook`, the plugin's `HiredHandsCrewActions.Kitchen` and the tree's Chef branch, the meal handout
    when no quartermaster is on duty (the quartermaster's people jobs, meals only), radio lines; scenarios
    `ChefCooksAtKitchen`, `ChefQueuesAtProcessor`, `ChefHandsOutMeal`. `RoleDuties.Takes` for the quartermaster
    treating when no medic is free was wired into the plugin on 2026-12-06 (`HH_PickPatientIfNoMedic`).
13. **Farmer** (ninth role; researched first: farm plot growth, `MyUseObjectFarmPlot`, the `IMyFarmPlotLogic` server
    calls). Posted at farm plots, it plants seeds from stores, keeps the plots supplied, harvests into stores and
    replants; the chef cooks what it grows. Tiers and bonuses from the research. **Researched 2026-12-03:**
    .claude/docs/farming-research.md (plots need water, power and a safe temperature, no light; the server's
    `PlantSeed` and `Harvest`; seeds from produce at a Food Processor; a proposal).
    User decisions, 2026-12-03:
    - **Order:** Chef (Phase 12) first, then Farmer.
    - **Tiers:** all three kinds of bonus: more plots tended and crop planning at the top, faster work, and yield
      beyond the game's roll. The lowest tier is already better than a player.
    - **The top tier orders seeds** that are out of stock or not grown (through the logistics role, below).
    - **Crops:** balanced for what the chef's meals need from current stocks, with a per-farmer override (crew
      screen, `/hh plant <crop>` aimed at its grid) like the miner's ore.
    - **Posts:** a farm plot or an irrigation system; it tends the faction's plots on its post grid and empties
      algae farms into the stores.
    - **Tiers** (user, 2026-12-05): Farmer 15k, Botanist 30k, Agronomist 60k (names lean agricultural with a
      technical edge). Plots tended 4 / 8 / 16; crops it tends grow 1.1x / 1.25x / 1.5x as fast (on the plot's own
      growth timer, while watered and the farmer is on duty); +1 / +2 / +3 produce per harvest on top of the game's
      2-4. The Agronomist plans crops and makes seeds.
    - **Hunter/gatherer away teams** (user, 2026-12-05): farmers are modestly armed, pistol / MR-20 / MR-20
      (`HH_Sidearm`, `HH_GuardLight`, `HH_GuardLight`). A new squad order, `/hh forage` (`SquadOrder.Forage`), sends
      the farmers to hunt wildlife (wolves, spiders) and gather wild bushes around the aimed spot, hauling to the
      leader's vehicle like a miner, while the others guard; on Explore, farmers also gather the bushes they pass.
      Bonuses over a player: x2 / x3 / x4 of what a bush or a kill gives (`ForageMultiplier`), within 100 / 150 /
      200 m (`ForageMeters`).
    - **Harvest at full health** (user, 2026-12-06): a grown plant below 100 health that is healing (watered, no
      extreme temperature) is left to heal first, since the game gives the full 2-4 roll only at 100. Engine facts: a dead wolf or spider keeps its loot (WolfLoot 1-4 raw mammal meat,
      SpiderLoot 1-3 raw insect meat) in the body, looted like a player does; `MyForageableEntity.Forage(collectorId)`
      puts a bush's 1 produce into the collector's inventory. Bushes exist as entities only in loaded sectors: near
      any bot on a dedicated server (physics sectors, LOD -1), near the camera in a local game (LOD 0).
    - **Built 2026-12-05 (Phase 13):** all of the work order below, and the hunter/gatherer away teams (Core:
      `SquadOrder.Forage` 8, `FieldJob.Forage` 7, tier `ForageMultiplier`/`ForageMeters`, assignment field 51,
      `Farming.ExtraForage`/`AnimalName`; plugin `HiredHandsCrewActions.Farm` and `.Forage`; scenarios
      FarmerHarvestsAndReplants, AgronomistGrowsAndMakesSeeds, FarmerHuntsWolf). DESIGN.md "Farmer". Open: picking
      wild bushes is untested (no Earth-like planet in the scenarios).
    - **Work order:**
      - **Core:** `CrewRole.Farmer = 8`; `PostKind.Farm = 11` (a block with `IMyFarmPlotLogic`, or an irrigation
        system); tiers with `Plots`, `GrowthPercent`, `BonusYield`, and `Plans` (the chef's `PlansMenu`, renamed:
        the top tier plans the menu or the crops); the record's `Crop` override; `Farming` (crop demand from the meal
        recipes against stocks and what is growing, the plots a farmer claims, the seeds to make while keeping
        produce back, growth and yield bonuses); `RoleDuties`.
      - **Mod:** `PostBlocks.Kind`; assignment fields; the crew screen's Crop button and `/hh plant <crop>`.
      - **Plugin:** on Duty it claims the nearest plots of its tier's count on the group; harvests grown and dead
        plants into its inventory with the bonus ("harvested", "crops-died"); empties algae farms; hauls produce
        to cargo; plants empty plots from seeds it fetches ("no-seeds" when none); an Agronomist queues seed recipes
        at a Food Processor ("queued"); reports a plot with a live plant and no water ("thirsty-crops"); speeds the
        growth of its plots. The quartermaster keeps feeding irrigation systems ice (they are O2/H2 generators).
      - **Scenarios:** a Farmer harvesting a grown plot, emptying an algae farm, hauling and replanting; an
        Agronomist speeding a watered plot's growth and queueing seeds.
14. **Broker** (tenth role; user, 2026-12-03; built after the Chef and Farmer, researched first): a financial and
    logistics specialist who procures items with in-game credits through the game's economy. It orders seeds and
    food for the chef and the farmer, and other items the crew or ships need. Other roles overlap: they can order
    too, at a less efficient rate, and defer to the broker when one is available. The chef can order ingredients
    or whole meals as needed; the top-tier farmer orders seeds. User decisions, 2026-12-03:
    - **Two ways to order:**
      - in person at a store block while its grid is docked at a station (the player's way, at station prices);
      - otherwise a remote order from the nearest friendly trade station, at its price and stock plus a delivery
        fee, arriving after a delay set by distance.
    - **Paying:** the broker buys for the whole faction, crew and ships from the faction balance, at a discount
      (its bonus). It can ask the faction's players for funds.
    - **Radio:** balance transactions get flavour lines, not too many.
    - Research found (2026-12-03, `MyStoreBlock`, `MyBankingSystem`): a store sale moves items into the buyer's
      inventory or a grid it owns that is connected to the station, and moves credits from the buyer's account to
      the station's faction. Factions have accounts. Nothing in the game orders remotely.
    - **Researched 2026-12-06:** .claude/docs/broker-research.md (store prices against cost, reputation bonuses,
      the server halves of a purchase and a sale, contracts held by an identity, 3 per identity, mods' contracts).
    - **Away teams** (user, 2026-12-06): a broker in a squad works the economy station the squad is at.
      - **Tiers:** Middleman 20k, Broker 40k, Arbitrageur 80k.
      - **Money:** the faction's balance pays for trades and contract deposits and takes the earnings.
      - **Price tips** in chat to the leader: the top 3 deals when the squad reaches a station, again after each
        economy tick. A deal is a store offer under cost or an order over cost; the tiers also compare with 0 / 3 /
        all stations the faction visited (the Arbitrageur's cross-station trades).
      - **Trading:** buys 5 / 10 / 15% under and sells 5 / 10 / 15% over the store price (haggling, this mod's own
        rule, on top of the station's reputation bonus). It buys the crew's and faction's needs (ingredients, seeds,
        kits, supplies) and a wish list (`/hh want <item>`), only at or under cost; it sells a sell list
        (`/hh sell <item> [keep N]`) from the vehicle's cargo, keeping the reserve, only to orders at or over cost.
        Goods go to and come from the squad's vehicle while it is connected to the station (as a player's store
        needs), else only what the broker carries.
      - **Contracts:** +10 / +20 / +30% reward on contracts it takes; the Arbitrageur also arranges private
        acquisition contracts for what the station orders, at the order price +30%. It holds the contracts it can
        finish itself (deliveries it carries, acquisitions from the vehicle's cargo) on its own 3 slots; contracts
        that need the player (ship hauling, combat, escort, find, repair, salvage) are taken in the leader's name.
      - **Authorization** per broker (its crew screen or chat): Off / Ask / Auto for buying, selling and each
        contract category (deliveries, acquisitions, ship hauling, combat, escort, find, repair, salvage), and a
        per-deal credit cap. Ask: it proposes in chat and the leader confirms. Off by default.
    - **Built 2026-12-06 (away teams):** Core (`Brokerage`, `BrokerAuthority`, `TradeLists`, the role, `PostKind.Trade`,
      record fields 50-52, assignment fields 52-57, `RequestKind.Broker`/`DealAnswer`, `/hh broker|want|sell|deal`,
      the Trading button), the mod's handling, the plugin's `BrokerWatch`, radio lines, harness checks and the
      `BrokerTradesAtStation` scenario (DESIGN.md "Broker"). Needs are the squad's kit items for now; ingredients,
      seeds and the faction's supplies come with home ordering. The Arbitrageur's arranged deals are sales at the
      order price +30% under its acquisitions authority, without a contract entry. Home duties were built the same day
      (below); contracts other than an acquisition from the broker's pack are untested in game.
    - **Home duties** (user, 2026-12-06): a posted broker on duty orders for its base (its post grid's group).
      - **In person** when the post grid is docked to a station: it trades as an away team does (needs, wish list,
        sell list, tips), without contracts.
      - **Remote orders** otherwise, from the nearest station with the item in stock of any NPC faction not hostile
        to the player's (no visit needed). The goods appear in the post grid's cargo after the delay; the stock is
        held at order and the credits are taken on arrival (a restart loses time, never money).
      - **Fee and delay** (Settings): 5% of the goods + 1 SC per km; 1 min + 1 min per 50 km, no cap.
      - **Needs:** meals (meal packs for the stock the chef can't cook; raw meat when it completes a chef's
        recipe), kit supplies (medkits, powerkits, bottles to fill the base crew's kits, with the supply roles'
        extras), seeds for empty plots; plus the wish list. Engineers' parts are not ordered.
      - **Wish amounts:** `/hh want <item> [N]` keeps N in stock (the base's stores at home, the vehicle's away);
        without N, one cap's worth per price change, away only.
      - **Overlap:** when no broker is on duty in the faction, the chef orders meals and raw meat, the Agronomist
        seeds and the quartermaster kit supplies, with their own Trading button (Off / Ask / Auto, cap), no haggling
        and double the fee.
      - **Ask at home:** any faction manager answers with `/hh deal yes|no` (the oldest open home proposal, when the
        sender has no broker in their squad); an item is proposed again at most every 10 minutes.
      - **Scenarios:** home ordering, and broker contracts (a mod-added acquisition at the test station).
    - **Built 2026-12-06 (home duties):** Core `Procurement` and `OrderKind`, wish stocks (`TradeLists`, `/hh want
      <item> [N]`), Settings `DeliveryFeePercent`, `DeliveryFeePerKm`, `DeliveryBaseSeconds`, `DeliveryKmPerMinute`
      (assignment fields 58-61), `Rules.OrderProblem`, `RosterView.Orderers` and the Ordering button, `/hh broker|want|
      sell` aimed at a base, home answers to `/hh deal`; the plugin's `OrderWatch` (needs, remote orders, deliveries)
      and posted brokers trading in person at a docked base; radio lines; scenarios `BrokerOrdersForBase` and
      `BrokerFillsAcquisition` (DESIGN.md "Broker"). The contract scenario found two engine traps, now handled: a bot's
      identity has no bank account, and the game's million-credit achievement check throws for a bot's account.
      Also done then: the quartermaster treating when no medic is free (`HH_PickPatientIfNoMedic`).
15. **Wages** (user, 2026-12-03; built 2026-12-07): crew are paid from the faction balance, partly in place of the hire price.
    Wages affect whether crew stay (crew may quit). Crew order their own kits and supplies from their personal
    balance, while the broker buys for the faction.
    - **Also in Phase 15** (user, 2026-12-06):
      - **Morale:** pay is one input, along with meals (a chef's versus a ration pack), an own bed, crewmates' deaths
        and won fights. Morale shades banter and work speed a little; crew quit when it stays low, not at one late wage.
      - **Faction ledger:** a daily radio summary and `/hh ledger` of what wages, orders and contracts cost and earned.
      - **Experience and promotion:** crew gain experience on the job, rise a tier and ask for a raise.
      - **Remembering the dead:** a death lowers morale, crewmates mention the dead in banter for a while, and the
        crew screen keeps a memorial list.
    - **Decisions** (user, 2026-12-07):
      - **Pay:** half the tier's price to hire, then 1% of the tier's price a day (Guard 7,500 + 150 a day, Elite
        50,000 + 1,000), from the faction's account at the start of each routine day (the sun rotation).
      - **Unpaid:** the wage is owed and paid first at the next payday, as far as funds allow (not between paydays);
        each unpaid day lowers morale more.
      - **Own money:** crew order missing kit items for themselves, save up for the next tier's gear, and buy drinks
        and snacks for their breaks.
      - **Quitting:** morale under 25 for 3 days: notice on the radio, gone the next day if still low.
      - **Promotion:** crew whose next tier has better gear (a tool, field tool or weapons) buy it first; with it and
        the experience (10 days on the job to tier 2, 30 more to tier 3; notable work adds a little) they ask for the
        raise with a deal prompt. Yes: promoted. No: they stay, morale drops, they ask again in 3 days.
      - **Work speed:** morale moves it up to 10% either way.
      - **Ledger:** a daily radio summary, `/hh ledger`, and a ledger page in the crew screen.
      - **Old worlds:** wages on by default; Settings `Wages` false turns wages, morale and promotion off.
    - **Design** (2026-12-07):
      - **Settings:** `Wages` (true), `HireFeePercent` (50, with wages on); per tier `Wage` (-1: 1% of the price) and
        `ExperienceDays` (-1: 0 / 10 / 40 by tier index).
      - **Record fields 53-60:** `Balance`, `Owed`, `Morale` (0-100, new and old crew start at 60), `LowDays`,
        `Notice`, `Experience` (tenths of a day), `Gear` (next-tier items bought), `RaiseAfterDay`.
      - **Core `Payroll`** (harness): the day index, paying the owed then the day's wages while the faction's balance
        lasts (longest-serving first), the hire fee. **Core `Morale`**: daily (pay +4 / unpaid -6 per owed day up to
        -20; own bed +2 / none -2; drift a tenth of the way to 60) and on events (cooked meal +2, ration 0, hungry -4,
        drink on a break +2 up to twice a day, a target down +3 up to +6 a day, a crewmate's death -10 in the same squad
        or grid group, -4 elsewhere in the faction, promotion +10, declined -8); the mood (content 70+, unhappy under
        30) and the work factor (0.9-1.1). **Core `Promotion`**: experience (+1 a day assigned; notable work +0.1, at
        most +0.5 a day), the next tier's gear (`Tool`, `FieldTool`, the weapons of its loadout not in the current
        one), ready = experience and gear. **Core `Ledger`**: per faction, today's and yesterday's sums by category
        (wages, hiring, orders, trades bought and sold, contracts), the one-line summary. **Core `Memorial`**: the dead
        (name, role, tier, day, place), banter mentions for 5 days.
      - **Mod:** payday and the daily morale and experience pass at each day's start (state lines W, L, R); quitting
        (notice, then the record goes as at a stand-down and the identity leaves the faction); raise prompts through
        the deal prompts (`AnswerNamedDeal`); deaths into the memorial and morale; mood-tagged banter (`Mood` on line
        sets) and "remember" lines; `/hh ledger`; the morning summary from a broker, else a quartermaster, else the
        longest-serving crew member.
      - **Plugin:** assignment fields 62-66 (`Wages`, `Balance`, `Upgrade` = gear to buy, `WorkPercent`, `Drinks`);
        `PurseWatch` orders the crew member's own kit shortfall (what the stores can't top up), its upgrade gear and
        break drinks from the nearest station, into its own inventory at its post, paid on delivery from its balance
        ("bought-own"; the mod deducts); brokers stop ordering crew kits while wages are on; a drink in the pack is had
        on free time ("had-drink"); "ledger" events with the amounts of orders, trades and contracts.
      - **Screens:** the crew screen shows pay, balance, morale and experience, with **Ledger** and **Memorial**
        buttons opening Rich HUD windows.
    - **Built 2026-12-07:** Core `Payroll`/`PayResult`, `Morale`/`QuitStep`, `Promotion`, `Ledger`/`LedgerCategory`,
      `Memorial`/`Fallen`, `Loadouts.Weapons`, line `Mood`; record fields 53-60, assignment fields 62-64, view lines
      G/J/E, `RequestKind.Ledger` 29, the hook's "newday"; `ServerCore.Wages`; plugin `PurseWatch`, "meal" and
      "ledger" events, treats on breaks, no crew kits ordered by bases with wages; the screen's wage line and
      `TextWindow`; radio lines. Harness 2034; scenarios `WagesPayday` and `CrewBuysOwnKit` (DESIGN.md "Wages").
      Not done: work speed for tools (welding, drilling and grinding run at the game's speed).
    - **Before Phase 15** (user, 2026-12-06):
      - **Release prep:** git and a GitHub repo, the folder renamed to SE-HiredHands, a Workshop page and thumbnail,
        the plugin version in both places (`Version.Build.props` and the `Plugin.cs` attributes), and the PluginHub
        and MagnetarHub listings, which build from a public GitHub repo. Done 2026-12-06 (private repo
        Denney-tech/SE-HiredHands); still open: the folder rename (the user's) and publishing, which waits on the
        user.
      - **An in-game test pass** from TESTING.md (open; the user's).
      - **Controls instead of chat commands** (after the two above; chat stays as a fallback):
        - **Talk to crew:** aim at a crew member and press F to open its screen or a quick menu. A living character
          has no use action in vanilla (`MyCharacter` as `IMyUseObject`: only dead bodies), so nothing clashes.
        - **Command wheel:** hold one key for a wheel of squad orders in place of the Ctrl+Alt keys.
        - **Deal prompts:** Y or N on screen while a deal waits, and a list of open deals in the crew screen.
        - **Lists in the crew screen:** searchable item lists with stock steppers for wish and sell lists, and the
          broker's authority and cap. Typed text comes from `IMyInput.TextInput`.
        - **Built on Rich HUD Framework** (user, 2026-12-06): DarkHelmet's (GitHub ZachHembree) Rich HUD Master,
          Workshop 1965654081, becomes a required dependency. Before building, check its recent comments against the
          Workshop rule, and read the client API and its licence. Without it loaded, the mod falls back to chat and
          the existing crew screen.
        - **Keys** (user, 2026-12-06): the wheel opens by holding **mouse button 5** (the user's mouse 4 is bound to
          the Terminal; the free keyboard keys are all on the right). Talk-to-crew uses the game's Use control. The
          Ctrl+Alt order keys move into Rich HUD binds with the same defaults; `Keys.txt`, when present, is read once
          to carry the player's changes over, then retired. `/hh keys` points to Rich HUD's settings.
        - **F quick menu** (user): a small menu at the crew member (Follow me, Wait here, Take into my squad, Stand
          down, Open crew screen); the full screen is one entry.
        - **Deal prompts** (user): answered by clicking on the prompt.
        - **Design:**
          - Rich HUD client 1.3.0.0 (MIT, Zachary Hembree) is copied unchanged into `Data/Scripts/HiredHands/RichHud/`
            with its licence; lint leaves it alone. The game compiles mods as C# 6 (`MyScriptCompiler`), and so does
            the client.
          - `RichHudClient.Init` from `ClientCore.Start`; everything below builds in its init callback. Without Rich
            HUD Master, `SquadInput` and `Keys.txt` keep working as now.
          - The choices behind each control (wheel entries, quick-menu entries by the crew member's state, prompt
            expiry, item-list filtering, the `Keys.txt` carry-over) go in `Core` with harness checks; the game side only
            draws and sends the existing requests.
          - F: a living character's Use does nothing in vanilla. The client sends `RequestKind.Interact` with the
            character's entity id; the server answers only for its own faction's crew within reach, with the entries
            to show.
          - Deal prompts: on a crew member's `deal-offer` the server sends the proposal to whoever may answer (the
            squad's leader; at a base, faction managers in radio reach) and withdraws it when the deal closes.
          - Item lists: a Rich HUD window opened from the crew screen's Trading button area, with a search box and
            stock steppers, sending the same `Broker` requests as chat.
          - Untested in game: everything drawn (the scenarios run a dedicated server without a HUD).
        - Block toolbar actions: skipped (user).
        - **Built 2026-12-06:** Rich HUD client 1.3.0.0 vendored (`.editorconfig` marks it generated; MDK01 still
          checks it); Core `WheelMenu`/`WheelEntry`/`WheelAction`, `QuickMenu`/`CrewContact`, `DealPrompts`/
          `DealPrompt`/`DealClosed`, `ItemListModel`; `RequestKind.Interact`; codec tags K, D, X; server
          `ServerCore.Controls` (Interact, prompts) and named deal answers; client `Game/Client/Hud/` (`HudControls`,
          `CommandWheel`, `QuickMenuBox`, `DealPanel`, `ItemWindow`); the crew screen's Lists button; `Keys.txt`
          carry-over to `Binds.xml`. Harness 1924; the broker scenarios pass. Open: Rich HUD Master's Workshop
          comments (Steam rate-limited the read), and making it a required item when publishing. Mod emotes can't go on the toolbar (`MyToolbarItemEmote` needs a
          Steam inventory item).

16. **Phase 16: helmetless crew** (user, 2026-12-07; done 2026-12-08, DESIGN.md "Helmetless crew"; the
    changing-models item below stays for later). Models whose definition sets `NeedsOxygen` (breathe the air around them; no helmet to close, e.g.
    `Astronaut_Nosuit`) become allowed, with life support handled. Today `Rules.AirProblem` refuses them; models
    with a sealed suit, the B1 droid among them, already work.
    - **Spawning:** such a crew member spawns only where the air is breathable (a planet's atmosphere or a
      pressurized room; the game's oxygen at the point); otherwise it stays on standby and the player gets a notice
      saying why.
    - **Short of air:** low environment oxygen becomes a need like the others (radio line, then care). It seeks a
      pressurized room or a pressurized seat, and as a last resort a working cryo chamber (a cockpit to the game).
    - **Doors** (user): it may shut ordinary doors, and press button-panel buttons that drive doors or hangar door
      groups (often several buttons inside and outside), to seal its room. Airlocks on timers are cycled through their
      buttons once, then it waits for the timers to finish; it never presses a button again while a cycle runs.
    - **Squads and away teams** (user): they may join, but on airless ground they stay aboard the vehicle in a
      pressurized seat, and the crew screen warns before you take them.
    - **Later, researched first** (user): crew changing models to put on or take off a helmet (a suited and a
      suitless model of the same person) as the place needs; the medical room's model change is the game's way.
    - **Research done 2026-12-07** (`.claude/docs/helmetless-research.md`). User decisions the same day:
      - **Airlocks, all crew:** any crew member whose route crosses a button- or timer-driven airlock door uses the
        button on its side and waits for the cycle, instead of the game's direct door opening (a patch on the bots'
        route door opening). Helmeted crew must not vent the rooms helmetless crew live in.
      - **Without the plugin:** a helmetless model spawns in its tier's sealed suit (logged, as for a model that
        doesn't fit its tier) and keeps the chosen model on the record.
      - **Vacuum posts and work:** a post without air is accepted with a warning and spawning waits for air; jobs in
        vacuum (outside welds, airless field jobs, patients outside) are skipped.
      - **Threshold:** air below 60% is low (radio line, go to air); critical at the game's 50%, where damage
        starts. A Settings value like the other needs.
17. **Mod compatibility** (user, 2026-12-09; done 2026-12-10, PR #3; DESIGN.md "Mod compatibility", plan and
    research in `.claude/docs/mod-compat-plan.md`): other mods' bot definitions (the plugin picks the model), items
    and blocks chosen by what they do, other crew mods as crewmates (Living Crews, Controllable Crew, AiEnabled),
    iSurvival's needs, the Water Mod, and a warning for Daily Needs Survival Kit.

**Later phases, after Wages and carrier fighters** (user, 2026-12-06; tiers, words and details decided when each
starts):
- **Battle stations:** one command sends combat crew to combat posts, medics to readiness and the rest to shelter; an
  all-clear sends them back.
- **Crew board:** an LCD app with the roster, duty, low needs, orders on the way and the ledger.
- **Traits on hire:** one or two traits per hire (brave, glutton, lazy, chatty...) that nudge behaviour and lines,
  shown on the hire contract.
- **Load test:** a scenario with about 30 crew on one base measuring the plugin's cost per tick.
- **Downed, not dead** (researched first: the ModAPI damage hook, and how the vanilla combat tree treats a downed
  target): at 0 health crew collapse and bleed out for about a minute; a medic, quartermaster or player revives them
  with a medkit. Death stays permanent after bleeding out, and in vacuum or explosions.
- **Problems report:** `/hh problems` lists each blocked crew member and why (no parts, seeds or food, no bed, no
  station sells it); the crew board shows the same list.
- **Compatibility research** against the Workshop versions that work at the time: Modular Encounters Systems (NPC
  spawns and stations), WeaponCore/CoreSystems (guards' weapons, quartermaster ammo) and Nanobot Build and Repair
  (overlaps engineers). AiEnabled was covered in Phase 17 (MES only loaded alongside it there).
- **RPG-style crew** (user, 2026-12-07; researched first, a large change to the role and tier system): each crew
  member for hire has starting stats, skills and affinities and a growth cap, and gear that suits them (a fighter
  leans to Security or Mercenary kit, a scientist to farming or engineering). Once hired they spend experience and
  credits on themselves: attributes and skills rise, gear improves, and they move to stronger models with skins
  that suit what they are good at (Phase 15's wages, experience and promotion are its first step). Models get a
  kind (human, droid and so on) that a crew member never leaves; within its kind it may change outfits through the
  day, wearing a space suit only when it expects vacuum. Other mods' models need care here.
  - **Moved to Spacefarer** (user, 2026-12-10): the research (2026-12-10, widened to players' progression and
    customization) led to a separate RPG mod with its own plugins, Spacefarer (`~/Projects/SE-Spacefarer`,
    github.com/Denney-tech/SE-Spacefarer). Its research and plan are in that repo's `.claude/docs/research.md` and
    `.claude/docs/plan.md`; it starts with modular gear and offers an API for other mods.
  - **Integration waits on a Spacefarer milestone, to be set (TBD):** Hired Hands crew wear and earn Spacefarer gear
    through its API once Spacefarer reaches that milestone. Until then nothing RPG-related is built here.
- **Hiring by station type:** a station's type sets which roles it offers more of (mining: Miners; trading: Brokers;
  outposts: Mercenaries and Security), and a hire raises the player's reputation with that faction a little.

## Critical files (after the rename)
As planned before Phase 1, kept for the record: several names changed while building (no `ModelGroups.cs`; health
bands are `Core/HealthBand`). The code and DESIGN.md are the current layout.
- **Mod Core** (`Data/Scripts/HiredHands/Core/`):
  - new: `Roles.cs`, `StandSpot.cs`, `ModelGroups.cs`, `Routine.cs` (shift schedule), `Assignment.cs` (registry
    codec), `Squad.cs` (orders, formation slots, rules), `PilotOrder.cs`;
  - changed: `Settings.cs`, `CrewRecord.cs` (was `MercRecord.cs`), `RecordCodec.cs`, `Offer.cs`, `Rules.cs`,
    `Reconciler.cs`, `MessageCodec.cs`, `Ui/CrewScreenModel.cs`.
- **Mod Game:**
  - changed: `Server/ServerCore.cs`, `Server/HireOffers.cs`, `Server/BotFactory.cs`, `Client/ClientCore.cs`;
  - new: `Server/PluginLink.cs`, `Server/ModelCatalog.cs`, `Server/Flight/*Driver.cs`, `Server/Crew.cs` (routine
    and squad supervision), `Server/CrewPosts.cs` (assign and release posts and beds; find a member's post,
    bed and helm), `Client/SquadInput.cs` (chat commands, keybinds, target raycast).
- **Mod data:**
  - changed: `Bots_HiredHands.sbc`, `ContractTypes_HiredHands.sbc`;
  - new: `AIBehavior_HiredHands.sbc`, `ContainerTypes_HiredHands.sbc`, `Characters_HiredHands.sbc`,
    `Stats_HiredHands.sbc`, `EntityContainers_HiredHands.sbc`.
- **Plugin:** `Plugin/` (actions class, registry, link, the stuck and left-behind watch, squad and job helpers). It
  shares the mod's `Core` sources (`TextCodec`, `Assignment`, `Squad`).
- **Tools:** the harness checks; SE Offline `bt-check`; new `~/Projects/SE-Offline-Server`.
- **Reuse:** `Announcements` and `RadioReach` (radio lines); `Rules`; `Settings.Validate`; `CrewScreenModel`;
  `RadioScan` group keys; `Net`.

## Verification
- **Gates per phase:**
  1. mod preflight (PowerShell 5.1);
  2. MDK2 `--no-incremental` (no MDK01, no new lint warnings);
  3. harness;
  4. the plugin builds (Pulsar net10, net48 and Magnetar) with their analyzers;
  5. SE Offline `bt-check` and `bot-model`;
  6. SE Offline-Server scenarios.
- **Rename check:** after Phase 0, a repo search finds `Mercenar` only in the Mercenary role, its tiers and its
  subtype.
- **The user tests in game.** DESIGN.md keeps an "Untested in game" list: Pulsar and Magnetar loading on the user's
  machine, the visual quality of navigation and animations, the keybinds, and multiplayer clients.
- **Housekeeping:** clean up every server and test process the harness starts, and confirm none are left. Deploy
  only when `Interim.exe`, the Legacy launcher and `SpaceEngineers` are not running.
