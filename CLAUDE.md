# Hired Hands: working instructions

A Space Engineers 1 ModAPI mod plus a server plugin (`Plugin/`, Pulsar and Magnetar): hire NPC crew at economy
stations into your faction and assign them to your grids. It was called "NPC Mercenaries" until 2026-11-21; Mercenary is now one crew role.
**Read [DESIGN.md](DESIGN.md) before changing behaviour.** It is the current-truth document, with the engine facts
and the state table. This file covers how to work in the repo.

## Layout
- `Data/Scripts/HiredHands/Core/`: pure C# with **no game types** (records, codecs, settings, rules, the
  reconciler, the crew screen's UI model). The harness compiles these files unchanged, so keep them free of
  `Sandbox`/`VRage` references.
- `Data/Scripts/HiredHands/Game/`: everything that touches the game (session, server, client, screen).
- `Data/Scripts/HiredHands/RichHud/`: Rich HUD Framework's client 1.3.0.0 (MIT), vendored unchanged. Never edit it;
  update by copying a newer release over it. Our controls on it are in `Game/Client/Hud/` (DESIGN.md "Controls").
- `Plugin/`: the server plugin (CometWorks server-plugin-template layout; read `Plugin/README.md`). It compiles the
  mod's `Core` sources unchanged, so `Core` stays C# 6 and game-free for both.
- The bot data (`Data/AIBehavior_`, `Bots_`, `Characters_`, `ContainerTypes_HiredHands.sbc`) is generated: edit
  `tools/botdata/Build-BotData.py` or `tools/botdata/CrewBranches.xml` (the crew's tree branches), then run
  `python tools\botdata\Build-BotData.py`, never the .sbc files. After a game update, rerun it to pick up Keen's
  combat tree; `--check` fails when an output is stale. `BotFactory` re-initialises definitions from
  `Bots_HiredHands.sbc`, so each must stay a full copy of vanilla CombatAstronaut.

## Gates: run all four before handing over a change to `Data/`
```powershell
# 1. compile against the game's Bin64 (Windows PowerShell 5.1)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\preflight\Compile-ModScripts.ps1
# 2. mod whitelist (error MDK01) + lint; read the warnings
dotnet build tools\mdk2\HiredHands.Mdk.csproj -c Release --no-incremental
# 3. logic harness (exit code = failed checks)
dotnet run -c Release --project tools\harness\HiredHands.Harness.csproj
# 4. only when BotFactory or the bot data changes: outputs current, then the model swap for each of the six
#    definitions (HH_Crew, HH_CrewArmored, HH_CrewHeavy, each also with _Vanilla)
python tools\botdata\Build-BotData.py --check
~\Projects\SE-Offline\bin\Release\SEOffline.exe bot-model HH_Crew Data\Bots_HiredHands.sbc Default_Astronaut HH_Heavy_Female --mod .
```
When `Plugin/` or `Core` changes, also build the plugin and check its behaviour on the game's bot factory:
```powershell
dotnet build Plugin\HiredHandsPlugin.sln -c Release     # Pulsar + Magnetar, net48 + net10.0
~\Projects\SE-Offline\bin\Release\SEOffline.exe bt-check HiredHandsCrew HHCrew --mod . --plugin Plugin\ServerPlugin\bin\Release\net48\HiredHandsPlugin.dll
```
When the plugin, the server code or crew behaviour changes, run the scenarios inside the real dedicated server
(SE Offline-Server under Magnetar, about 18 minutes for all within a 30-minute run timeout; no game may be running):
```powershell
pwsh -File tools\scenarios\Run-Scenarios.ps1 [-Only NAME] [-Keep]   # exit code = failed scenarios, 100 = run failed
```
Scenarios spawn the mod's own `HH_Crew` bot on the `HHCrew` tree. Scenario-only data lives in
`tools/scenarios/HHScenarioTestMod`, never in `Data/`. Scenarios build their stations in code (`tools/scenarios/TestStation.cs`);
derive station scenarios from `StationScenario`, and ones that drive the mod's server from `ModHookScenario`.
**Test vehicles are Workshop blueprints, small and large grid** (user, 2026-11-27): never home-made builds.
`WorkshopVehicle.cs` spawns them from Steam's Workshop folder (download with the steam-workshop MCP; never copy
them into the repo); planets for rovers are spawned in code (`MoonScenario`).

Deploy with `pwsh -File tools\deploy\Deploy.ps1` (it mirrors to `%APPDATA%\SpaceEngineers\Mods\Hired Hands`).
Follow the global rule on running games first.

## Rules
- **Runtime checks only through SE Offline-Server scenarios** (approved plan, 2026-11-21): never launch the game, and
  start a server only through `Run-Scenarios.ps1`. The user does all in-game testing. New logic goes into `Core` with
  harness checks; what needs the live engine gets a scenario; the rest goes on DESIGN.md's "Untested" list.
- C# 6 only (the game's compiler): no `out var`, pattern matching, tuples or local functions in `Data/Scripts`.
  `#pragma warning` is banned by the whitelist; the preflight checks for it.
- Server code validates every client request with `Core/Rules`, never trusting the client's view.
- Never kick a faction's last member or an identity the roster doesn't own (`FactionOps.Kick`).
- In code and text, "Mercenary" means only the combat-squad role. Everything else is "crew" or "crew member".
- **Git:** work on a branch and open a pull request into `main` (user, 2026-12-07); the user merges. The repo is
  public since 2026-12-10, and `main` is protected (PR required with no approvals, no force pushes or deletion,
  admins included), so nothing can be pushed to `main` directly.

## Open work
- **Crew roles, the server plugin and SE Offline-Server:** the approved plan is .claude/docs/crew-roles-plan.md.
  Done (2026-11-21): Phases 0-2 (rename; SteamCMD, SE Dedicated Server, Magnetar and SE Offline-Server, see
  `~/.claude/docs/se-tooling.md`; plugin skeleton, protocol, handshake, `HH_Report` events, all checked by scenarios).
  Phase 3 movement done 2026-11-22: posts and beds (recorded ids, not ownership: user decision), the stuck and
  left-behind teleports. 2026-11-26: engineer welding with its own welder and parts, and the plugin's bot removal
  range, the engineer's parts run (fetch from stores, queue at an assembler) and the pre-standby surplus deposit,
  waiting for parts, the faction's progression, batches that engineers split between them, building ordered
  projections with the real welder, the pass that hands crew-owned blocks back to players, and the quartermaster
  (blocks, people, `/hh supply`), medics and injured crew healing at life support, squads (follow, hold, attack,
  regroup, boarding, left behind), the routine (meals, free time, sleeping without a bed, greetings, emotes): Phase 3
  done (DESIGN.md). Phase 4 done 2026-11-26: roles and tiers in Settings.xml, weighted offers, role caps, records
  with role, tier, watch and squad fields, per-tier bot subtypes, role radio lines. Phase 5 done 2026-11-27: posts
  per role, beds, watches, spawn points, publishing to the plugin, banter and conversations. Phase 6 done 2026-11-27:
  generated bot data (one tree `HHCrew`, definitions by suit with `_Vanilla` twins), armoured suits, health bands,
  loadouts, tools after spawn. Phase 7 done 2026-11-27: squads through the mod (join, orders by chat and keys,
  waiting for the leader, stand down, away-team jobs; DESIGN.md "Squads"). Phase 7b done 2026-11-27: escorts (crew-led squads protecting a VIP;
  DESIGN.md "Escorts"). Phase 8 done 2026-11-27: pilots (DESIGN.md "Pilots"). Phase 9 done 2026-11-27 (docs, catalog,
  local deploy); open: making ConsumablesAnimated a Workshop dependency once the user confirms it in game. Phase 10
  done 2026-11-28: the Miner role and crew field jobs (DESIGN.md "Field jobs"). Phase 11 done 2026-11-28: survival
  like players (DESIGN.md "Survival"). Phase 12 done 2026-12-03: the Chef (DESIGN.md "Chef"). Phase 13 done 2026-12-05: the Farmer, with
  hunting and gathering on away teams (DESIGN.md "Farmer"). Phase 14 Broker done 2026-12-06: away teams and home duties
  (DESIGN.md "Broker"). Release prep done 2026-12-06; the repo Denney-tech/SE-HiredHands went public 2026-12-10. Controls
  on Rich HUD done 2026-12-06 (DESIGN.md "Controls"). Phase 15 Wages done 2026-12-07 (DESIGN.md "Wages"). Phase 16
  helmetless crew done 2026-12-08 (DESIGN.md "Helmetless crew"); the user's in-game test pass (TESTING.md) runs alongside.
  Mod compatibility done 2026-12-10 (PR #3; DESIGN.md "Mod compatibility", .claude/docs/mod-compat-plan.md).
  Later, researched first: carrier fighters. RPG-style crew moved to the separate mod Spacefarer
  (`~/Projects/SE-Spacefarer`; research and plan in its .claude/docs/); Hired Hands integrates it once Spacefarer
  reaches a milestone still to be set (crew-roles-plan.md, "RPG-style crew").
- Scenarios that drive the mod's own server use the scenario hook (`Core/TestHooks`): `Run-Scenarios.ps1` turns on
  `ScenarioHooks` with `tools/scenarios/ScenarioSettings.xml` (SE Offline-Server `--world-file`). Give each scenario
  its own faction tag: one world holds the whole run, and a reused tag silently fails `CreateFaction`.
- Station scenarios set the plugin's `KeepCrewWhenNobodyOnline`: the test server has no players, so otherwise the
  game removes every bot every 2 minutes. It keeps only bots with an assignment, so `StationScenario.SetUp` and
  every stand-in for a player (leader, foe) send an idle one (`StationScenario.KeepStandIn`). Remove scenario bots with `MercenaryBotLives.Despawn`, never
  `Close()`.
- The repo folder is still `~/Projects/SE-Mercenaries`; the user will rename it to `SE-HiredHands` later. Nothing
  inside depends on the folder name.
- Crew looks (rolled models and vanilla skins, soft support for three Workshop character mods): DESIGN.md "Crew
  looks"; research in .claude/docs/crew-skins-research.md. `Run-Scenarios.ps1` loads those mods from Steam's
  workshop folder (download them with the steam-workshop MCP if missing); `CrewWearsSkins` needs them.
- In-game settings editing is still parked: Rich HUD is now the mod's menu framework (2026-12-06), but a settings
  page needs the user's go-ahead. Before touching settings UI, read .claude/docs/in-game-settings.md.
