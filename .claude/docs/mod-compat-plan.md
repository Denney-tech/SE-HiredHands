# Mod compatibility (done; merged 2026-12-10 as PR #3)

User decisions, 2026-12-09:
- **Scope:** four groups.
  - Outside bot and character definitions. This covers CodeRabbit's PR #2 finding on `ServerCore.Air.cs:41`.
  - Items chosen from definitions.
  - Crew blocks.
  - Living alongside other AI and crew mods.
- **Survival mods:** group 5. First deferred, then moved into this branch the same day.
- **Outside definitions:**
  - The plugin picks the model, so every look check runs before spawning.
  - Fallback: a helmetless body short of air uses air care, then goes to standby with radio chatter when there is
    nowhere to breathe.
- **Testing:** with real Workshop mods that work today. No stand-ins: anything no current mod provides goes on
  DESIGN.md's "Untested" list.
- **Other crew mods:** interact with them as with our own bots, and never exclude them. Link conversations when a mod
  allows it. Otherwise, use one-sided lines that know the other bot won't reply.
- **Direction:** continue. No other mod covers Hired Hands' scope (see "Other crew mods" below).

## 1. Outside bot and character definitions

- **The gap:** a tier whose `BotSubtype` names another mod's definition spawns whatever model the game samples from
  that definition. `MyAgentDefinition.m_botModels` is private, and the mod can't swap it (`BotFactory.Kind` has no
  builder for it). No check runs: band, helmet, humanoid skeleton and look are all skipped.
- **Fix: the plugin picks.**
  - New protocol message `SpawnModel(definitionId, model)`. The mod sends it just before `SpawnBot`; the call is
    synchronous.
  - A plugin prefix on the public `MyAgentDefinition.GetBotModel(float)` returns that model once for that
    definition, then clears it.
  - The handshake reports whether this is supported. `CanChooseModel` becomes "our own definition, or the plugin
    answers `SpawnModel`".
  - Rolling at hire, the crew screen, band rules and `AirProblem` then treat outside definitions like ours.
- **Safety net:**
  - After spawning, the plugin reports the body's real model. A mismatch is logged and the record keeps the real
    model.
  - A helmetless crew member short of air that air care can't save goes to standby (despawned like a crew member
    far from players). This holds whatever its definition, and covers the case where the prefix fails after a game
    update.
  - The trigger is critical air, no refuge in reach, and sealing has failed.
  - Radio lines: new events `no-air-standby` and `back-from-standby`, two lines each.
  - It comes back like a Reserve waiting for air (`Redeploy`).
- **Gender** (`Looks.GenderOf`):
  - Today a modded female on a controller whose name lacks "Female" is Male.
  - Fix: also check the skeleton or model path for "female". If that is still unclear, read the definition's
    `Gender` and accept a Settings override per model (`<ModelGender>`).
- **Harness:** `SpawnModel` codec, the `CanChooseModel` rules and the standby trigger.
- **Scenarios** (no stand-ins; user, 2026-12-09):
  - Living Crews (3842780236) defines humanoid bots with `BotModels` (`LivingCrewsHireMale`/`Female`, one NPC suit
    each, `CombatAstronaut` behaviour).
  - A tier naming `LivingCrewsHireMale` spawns the model the mod chose (a variety face), not the definition's
    `NPC_Astronaut`.
  - The standby fallback is tested on vanilla `Astronaut_Nosuit` crew sealed in a vacuum room with nowhere to go.
  - An outside definition that rolls a helmetless model goes on "Untested": no current mod has one.

## 2. Items from definitions

- **Kit kinds** (`Core/KitKinds`, harness-checked), classified from `ItemEffect` by the item's main benefit (the
  largest total effect):
  - medkit: Health;
  - powerkit: battery;
  - radiation kit: Radiation down or immunity up;
  - meals stay Food.
  - Example: Aloe's `RadiationReliefTablets` (Radiation −112%, Food +15%) is a radiation kit.
  - Bottles: `MyOxygenContainerDefinition.StoredGasId` per gas.
  - The vanilla item is preferred when it exists, so behaviour is unchanged. Otherwise the best effect per litre
    wins.
  - One shared list replaces the copies in `BrokerWatch`, `OrderWatch`, `PurseWatch`, `Supply`, `BotFactory`
    (starting medkit) and `Needs`.
- **Suit gases** (`CrewBody.Traits`): the jetpack's fuel comes from its `FuelConverter.FuelId`, not an assumed
  Hydrogen. A suit on another fuel gets bottles of that gas.
- **Tools:**
  - Tiers already name the tool in Settings.xml, so modded tools work by naming them there.
  - New: a named tool that isn't loaded falls back to the nearest loaded tool of the same kind by
    `SpeedMultiplier`, logged once.
  - The engineer's hard-coded `WelderByTier` goes, and the grinder default uses the same fallback.
- **Ores:**
  - `FieldVoxels` worthless ore comes from the voxel material definitions, not "Stone"/"Ice" (research the field
    during implementation).
  - `FieldRules` validation takes the loaded ore names (`OreNames`), never only the vanilla list.
- **Treats and meal names:**
  - New Settings `<Treats>` list, defaulting to the vanilla three.
  - Meal names come from the item's display name, not a stripped `MealPack_` prefix.
- **Scenario** (real mods):
  - "Aloe Vera Farming and Build Anti-Radiation Medkits" (3845997406, updated 2026-12) is loaded. An irradiated crew
    member with only Aloe tablets uses them as its radiation kit, and the broker or quartermaster counts them.
  - A modded medkit, powerkit or bottle: no current mod found. These go on "Untested".
- **Built 2026-12-09, with these changes to the plan:**
  - The main-benefit rule keeps food food: a food is a kit only when another benefit is 3 times its food
    (`KitKinds.Dominance`). Plain "largest effect" would make Clang Cola and coffee (health 5%, food 3%) medkits.
    Aloe's juice (radiation -60%, food 10%) is a radiation kit by this rule.
  - The medic's medkits are medkit-kind items only; before, any healing item (a meal pack) counted toward its tier's
    medkits.
  - Brokers, orders and the purse take any loaded item of a kind, best first; a squad's held count is per kind.
  - The jetpack's fuel gas (`SuitTraits.FuelGas`) sets the fuel need's gas and its bottles.
  - Worthless ore: an ore some non-rare voxel material gives is common (stone, ice, a modded planet's sand) and mined
    only when named; one never rare is bulk and left out of scout reports. Loaded ore names were already handled
    (`OreNames`).
  - Tools are resolved by the mod at load (the swap stays in memory; Settings.xml keeps the modded name). The plugin
    only fills an empty Tool or FieldTool.
  - Meal names stay subtype-based ids: display names are localized per machine, so a client's names wouldn't match
    the server's. Radio lines already use display names.
  - `<Treats>`: an empty list means the vanilla three, like `SkinModels`.

## 3. Crew blocks

- **Kitchens:**
  - Blocks of any assembler type with food blueprints count as Food Processors first. "DLC Food Block Expansion"
    (3604417175) makes the kitchen fittings into such assemblers, so the chef queues there instead of cooking by
    hand.
  - Name heuristic kept, plus Settings `<KitchenBlocks>` for odd names.
- **Beds:** a cryo chamber, or a cockpit whose `CharacterAnimation` is a lying pose (vanilla `Bed_Laying_Pose`,
  `Normal_Bed_Laying_Pose`; mods: Bed, Laying, Lying). Applies to both the mod's `PostBlocks` and the plugin's
  `CrewBlocks`. Such a cockpit is a bed, not a seat.
- **Irrigation:** a gas generator that makes water (from its definition, not the subtype name).
- **Storage:** stays cargo containers, connectors and assemblers. Modded storage is almost always a cargo
  container; anything else goes on "Untested".
- **Scenario:** DLC Food Block Expansion (3604417175) is loaded: 16 kitchen fittings become `Assembler` blocks, and
  a chef queues meals at one.
- **Modded beds:** "Bunk Bed 2026" (3821710671) is a `CryoChamber`, so it already works. A current
  cockpit-type bed mod wasn't found, so the lying-pose rule goes on "Untested".

## 4. Other AI and crew mods (user, 2026-12-09: interact, don't exclude)

Their code, read 2026-12-09:
- **Living Crews:** vanilla `SpawnBot`. Its own definitions, with `CombatAstronaut` for armed crew and an inert tree
  driven by script for residents and engineers.
- **Controllable Crew:** vanilla `SpawnBot` on its own animal-type definitions, steered by its scripts.
- **AiEnabled:** builds its own characters, which are not saved, and runs its own AI.
- **None uses a plugin.** None touches the contract hooks.

Each puts its bots in an NPC faction allied to the owner's:
- Living Crews: "Crew of <faction>", rep 1500, or the player's own faction by a setting.
- Controllable Crew: a "shadow" NPC faction, or PCRW.
- AiEnabled: an NPC faction per owner faction at maximum rep.

**No bot-to-bot text exists in any of them:**
- Living Crews residents "chat" only with gestures, and only with each other.
- Controllable Crew has no spoken lines.
- AiEnabled's `Speak` is audio only.
- So no conversation can be hooked together. Hired Hands speaks one-sided, as the user asked for in that case.

Plan:
- **Recognising them** (`Game/OtherCrews`, harness-checked rules in `Core/OtherCrewRules`):
  - Controllable Crew: its mod-storage GUID on the character (`3C7D5E12-…9F33`). If needed, its `CREW_API`
    message channel answers `ask|<id>|bodies`.
  - AiEnabled: its API (`IsBot`, `GetBotOwnerId`, channel 2408831996), or its faction description "AiEnabled NPC
    Faction".
  - Living Crews: its faction description "… (Living Crews)" or name "Crew of …". It has no marker on the bot.
  - Any other bot: a bot (no Steam id) that is not ours.
  - "Allied" means its faction is ours, or friendly to ours by the game's relation.
- **Treated like crewmates** (the way HH crew treat each other):
  - The medic heals allied bots of any mod.
  - The quartermaster supplies what their stats and guns actually use: medkits, ammo for the gun they hold, food
    only if they have a Food stat.
  - Their seats, beds and kitchens are never reserved for them; ours stay first-come.
  - Squad orders stay ours only.
- **Who is a player:** "has a Steam id" (`TryGetSteamId != 0`) replaces "not an NPC identity" (`Medic`, `Supply`,
  `Routine`). Other mods' bots are never greeted or billed as players.
- **One-sided banter, tailored per mod:**
  - New banter sets `othercrew-lc`, `othercrew-cc`, `othercrew-ae` and `othercrew-bot`, several lines each.
  - Hired Hands crew greet or remark on the other bot knowing it won't answer ("Strong, silent type." / "Your
    robot's still not much of a talker, boss."). They use the existing greeting and banter pacing and never wait
    for a reply.
  - **AiEnabled answers with a gesture:** after the line, Hired Hands asks AiEnabled to `Perform` a wave for an
    allied AiEnabled bot. That is the nearest to two-sided that any of them allows.
  - Radio lines and the line checks are added to `RadioLineChecks`.
- **Shared bot limit:** all four mods spawn through the game's `TotalBotLimit`. A spawn refused for the limit tells
  the owner once why (other mods' bots count), instead of only logging.
- **Grid already crewed:** the game allows one faction per grid squad. A spawn refused because another crew's squad
  holds the grid tells the owner once why. Research the exact refusal during implementation.
- **Hire contract hook:** every 60 s, check that our `CustomCanActivateContract` is still installed. If another mod
  replaced it, wrap theirs (chain) and log once.
- **Patches:** already limited to our crew (doors by `CrewRegistry`, welder armed per crew member, bot removal keeps
  only bots with an assignment). Documented, and checked in the scenario.
- **Pepco PackEvents bus (7311030):** not posted to (investigated 2026-12-09):
  - Controllable Crew posts `crew.recruited` and `creature.killed` there. No published mod listens: Pepco Core only
    names the channel, and the seven Pepco-family mods checked have no handler.
  - The bus serves an unpublished quest system ("quest #468"), so posting would do nothing today.
  - Revisit if a listener ships.
- **Known risks (DESIGN "Untested", no change):**
  - Living Crews' stand-down kills NPC-faction characters within 30 m of an NPC grid it tracks. Our crew are in the
    player faction, so they are safe; documented.
  - Pepco Economy closes unclaimed bots in its stations unless they carry Controllable Crew's papers GUID. Not
    stamped: that would claim to be their crew.
- **Scenario** (real mods; check each mod's recent comments for unfixed breakage first):
  - Loads AiEnabled (2596208372) and MES (1521905890).
  - Spawns an allied AiEnabled helper for the stand-in owner through its API.
  - Our medic heals it, and our crew greet it with an AiEnabled line, after which it performs the wave.
  - It is never treated as a player, and our hire contract still activates.
  - Living Crews (updated 2026-12) also serves group 1. If its comments are clean, a Living Crews resident hired
    nearby gets an `othercrew-lc` line and healing.
  - Controllable Crew goes on "Untested": too big to drive from a scenario without its UI.

## 5. Survival mods (user, 2026-12-09: moved into this branch)

Research, 2026-12-09, from their code:
- **Water Mod** (2200451495, updated 2026-11, 122k subs):
  - **Who:** every character, bots included, gets its physics. It adds no stats and never touches suit gas.
  - **Drowning:** the head underwater with the helmet open drains a 15 s breath, then does 10 damage a second.
  - **Crushing:** damage starts past about 2,940 kPa (about 300 m deep in 1 g).
  - **Air and movement:** its oxygen provider reports no air at an underwater head. Bots wade or float.
  - **API:** channel 50271, version 22 (`IsUnderwater`, `GetDepth`, `EntityGetFluidPressure`, `CreateWater`, …).
- **iSurvival** (3362875472, Pepco, updated 2026-12; proprietary code, used only through its channel):
  - **Stats:** it redefines the player's `Default_Astronaut` stat component with Carbs, Protein, Vitamins, Fats,
    Hunger, Stomach, Water, Sanity, Fatigue and Stamina. It strips the Food stat from every consumable, giving Eat*
    stats instead.
  - **Who:** its drain skips bots, unless a mod lists them on its NEEDS channel 7311012002 (`PEPCONEEDS1|<source>|
    <rate>|<ids>`, re-posted within 10 s).
  - **Damage:** thirst and starvation together do 0.35 a second.
  - **Recovery:** Fatigue comes back only in a Bed or Cryo block.
- **Daily Needs Survival Kit** (1608841667, last updated 2024-10, 38k subs):
  - **State:** hunger, thirst and fatigue are kept per Steam id, so all bots share one record (id 0) that resets
    constantly.
  - **Fatigue effects:** toggles helmets, and a "heart attack" `DoDamage(1000)` at zero fatigue.
  - **Eating:** it eats registered Ingot items from the inventory by itself.
  - Too stale for the testing rule.
- **A bug found in our own data:**
  - `HH_Suit` uses the player's `Default_Astronaut` stat component, so under iSurvival it gets iSurvival's stats.
  - `HH_Armored` and `HH_Heavy` use our generated `HH_Survival150/200` copies of vanilla, so they keep a vanilla
    Food stat that no food can raise any more. They would starve.

Plan:
- **Crew stats follow the player's** (`BotFactory` or the plugin at load, before entities):
  - `HH_Survival150/200` are rebuilt from whatever the player's `Default_Astronaut` stat component is after every
    mod has loaded, with only Health swapped for `HH_Health150/200`.
  - Any mod that changes the player's stats (iSurvival, future ones) then reaches every crew suit alike.
  - Whether the mod API can edit `MyEntityStatComponentDefinition.Stats` gets researched during implementation;
    the plugin can do it if the mod can't.
- **Water Mod** (plugin; the plugin registers on channel 50271 at start, and when the API is absent nothing
  changes):
  - **Air:** `AirAt` counts an underwater point as airless, matching the game's provider and the drowning rule.
    Helmetless crew therefore keep out of water:
    - walks refuse underwater goals;
    - short of air under water, the crew member surfaces or goes to the nearest dry spot;
    - spawning and teleports never land them under water.
  - **Depth:** for every crew member, walks refuse goals deeper than the crush pressure, from the API's pressure
    and depth. Helmeted crew may wade and swim.
  - **Scenario:** a planet with water made through `CreateWater`.
    - Helmetless crew refuse an underwater job and get out when put in water.
    - Helmeted crew cross shallow water unharmed.
    - How the navmesh handles water goes on "Untested" if the scenario can't show it.
- **iSurvival** (plugin; opt-in by Settings `Survival/ModNeeds`, default on, so crew live like players):
  - **Opting in:** list our crew on its NEEDS channel every 5 s at rate 1, so its drain and damage apply to them as
    to players.
  - **New needs** (`SurvivalRules`, harness-checked): Thirst (Water), Rest (Fatigue) and a Diet need (the lowest of
    the four groups). They come from the stats present, with the same thresholds style as Phase 11.
  - **Eating and drinking:** chosen by Eat* and Water effects (`Consumables`), favouring the lowest group, and
    never past a full Stomach.
  - **Rest:** at low Fatigue the crew member sleeps in its bed (the routine's bed, or any free bed or cryo).
  - **Supplies:** the kit, quartermaster and chef carry drinks.
  - Vanilla Food, Radiation and Battery logic stays and simply finds no stat where iSurvival removed it.
  - **Scenario:** iSurvival loaded. A thirsty crew member drinks, a hungry one eats for its lowest group, and a
    tired one sleeps.
- **Daily Needs** (user: warn, don't support):
  - Detect it at load (mod id 1608841667 among the session's mods).
  - Log it, and tell admins once that crew aren't supported under it.
  - README note. No code works around it.
- **iSurvival:** crew join by default (user).
- **Built 2026-12-09/10, groups 3-5, with these changes to the plan:**
  - **Who is a player:** "has a Steam id" counted bots too, since a bot's player id carries the server's Steam id
    with a serial above 0. A player is neither an NPC identity nor a bot's (serial above 0), so an identity with
    no player id, like the scenarios' stand-in, still counts (`OtherCrews.IsPlayer`).
  - **Allies:** between a player faction and an NPC faction the game reckons each person's own reputation with the
    NPC faction (`MyIDModule.GetRelationPlayerPlayer`), not faction to faction. The medic uses the game's relation as
    it is; the scenario gives the crew member that standing.
  - **AiEnabled spawns no bots on a server without players** (its update loop returns), so its own bots and the
    wave-back go on "Untested". The scenario uses a vanilla bot in a friendly NPC faction.
  - **iSurvival's food:** its groups are shares of a 400-point bar and a vanilla food bar is 130 of them, so
    `ItemEffect.Feeds` scales the groups by 400/130 and its foods stay meals. Vanilla meal choice counts only the Food
    stat.
  - **iSurvival's beds:** it mends Fatigue in a cryopod or a block whose subtype names a bed or cryo
    (`SurvivalRules.SleepsIn`), so a cockpit bed counts for Rest only when so named.
  - **Other bots:** the game's `MyCharacter.IsBot` is false for a bot from `SpawnBot` (its identity isn't an NPC
    identity), so `OtherCrews.AlliedNear` doesn't use it: a character that isn't a player and isn't ours is a bot.
  - **The NEEDS list is the plugin's** (`ModNeedsWatch`), not the mod's: the plugin feeds the crew and knows every
    assigned body.
  - **No drinks under iSurvival alone:** it turns food into its four groups and adds no Water item; no current mod
    adds one. Drinking is harness-checked and on "Untested"; the scenario checks "thirsty" without a drink.
  - **Water Mod:** no "surface or go ashore" walk. A helmetless crew member under water with no air block in reach
    stands by, which takes it out of the water. Its crush depth (`GetCrushDepth`) is a stub that returns 0, so the
    plugin works the pressure out from depth and gravity (`WaterRules`).
  - **Scenario clock (found 2026-12-10):** posted scenarios on the mod's routine failed now and then in full runs
    (the posted miner went to its meal mid-haul). The new scenarios had moved the run's clock. In a 120-minute
    day each watch's duty comes in 20-minute pieces with 5-minute gaps, so about a fifth of the time no watch has
    3 minutes of duty left. `ModHookScenario.DutyWatch` now picks the watch with the most duty left, and stretches
    the test world's day when none has enough.

## Other crew mods (research, 2026-12-09, from their Workshop pages and code)

- **Controllable Crew** (3844192416, needs Pepco Core 3844203203; about 86,000 script lines; no plugin):
  - Roles: crew, pilot, miner, pilot-miner.
  - Orders: follow, hold, guard, home.
  - Self-flying ships and rovers with docking and shuttles. Players can take over a crew member's body.
  - Tops up O2, H2 and health. Hire fee plus hourly wage.
  - Its bots wear built-in suits.
  - Inter-mod channels: `CREW_API` 3785733248001 and the PackEvents bus 7311030.
- **Living Crews** (3842780236; about 8,100 lines; no plugin):
  - Crews on NPC grids.
  - Armed crew, residents and engineers hired at a medical room.
  - Base life (wandering, screens, LCD logs, beds), shelter, engineers building `[LC Build]` blueprints, jump
    seating.
  - It has no inter-mod API.
- **AiEnabled** (2596208372, since 2021): RoboFactory helper bots (combat, repair, scavenger, crew) with their own
  AI and pathfinding; enemies through MES. Its RemoteBotAPI can spawn, command, query, `Speak` (audio) and
  `Perform` (emotes).
- **NPC Garrison** (3842581591): admins spawn guards from the AI Defensive block.
- **Not covered by any of them:** survival like players, medics, quartermasters, chefs, farmers, brokers,
  station hiring with tiers, radio personality.
- **Covered better elsewhere:**
  - Controllable Crew: vehicle piloting.
  - Living Crews: ambient base life and NPC grid crews.

## Verification

- **Gates:** all four, plus the plugin build and `bt-check`.
- **Scenarios:**
  - the new scenarios above;
  - the full suite stays green, within the run timeout.
- **Docs:**
  - DESIGN.md gets a "Mod compatibility" section and "Untested" entries;
  - the README gets a compatibility list;
  - CLAUDE.md "Open work" points to this plan.
