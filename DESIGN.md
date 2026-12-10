# Hired Hands: design

The current-truth document. It covers what the mod does and the engine facts it rests on. Game version 1.211.017
(Warfare 3). Paths under `Decompiled/` refer to `~/.se-dev/game-code/Decompiled`.

## What it does

1. **Hiring.** NPC economy stations list "Crew for hire" contracts in their vanilla Contract screen, each titled
   with the hire's name, tier and role ("Vera Holt, Veteran Mercenary"). Accepting one hires that crew member into
   the player's faction. The crew member is a real faction member with the hire's name. Roles and tiers: below.
2. **Crew.** A **Crew** button on the faction's blocks opens a screen. From there the player can:
   - post a crew member at that block (which blocks depends on the role), or make a bed or cryo pod theirs;
   - set their watch, take their bed away, recall or dismiss them;
   - choose each crew member's character model (any humanoid character loaded, other mods' too) and suit colour.

   A posted crew member first appears at the medical room or survival kit nearest its post, later at its bed. It
   joins the grid's guard squad, which uses the engine's squad behaviour: alerts, cover, a 100 m leash and chat.
   Posts, beds and banter: below.
3. **Work and life.** Each role does its job on foot with real tools and parts, and crew keep a routine through the
   world's day. Squads and escorts take crew out with a player, and pilots fly and drive the faction's vehicles.
   Sections below: roles, squads, escorts, pilots, the server plugin.
4. **Death is permanent.** A crew member who dies leaves the roster and the faction.

A ModAPI mod plus a server plugin (below). The mod's server half runs wherever the session is authoritative, the
client half wherever a player is; single player runs both.

## Engine facts it relies on

- **`IMyNPCSpawnerSessionComponent.SpawnBot`** (new in 1.211; `MyBotAnchorComponent.cs:313`):
  - It runs server-side only, on the update thread.
  - The squad grid must exist and must not already have an encounter crew. Ownership is never checked.
  - The bot gets a fresh identity, not marked NPC. `MyBotSpawner.ApplyPlan` joins it to the faction.
- **No squad reassignment.** A bot can join a squad only at spawn (`MyGridBotPopulator.AddSquadMember` is internal).
  Every deployment is therefore a new body with a new identity. The record's id and name are what persist.
- **Death.** `RemoveAfterDeath=true` makes the game remove the dead bot's player. The mod also kicks the identity
  itself rather than waiting for `MyAIComponent.CleanUnusedIdentities`.
- **The game removes bots far from players, by two rules** (`Core/BotRemoval`; neither checks the bot's kind):
  - **distant bots** (`MyEnvironmentBotSpawningSystem.RemoveDistantBots`, every 120 s of play): any bot more than
    400 m from every online player who controls something, of any faction, anywhere; with nobody online, every bot;
  - **fauna cleanup** (`MySpaceFaunaComponent`, lines 433-531): inside the bounding box of a planet with fauna, any
    bot more than 1 km from all such players, only while there is one.

  Squad anchors (`SpawnBot`) never despawn their bots. The mod treats a body that vanishes without dying as
  **Standby**. It redeploys when any such player, hostile ones included, comes within `RedeployRangeMeters` of the
  crew block: default 250 m, capped at run time at the removal range minus 150 m (the 100 m leash plus 50 m), so a
  player at the edge cannot make bots appear and vanish in a loop. The removal range is the game's 400 m, or the
  server plugin's `BotRemovalRangeMeters` (below).
- **Radio lines.** Standing down and coming back on duty are announced in chat as `[TAG] Name`, like the game's NPC
  lines. Lines from one grid in one pass merge into one.
  - **Who hears.** The audience is the one the game's NPC chat uses (`MyNpcChatAudience.CollectBroadcastRange` over
    `MyAntennaSystem.GetAllReachableReceivers`). That system is not whitelisted, so `Core/RadioReach` rebuilds it from
    ModAPI data that `Game/Server/RadioScan` collects:
    - suit radio is 200 m around the crew block;
    - every broadcaster in the block's logical group sends the line;
    - a radio broadcaster reaches the receivers of switched-on broadcasters in its radius, and its own grid group;
    - a laser reaches its connected partner;
    - a reached receiver relays the line when its owner is not neutral or hostile to the faction;
    - a reached character hears it, and so do pilots of a reached grid.
  - **Delivery.** Only faction members hear it, sent over the mod channel. Unheard lines are dropped (user, 2026-11-21).
  - **Simplifications:**
    - NPC pilots don't count when deciding whether a grid has pilots;
    - the admin "use terminals" relay right is ignored;
    - a suit antenna counts as on when the character's object builder says `EnableBroadcasting`.
- **Placeholders.** `IMyFactionCollection.AddNewNPCToFaction(factionId, name)` creates the bodiless member. It returns
  no id, so the mod adopts the member with that name that no record claims yet. Creating the member again therefore
  never duplicates one.
- **Kicking.** `KickMember` passes the game's rights check when the sender has no identity (a dedicated server) or is
  an admin (the single-player or listen-server host). `FactionOps.Kick` never removes a faction's last member, because
  the game would dissolve the faction.
- **Hiring contract.** It is a custom contract (`ContractTypes_HiredHands.sbc`, `StrategyType` None, so the economy
  never generates it). It is added with `IMyContractSystem.AddContract(contract, stationId)`.
  - Its collateral is the fee. `MyContract.Activate_Internal` takes the collateral on acceptance, and the vanilla
    screen refuses players who cannot pay.
  - Finishing the contract refunds the collateral (`FinishFor_Internal`). The mod finishes it the next tick, then
    charges the fee with `RequestChangeBalance`. The net cost is the fee, and the player sees the contract complete.
  - `CustomCanActivateContract` is a single delegate slot, so the mod chains to whatever was there before it.
- **Model choice.** `MyAgentDefinition.GetBotModel` samples a private list built in `Init`. `BotFactory` keeps the
  definition's full object builder, read from the mod's own SBC with `IMyUtilities.SerializeFromXML`. Around each
  spawn it re-runs `MyDefinitionBase.Init(builder, Context)` with a one-entry `BotModels`, then restores the original.
  SE Offline's `bot-model` command checks this against real definitions (see Verification).
- **Colour.** `MyVisualScriptLogicProvider.SetPlayersColorInHSV(identityId, mask)` is applied after spawn and whenever
  the colour changes. The mask comes from `MyColorPickerConstants.HSVToHSVOffset`. With no custom colour, the mod
  uses the faction's `CustomColor`, which is what `UseFactionColor` gives at spawn.
- **Spawn point.** `block.Components.TryGet<IMyRespawnComponent>().GetSpawnPosition()` is the matrix a player respawns
  at.
- **Screen.** `MyModScreen` (new in 1.211) has no widgets. `Core/Ui/CrewScreenModel` does the layout, hit-testing and
  state; `CrewScreen` only paints its draw list with `MyScreenSpaceSprite` and `MyScreenSpaceText`.

## Server plugin (`Plugin/`)

Mods cannot add bot actions, so crew work comes from a plugin: Pulsar loads it for single player and listen hosts,
Magnetar for dedicated servers. Plan: `.claude/docs/crew-roles-plan.md`.

- **Behaviour registration.**
  - `MyBotFactoryBase`'s constructor registers `MyBotActionsBase` subclasses from the assemblies in
    `MyPlugins.Plugins`. Pulsar and Magnetar register only their own loader there (`Pulsar.Legacy.Launcher.Game`), so
    `Plugin/Shared/Crew/BotFactoryPatch.cs` postfixes that constructor and calls its `LoadBotData` with our assembly.
  - The factory is built in `MyAIComponent.LoadData`, before saved bots are recreated.
- **The behaviour.**
  - `HiredHandsCrewActions` derives from `MyCombatAstronautActions` with `[MyBehaviorDescriptor("HiredHandsCrew")]`
    and `[BehaviorActionImpl(typeof(MyAstronautLogic))]`.
  - The descriptor is inherited and single-use, so ours wins. `BehaviorActionImpl` is not inherited, so it is
    repeated.
  - `ActionCollection` collects `GetMethods(Instance | NonPublic)`, which keeps inherited protected methods. All 147
    vanilla actions in the chain are protected.
  - SE Offline `bt-check` confirms the registration on the game's own factory: 177 actions (117 vanilla, 60 `HH_`, 2026-11-26), and
    vanilla `CombatBehavior` stays compatible. The scenarios confirm it on the dedicated server under Magnetar.
- **Events.** `HH_Report(name)` sends an Event to the mod the first time a bot reaches it since its assignment last
  changed or it was teleported (`CrewRegistry.MarkReported`). The mod drains them every tick; radio lines come with
  the crew jobs.
- **Posts and beds are recorded, not owned** (user, 2026-11-22). A block gets an owner only when its components
  include a Computer (`MyCubeBlock.InitOwnership`). No vanilla bed has one, nor desks, couches, toilets or the
  kitchen, and `ChangeOwner` on them does nothing. The `Assignment` carries `PostId` and `BedId` (block entity ids).
- **Walking to them uses vanilla actions.** `HH_TargetPost` and `HH_TargetBed` aim the vanilla walk at the block:
  - a seat or bed through `SetCockpitNavTarget`, followed by `GotoUntilArrival` and `SitInSeat`;
  - any other block through `MyAstronautActions.m_targetTerminalBlock` plus the use spot vanilla computes
    (`AstronautTargets`, reflection), followed by `GotoUntilArrival` and `PlayEmoteAtBlock`.

  Use an arrival radius of 2 m for seats: the game seats a bot up to 2.5 m from the seat's detector, and 1 m never
  arrives. `HH_StandUpUnless(kind)` gets a bot out of any other seat, for example out of bed when its shift starts.
  Tree control nodes re-run from the first child every tick (`IsMemorable` defaults to false), so an activity change
  takes effect at once.
- **Teleports only when stuck or left behind** (`Core/MoveWatch`, harness-checked; `CrewWatch` samples every 30
  frames):
  - **stuck:** 20 s without getting 0.5 m closer to its own post or bed (never a combat target);
  - **left behind:** not seated and more than 100 m from its grid and subgrids;
  - never while seated, and at most once per 30 s.

  The goal is what the HH_Target actions last aimed at, kept in grid space, not the vanilla AI target: vanilla
  clears the target when a walk fails (`MyAiTargetBase.GotoFailed`). The bot lands on `StandSpot`: the nearest empty
  cell near the block with a block under it, "under" meaning toward gravity, or the block's own down without
  gravity. It then gets the grid's velocity. Each teleport sends a `teleported` Event (`Stuck` or `LeftBehind`).
- **Engineer repairs, the player's way** (`HiredHandsCrewActions.Engineer.cs`):
  - **Batches** (user, 2026-11-26: e.g. building a 20×20 platform between plate runs). `HH_PickRepair` plans a batch
    from the blocks of the grid group that need welding (damaged, deformed, or placed and not yet built): nearest
    first, then nearest to that, while the parts they still need fit the bot's free inventory by volume and by mass
    (non-component surplus such as scrap counts as free, since it is put down at the store), whether or not the
    stores have them all; at most 64. It works through the batch one block at a time.
  - **Different blocks per engineer** (`Core/BlockReservations`, 10 s expiry): an engineer holds its whole batch,
    and the block it works on now is its active one. Others plan from blocks nobody holds; if there are none, they
    take over blocks of another batch that aren't active; with nothing else left, they help an engineer at work on
    its active block. `HH_TargetWeldSpot` walks to `StandSpot.TryFindWorkSpot`: a floor spot in a nearby cell with
    the eyes within welder reach (2 m × the welder's DistanceMultiplier), never on the block itself and 1 m clear of
    other characters. Picking and aiming are separate so a walk to a store doesn't fight the walk to the block.
  - **Parts** (`HiredHandsCrewActions.Parts.cs`, `CrewInventory`), in order: weld with what it carries
    (`HH_HasParts`); else walk to the nearest store holding a component the current block needs that the bot can
    take (cargo, connector, an assembler's output; `HasPlayerAccess`). There, within a player's reach (5 m from the
    head, `MyConstants.DEFAULT_INTERACTIVE_DISTANCE`), it first puts down what is neither kit nor needed by the batch
    into a cargo or connector ("deposited"; characters pick up the scrap that damage drops), then takes what the
    whole batch still needs, the current block first ("fetched"). Else it walks to the nearest working assembler and
    queues what the batch lacks, less store stock and what the group's assemblers already have queued ("queued").
    Else it reports "out-of-parts" once (or "inventory-full" when a store has the parts but its own kit leaves no
    room), puts that block and every other batch block it can't supply on the waiting list, and moves on. Vanilla's
    first `GotoUntilArrival` on a new navmesh can fail for a tick, so `HH_OutOfParts` reports only when the bot lacks
    the parts and no store or assembler would help.
  - **Waiting for parts** (`HiredHandsCrewActions.Waiting.cs`; user, 2026-11-26): an unsupplied block goes on the
    engineer's waiting list. `HH_PickRepair` skips it for 30 s, or until a store holds a part it needs (checked
    every 30 frames), so the engineer repairs what it can and otherwise idles at its post (the routine later). When
    an assembler has its parts queued but hasn't produced for 30 s, it reports "waiting-for-materials" once, naming
    the missing ingots (blueprint prerequisites ÷ the assembler efficiency, less store and assembler stock). With
    nothing in hand, the grid group is scanned for damage at most every 2 s.
  - **A weld with no progress needs parts.** Damage can leave the top component short of full by a rounding error;
    `CanContinueBuild` then says yes while each weld adds only that error. 3 s of welding without any gain marks the
    block as needing parts until the bot's inventory changes.
  - **Progression** (`CrewResearch`; user, 2026-11-26): with research on, the welder only welds blocks its holder
    has unlocked (`MyWelder.Shoot`: `CheckResearchAndNotify`), and each deployment is a fresh identity. The plugin
    gives crew what their faction's other members have unlocked, as the game's "share progression" does
    (`MySessionComponentResearch.UnlockBlocks`), at first sight and every 10 s. Blocks still locked are skipped with
    a one-time "not-researched" report.
  - `HH_InWeldReach` holds while the head is within reach and the bot doesn't stand on the block. `HH_Weld` equips the
    tier's hand welder from the bot's inventory, sets `AimedGrid`/`AimedBlock` (the server welds what they name,
    `MyEngineerToolBase.GetTargetBlock`), aims just inside the block's near face and holds `BeginShoot`. The welder
    takes components from the bot's own inventory. Reports: `repaired`, `out-of-parts` (what is missing), `no-welder`,
    `weld-blocked`.
  - **The last step.** Vanilla `GotoUntilArrival` stops within 1 m of the weld spot, which beside a floor hole can
    leave the head just out of reach (a smaller radius broke the batch runs). `HH_StepIntoReach` then steers straight
    onto the spot (`GotoNoPath`) for up to 3 s, only when within 1.5 m of it. Movement can end the shot without the
    action knowing, so `HH_Weld` fires again whenever the character isn't shooting; the no-progress clock keeps running.
  - **The welder burns characters on its ray** (`MyWelder.Weld`: 20 Weld damage), and the ray starts inside the
    holder (`WeaponPosition.LogicalPositionWorld`), so a bot burned itself to death. `HH_Weld` adds the holder to the
    tool caster's `IgnoredEntities`, as the hand drill does (`MyHandDrill.OnControlAcquired`), and holds fire while
    another character is on the ray; after 5 s it reports `weld-blocked`.
  - `CurrentWeapon.DefinitionId` is the hand item (`Welder`), not the physical item (`WelderItem`); compare through
    `TryGetHandItemForPhysicalItem`. `SwitchToWeapon` takes the physical id.
- **Building projections** (`HiredHandsCrewActions.Projection.cs`, `Patches/WelderPatches.cs`, mod
  `Server/ProjectionDesk.cs`; user, 2026-11-26).
  - **Only on a player's order:** the projector's "Crew: weld projection" checkbox (owner or faction share; a
    projector that allows welding and isn't scaling, projecting now; `Core/Rules.WeldOrderProblem`). The order lasts
    until the projection is finished, removed or changed to another blueprint, and the player who gave it is told
    which (`Core/WeldOrders`, saved in `WeldOrders.txt`). Ordered projections come after all repairs.
  - **Prompting without spam:** an idle engineer reports "projection-available" for an unordered projection of its
    faction, and the mod says it on the radio once per projector per blueprint.
  - **Printers and shipyards are left alone:** a projection is never mentioned when a functional ship welder's sphere
    (`MyShipToolBase.DetectorSphere`, on any grid) reaches one of its unbuilt blocks; judged once a minute per
    blueprint. Ordered anyway, it is built: the player chose.
  - **The real welder places them.** `MyWelder.Shoot` places a projected block only for the local character, which a
    server doesn't have; the patch swaps that one `LocalCharacter` read for "this crew bot, while armed". Armed, the
    welder is handed the block the bot aims at, as a real weld is handed its `AimedBlock`: its own 2 m ray, cast
    from beside a floor hole, ends just short of it. Everything else is the welder's own code: research, block limits,
    `CanStartConstruction` (the first component carried), `projector.Build`. If Shoot changed in a game update the
    patch logs a warning and crew don't build projections.
  - **One block at a time:** a placed block joins the bot's batch as its active block and is welded to completion
    before the next placement. No engineer places a block on a grid while a crew-placed block there is unfinished
    and no engineer is working on it (`CrewRegistry.Placed`), so nothing half-built gets walled in. 4 s of firing
    without a placement reports "cannot-place" and puts the block on the waiting list.
- **Crew-owned blocks go back to players** (`Crew/OwnershipPass.cs`; user, 2026-11-26). The welder gives what it
  builds, and repairs that make a block work again, to the welder's holder, as for anyone; that isn't patched. Every
  5 minutes, spread over the period one grid group at a time, the plugin hands each block a crew identity owns to the
  grid's biggest owner who isn't crew (else the group's, else the crew faction's founder or a leader), shared with
  the faction, and moves its `BuiltBy` (PCU and block limits) the same way. Ownership goes through nobody first,
  since `ChangeOwnerRequest` only changes unowned blocks or the owner's own; authorship uses the server side of
  `MyBlockLimits.TransferBlocksBuiltByID` plus its client event. The mod sends every crew identity it has used
  (`CrewIdentities.txt`), so blocks of crew who died or went to standby are handed over too.
- **Quartermaster** (`HiredHandsCrewActions.Supply.cs`, `Core/SupplyRules`, `Core/SupplyWatch`; user, 2026-11-26).
  - **Jobs, in priority order:** weapons, people, reactors, generators; nearest first within each. A trip serves 1,
    2 or 4 jobs by tier (Clerk, Supply Officer, Logistics Chief), as far as the bot's free volume and mass hold.
    Quartermasters hold different jobs (`BlockReservations`, keys `supply:` and `supply-person:`).
  - **Blocks** (functional, on, and the bot may open them):
    - turrets below their definition's `InventoryFillFactorMin` (where the game's conveyor pull starts), filled to
      `InventoryFillFactorMax`;
    - fixed guns and rocket launchers below `InventoryFillFactorMin`, filled to full;
    - reactors below 30 minutes of full-power use (`FuelInfos[0].ConsumptionPerSecond_Items`), topped up to 60;
    - O2/H2 generators as the conveyor does, by fill factor (about 6.5 t of ice for a large one, several trips).

    With "Use conveyor" on, a block must stay low for 10 s first, since the conveyor may still fill it. Ammo is the
    weapon's `GunBase.AmmoMagazineIdToPull`; a generator's ore is its input constraint's first ore.
  - **People:** faction members within 25 m of the grid group's bounds, alive and not seated; another mod's NPCs
    are skipped.
    - **Magazines:** for every gun they carry, up to 5 when fewer than 2 are in their inventory. A loaded magazine
      is inside the gun, so it doesn't count.
    - **Kits** (players only): up to 2 of each. Medkits when health is below 50 %, energy kits when suit energy is
      below 25 %, food when the `Food` stat is below 25 % (worlds with food). The stores' consumable with the
      biggest effect on that stat (`Health`, `BatteryCharge`, `Food`) is chosen.
    - **Medics:** their tier's medkits (2, 4, 8).
    - **Asked** (`/hh supply`; the mod's `RequestKind.SupplyRequest`, then the plugin's `supply-request`, which
      lasts 5 min or until served): magazines up to 5 and kits up to 2, whatever they have.

    Items go into their inventory from within 2 m; the walk aims at where they stand, again every tick.
  - **The run, as an engineer's:** take what the trip lacks from the nearest store ("fetched"). Else queue it at
    the nearest working assembler whose blueprint classes include it ("queued"; never refinery work, never the
    basic assembler for ammo). Else report "out-of-supplies" or "inventory-full" once and leave those jobs for 30 s.
    Delivered: "supplied".
  - **Not yet:** records carry roles since Phase 4, but `/hh supply` still doesn't check that the faction has a
    quartermaster (Phase 5, with the crew screen's roles); the server answers once the plugin runs. In a fight the quartermaster keeps supplying and fights
    only when attacked; that needs the role trees (Phase 6).
- **Medic** (`HiredHandsCrewActions.Medic.cs`, `Core/CareRules`, `Core/Treatments`; user, 2026-11-26).
  - **Patients:** itself first, then the nearest faction member below 50 % health (`CareRules.InjuredBelow`), within
    the quartermaster's 25 m of the grid group, and not already under a medkit's effect. Medics hold different patients
    (`BlockReservations`, key `patient:`).
  - **Treatment, the player's way:** walk to within 2 m, use up one of its own medkits and apply it with the
    patient's `StatComp.Consume(1, definition)` (a medkit: Health +0.025/s for 10 s). The patient counts as treated
    for the item's effect time, so it isn't given a second while the first works. Report: "treated" (the patient's
    name, or "itself").
  - **Restock:** with no medkits, take the tier's count (2, 4, 8) from the nearest store ("fetched"); else
    "out-of-medkits" once. A quartermaster also tops medics up to that count.
  - **Not yet:** seeking cover and disengaging to treat allies, fighting only as a last resort (user), needs the role
    trees (Phase 6).
- **Injured crew** (same file). A crew member other than a medic, below 50 %, not under treatment and not reserved
  by a medic walks to the nearest working faction medical room or survival kit that allows healing
  (`IMyLifeSupportingBlock.HealingAllowed`; out of any seat first), to a `StandSpot` work spot within its use reach:
  vanilla's use spot for a survival kit lies inside the floor. There it heals until 99 % ("healed"), then goes back
  to work.
  - A player heals through the block's `MyLifeSupportingComponent.ProvideSupport` (+0.075 health per call, every
    frame while using it). Its network request checks the sender's relation, which fails for a bot on a server, so
    the plugin checks friendliness itself and calls `ProvideSupport` once per elapsed gameplay frame (the tree ticks
    about 6 times a second; at most 30 per tick).
- **Squads** (`HiredHandsCrewActions.Squad.cs`, `Core/SquadRules`; user, 2026-11-26). The assignment names the
  leader, the order, the hold point, the attack target and `ResumeOrder` (the order before an Attack; appended
  field). `HH_IsSquadOrder` tests the effective order: an Attack whose target is down is `ResumeOrder` (Follow when
  none), and no order is Follow.
  - **Follow:** a wedge behind the walking leader, slots by identity order, pairs left then right: 2.5 m aside and
    4 m back, then 5 m and 6 m (4.7 and 7.8 m away). `HH_TargetFormation` aims the vanilla walk once a member is
    more than 3 m off its slot and until within 1.5 m, and re-aims when the slot moves 0.5 m.
  - **Hold:** `HH_TargetHold` walks to the hold point (beyond 2 m, until within 1 m); `HH_BeyondHold 10` walks back
    from more than 10 m, so fighting (Phase 6 trees) may take it at most that far.
  - **Attack:** `HH_TargetOrdered` makes the ordered character, block or grid (its block nearest the bot) the bot's
    AI target, so the vanilla engage actions (`IsTargetSeenRecently`, `ShootTarget`, `ChaseTarget`) take it on. Down
    means dead, gone or (a block) not functional: "target-down" once, naming it.
  - **Regroup:** to the slot without fighting, then "regrouped".
  - **Boarding:** with the leader seated, `HH_TargetBoardSeat` picks the nearest free seat of the leader's grid
    group that isn't a control seat (`EnableShipControl` false: passenger seats, couches, benches, beds), reserved
    (`seat:`), for the vanilla walk and `SitInSeat`; with none free, `HH_TargetLeaderSeat` walks next to the leader's
    seat. `HH_LeaveSeatWithLeader` gets a member up when the leader isn't seated or sits on another ship.
  - **Left behind:** a member's home is the ship its leader sits in (none while the leader is on foot); more than
    100 m from it and not seated, it is put into a free seat aboard with `AttachPilot`, else next to the leader's
    seat ("teleported" `LeftBehind <where>`).
  - **Not yet:** the hold point is a world position (a hold aboard a moving ship drifts); away-team role jobs near
    the leader and the squad medic (Phase 6 and 7 trees); combat first in every branch (Phase 6).
- **Routine** (`HiredHandsCrewActions.Routine.cs`, `Core/Routine`, `Core/RoutineRules`, `Core/GreetBook`; user,
  2026-11-26).
  - **The day** (`Routine.ActivityAt`, harness-checked; the mod applies it in Phase 5): equal thirds from the start
    of the member's watch: Duty, Lounge, Sleep. Lunch (1/24 of the day) sits mid-shift and doesn't count against
    duty: the shift runs that much longer and free time is that much shorter. Three watches a third of a day apart,
    picked by the player; with three, someone is on duty at all times except during a lunch (combat always comes
    first anyway).
  - **Meal:** `HH_TargetMessSeat`, a free seat within 5 m of a kitchen-type block (`RoutineRules.IsKitchen`:
    vanilla kitchens, bar counters, food dispenser and processor, vending machine, small kitchen fittings, and any
    subtype naming "Kitchen"), else `HH_TargetKitchen`, a floor spot beside the kitchen. `HH_Eat` plays the "Eat"
    animation every 12 s when ConsumablesAnimated (Workshop 3192135324, a dependency to mark at release) defines
    it, and otherwise just takes its time.
  - **Lounge:** `HH_TargetLoungeSeat`, a free seat away from the kitchens, else any free seat, else the post.
  - **Sleep without a bed:** `HH_NoBed`, then the post, then `HH_LieDown`: vanilla `Bed_Laying_Pose` (`_Female` by
    `Gender`) through the emote layer, renewed every 5 s ("no-pose" if the animation is missing). The bed pose is
    meant for a seat, so how it looks on the floor is the user's call; the fallback is staying on duty.
  - **Seats** taken for meals and free time are never control seats, a seat someone sits in or walks to (`seat:`
    reservations), or any crew member's post or bed.
  - **Manners** (`HH_Socialise min max`, at the tree's idle leaves, so nothing is interrupted): a faction player
    (not an NPC identity) within 10 m in sight is greeted once per 10 minutes per crew member ("greeted", with a
    wave when standing); otherwise, standing, an idle emote (Stretching, LookingAround, CheckWrist) every 1–3
    minutes ("emoted"). Emotes play as the game plays a player's: the emote definition's animation for the model
    (`GetAnimationForCharacter`), then the "emote" and animation events, synced. `PlayCharacterAnimation` does
    nothing on the new animation system.
  - **Mod side, later:** the activity schedule per watch and the banter schedule (Phase 5), leaders' order emotes in
    combat (Phase 7). The "greeted" line is said since Phase 4 (Roles and tiers, below).
- **Surplus before standby** (`HiredHandsCrewActions.Surplus.cs`; user, 2026-11-26). A removed body's inventory is
  lost and each deployment gets its spawn kit again, so only surplus is saved: what the bot carries beyond its kit,
  counted per item type when `CrewWatch` first sees it with an assignment (tools the mod gives at spawn must come
  before the Assign message). With no player within the redeploy cap, or nobody online unless
  `KeepCrewWhenNobodyOnline`, the tree walks the surplus to the nearest store with room ("deposited"). With no
  player within the removal range minus 50 m, and in both removal passes just before `RemoveBot`, what is left moves
  straight into the group's stores ("surplus-stored"): the one item teleport the rules allow.
- **Bot removal range** (`Patches/BotRemovalPatches.cs`; user, 2026-11-26). The plugin config's
  `BotRemovalRangeMeters` (default 400, the game's) moves both removal rules for every bot: distant bots at that
  range, fauna cleanup 600 m further (1 km at the default). `KeepCrewWhenNobodyOnline` (default off, as the game)
  keeps Hired Hands crew when nobody is online. Transpilers swap only the range constants and the distant pass's
  `RemoveBot` call; a method that changed in a game update is left alone with a warning. The Ack carries the range.
- **Protocol** (`Core/PluginProtocol.cs`).
  - One-line `TextCodec` messages through `SendModMessage`. It calls the sender's own handlers too, so the two
    directions use channels 2876101 (to the plugin) and 2876102 (to the mod).
  - The mod sends Hello every second until an Ack arrives, and every 10 s after 30 s without one
    (`Core/PluginHandshake`). A different protocol version counts as no plugin.
  - Assignments are keyed by the bot's identity, which changes with every deployment. They carry the post and bed
    block ids (`PostId`, `BedId`, appended fields).
- **Without the plugin,** only roles that need no plugin actions are offered (`CrewRoles.NeedsPlugin`): Security and
  Pilot.

## Roles and tiers (mod; Phase 4, user decisions 2026-11-26)

- **Settings** (`Core/Settings`, `RoleSettings`, `TierSettings`): a `<Roles>` list with one `<Role Name="...">` per
  role (`Enabled`, `OfferWeight`, `MaxPerFaction`, `MaxPerGrid`, `<Tiers>`), and per tier `Name`, `Price`,
  `OfferWeight`, `BotSubtype`, `WeaponsContainer`, `Tool`, `Carry`, `MaxSpeed`, `MinHealth`/`MaxHealth`. The README
  has the defaults. The list is empty until `Validate`, because the XML serializer adds to a list it finds filled;
  `Validate` puts the roles in order, fills missing ones and missing tiers, drops unknown roles and duplicates, keeps
  at most 10 tiers, and repairs every out-of-range or empty value with a warning. `HirePrice`, the global `BotSubtype`
  and `WeaponsContainer` are gone; an old file's values are ignored.
- **Defaults** (user): tiers weighted 6 / 3 / 1 (60 / 30 / 10 % of a role's offers); 16 crew per faction, 4 offers per
  station; Security 4 per grid, Mercenary 0 (squads only), Pilot 1, the rest 2. Bots, suits and loadouts: "Bot data".
- **Offers** (`Core/OfferPicker`): a role by its weight among enabled ones, then a tier by weight. Roles that need the
  plugin (`CrewRoles.NeedsPlugin`) are offered only while its handshake holds. The price is the tier's, moved by
  `PriceVariancePercent`. Offers store role, tier and tier name (appended fields; older lines read as Security).
- **Hiring and assigning** (`Core/Rules`): `RoleHireProblem` refuses a disabled role, a plugin role without the
  plugin, or a faction at the role's `MaxPerFaction`. `AssignProblem` takes the role's grid count and limit: a limit
  of 0 means "joins a squad, not a grid". The crew screen gets each role's limit in the roster view.
- **Records** (`Core/CrewRecord`, `RecordCodec` rows 18–29): role, tier, watch (0–2), post and bed ids, leader, order,
  resume order, hold point, target. Older lines read as an unassigned Security guard. `Core/CrewAssignment.From`
  builds the plugin's assignment from a record (squad members carry no grid, post or bed; the tier's tool, carry and
  speed; the injured threshold), for Phase 5 to publish.
- **Spawning** (`Game/Server/BotFactory`): one cached definition per bot subtype, the model swap for the mod's own,
  and the tier's weapons container. A tier whose subtype isn't loaded is logged at start.
- **Plugin reads the tier**: the engineer's welder from `Tool`, medkits and quartermaster jobs from `Carry`, the
  injured threshold from `InjuredPercent` (protocol fields 16–19; older lines leave them 0, and the tier number
  decides as before).
- **Radio lines** (`Core/RadioCatalog`, `RadioLineFile`, `RadioLines`, `RadioBook`; user: our own lines, one set per
  role, 2026-11-26; gender and mods, 2026-11-27):
  - **Data, not code:** sets in `Data/HiredHands/RadioLines.xml`, read from every loaded mod (this one ships the
    built-in 259 lines there) and from the world's `RadioLines.xml`; the README documents the format. A set matches
    by models (definition name or subtype), the character definition's `Gender` and roles; a line has an event, an
    optional listener gender and its text. Bad entries are dropped with a log warning naming the mod.
  - **Choosing:** the matching sets; if any matching `Replace` set has lines for the event, only those sets (an empty
    text silences it); then lines for the listener's gender or none, and lines with `{0}` only with a detail.
  - **Gender:** the speaker's from its body's character definition (else the picked model); the listener's from the
    plugin's `greeted` event (appended field 4, the player character's `Gender`). The built-in gendered lines are
    pairs that differ only in the gendered word (sets "Role, men" / "Role, women", and "sir"/"ma'am" greetings).
  - **Saying:** a deployed member's "greeted" and job reports, from its body (else its post), when that kind's switch
    (`ChatGreetings`, `ChatBanter`, `ChatWorkReports`) is on, the same report at most once a minute. Moves, poses and
    internal reports have no lines, so they are never said. Banter: below.

## Posts, beds and banter (mod; Phase 5, user decisions 2026-11-27)

- **Post kinds** (`Core/PostKind`, `PostRules`; `Game/Server/PostBlocks.Kind`): cryo chambers (every vanilla bed is
  one) are beds; blocks with a respawn component are Medical; assemblers, refineries and ship welders Engineering;
  power producers Power; cargo containers and connectors Cargo; cockpits and remote controls that fly the ship Helm;
  any other terminal block Other. Programmable blocks, timers and event controllers are never crew blocks.
- **Who may be posted where** (user): Security at any crew block but a bed; Medic at Medical; Engineer at Engineering
  and Power; Quartermaster at Cargo; Pilot at Helm; Mercenaries have no post. One crew member per post and per bed
  (`Rules.PostProblem`, `BedProblem`); a bed must be on the crew member's post grid or one joined to it.
- **Records hold the ids** (`PostId`, `BedId`, `Watch`, and `HasDeployed` at row 30). A block counts as the
  faction's when a member owns it, or nobody does and a member owns the grid (`PostBlocks.IsFactions`). Older
  records: an assigned member's spawn block becomes its post, and it counts as deployed before.
- **Where crew appear** (`Core/SpawnRules`, user): the first time at the faction's working medical room or survival
  kit nearest the post (its grid group); later at its bed, else there; with neither, on a free floor cell beside the
  post (`PostBlocks.TryFindStandSpot`: up to 3 cells out, a block below toward gravity or the block's own down, room
  above, facing away). Nowhere at all refuses the assignment. Each spawn block has a 2 s cooldown.
- **Decisions:** `PostGone` (the post or its grid is gone or no longer the faction's: any body is removed, back to
  reserve) and `BedGone` (the bed is forgotten; sleep falls back to the floor at the post). A post on a grid that
  split or merged follows its block.
- **What the plugin is told** (`CrewAssignment.From`): every deployed member's assignment each reconcile pass (the
  link sends only changes), with the routine activity from `Routine.ActivityAt` (the world's
  `SunRotationIntervalMinutes`, 120 if unset, and the watch). A removed body's identity is forgotten.
- **Control panel:** each crew block's info shows "Crew: Name (post)" or "(bed)", from a posts message the server
  sends a faction's online members when it changes (and on the client's first query).
- **Banter** (`Core/BanterClock`, `RadioCatalog.Converse`; user: conversations in clusters, a pause between lines):
  per grid, among deployed members whose activity is Meal or Lounge, a cluster every 240-480 s, each line 5-9 s after
  the one before, only when a faction member would hear it (else it looks again a minute later). A cluster is a
  conversation (70 % of the time with two or more free) or one member's banter line. Conversations
  (`<Conversations>` in the line files; 21 built in) have 2-4 parts, each matched like a set and cast to a different
  member; `{0}` is the first name of whoever spoke the line before (for the first line, the next to speak). A member
  whose banter a `Replace` set takes over (droids, say) only takes parts that name its model.
- **Scenario hook** (`Core/TestHooks`, `Settings.ScenarioHooks`, off by default, test only): mod messages on
  channel 2876109 from the server process can hire and send requests as a player; replies go to the log.

## Bot data (mod; Phase 6, 2026-11-27)

- **Generated, not hand-written** (`tools/botdata/Build-BotData.py`): the four `Data/*_HiredHands.sbc` bot files are
  built from the game's own definitions plus `tools/botdata/CrewBranches.xml`, so a game update is picked up by
  rerunning it (`--check` reports stale outputs).
- **One tree, `HHCrew`** (`AIBehavior_HiredHands.sbc`): the vanilla `CombatBehavior` (turret cover, engage, target
  lost, seated target, alerts, aggro on sight, grid watch, greeting) with its Idle branch replaced by the crew's
  work and routine; roles branch inside the tree (`HH_IsRole`), so all roles share it (the plan had one tree per
  role). Before the combat branches come only a pilot seated at its helm on Duty (it stays seated in a fight), a
  squad's Regroup and boarding, and falling back from a fight to recover (Survival); everything else (surplus deposit, healing, squad Attack/Hold/Follow, sleep, jobs,
  meals, free time, duty) yields to a fight. `PreemptOnTakeover` and `ResetMemoryOnNodeExit` are vanilla's (true).
- **Definitions by suit** (`Bots_HiredHands.sbc`, `Core/BotSubtypes`): `HH_Crew` (vanilla NPC suit), `HH_CrewArmored`
  (150 health), `HH_CrewHeavy` (200), each a full copy of vanilla CombatAstronaut on `HiredHandsCrew` + `HHCrew`,
  and a `_Vanilla` twin on CombatAstronaut + CombatBehavior. A tier picks one by its health band; roles and tiers
  differ in the tree's branches and the settings (loadout, tool, carry), not in definitions (the plan had one per
  role and tier). Sight, fire range and aim stay vanilla, since the combat tree's distances depend on them.
- **Without the plugin** the game's bot factory returns no bot for an unknown behaviour type
  (`MyBotFactoryBase.CreateBot`), so `BotFactory.Spawn` uses the `_Vanilla` twin until the handshake holds: guards
  and pilots then fight as plain NPCs (the plan's fallback trees are the vanilla tree itself).
- **Suits** (`Characters_HiredHands.sbc`): `HH_Armored`, `HH_Heavy` and `_Female` versions, copies of
  `NPC_Astronaut(_Female)` whose container names a stat component with one stat, subtype `HH_Health150`/`200`,
  `Name` Health: stats are keyed by name (`MyEntityStatComponent`), so it is the character's health.
- **Model health** (`Game/ModelCatalog`, `Core/HealthBand`): character -> container -> stat component -> the stat
  named Health -> `MaxValue`, else 100; whitelisted for mods. The crew screen offers only models in the selected
  crew member's band (the roster view carries each record's band, rows "H") and shows their health;
  `Rules.ModelProblem` refuses others on the server; a saved model outside the band spawns the tier's own suit.
- **Loadouts** (`ContainerTypes_HiredHands.sbc`, `Core/Loadouts`): one fixed roll each (`MyBotLoadout` rolls one
  entry or one `Set`): `HH_Sidearm` (S-10 pistol, support roles), `HH_GuardLight`/`Medium`/`Heavy` (MR-20, MR-50A,
  MR-30E), `HH_MercMedium`/`Heavy` (MR-50A, MR-30E), `HH_MercElite` (MR-30E, launcher, 4 rockets).
- **Tools after spawn** (`BotFactory.Equip`): an engineer's tier welder and a medic's `Carry` medkits go into the
  inventory after the rolled gun, so the weapon policy keeps the gun.
- **Old settings** (Phase 4 files): a tier still naming `Mercenary` or its old `NpcCombatWeapons*` default gets the
  new default, with a log line; other values are kept.

## Crew looks (mod; user decisions 2026-11-27)

Research: .claude/docs/crew-skins-research.md.
- **Rolled at hire, kept** (`Core/Looks`, `ServerCore.RollLooks`): a model from the tier's `Models` that is loaded,
  in the health band and has a helmet, and a skin set from its `Skins`. Both go on the record (`Skin`, field 31);
  an empty model or skin (older records, or "tier's own" in the screen) is rolled at the next spawn.
- **Soft dependencies** (user): defaults name models from Male/Female character variety (2198705862, 2189492499;
  every 100-health tier) and More engineer characters (2028943594; Combat/Next Gen at 200 for Wardens and Elites,
  Builder for Engineers and Quartermasters, Explorer for Pilots), used only when loaded. Every tier also lists an NPC
  or HH suit, so Hired Hands dresses its crew without them. Model identifiers are character **Names** ("Male
  Astronaut 1"), not SubtypeIds: bot definitions and the medical room use names.
- **Skins** are vanilla asset modifiers, put on through `MyNpcAssetModifierComponent.TryAddAssetModifier` (no Steam
  ownership check; how Keen dresses NPC factions, `MyBotLoadout.ApplyFactionSkin`). The NPC suits and ours carry the
  component; models in `Settings.SkinModels` (player suits and the variety faces, all on the astronaut's materials)
  get one added at spawn (`BotFactory.ApplySkin`). Other mods' suits are their own skin (user): no component, the
  skin is skipped silently.
- **An added component survives** because the mod defines `NpcAssetModifierComponent/Default`
  (`Characters_HiredHands.sbc`): it saves with an empty subtype, read back as "Default", and
  `MyComponentContainerExtension.InitComponents` re-creates a saved component its container doesn't list only when a
  definition exists. Vanilla's NPC containers name `NPC_Character`, so they're unchanged.
- **Gender** (`Looks.GenderOf`): a model on the female animation controller whose definition leaves Gender at the
  game's default Male is Female (Female character variety sets none).
- **Helmetless models** (`ModelCatalog.Helmetless`): the definition's NeedsOxygen seeds the helmet-open state
  (`MyCharacterOxygenComponent`) and bots never close it; such models (`Astronaut_Nosuit`) are never rolled, but can
  be chosen since Phase 16 ("Helmetless crew"). The definition field is marked obsolete, so it's read from its
  builder.

## Squads (mod; Phase 7, user decisions 2026-11-27)

- **Joining** (`ServerCore.Squads.cs`, `Rules.JoinSquadProblem`): from the crew screen, by anyone who may manage
  crew, up to MaxSquadSize (0 turns squads off). A deployed member within 1 km (`SquadRules.JoinMeters`) walks over
  with its body; anyone else appears at the working faction medical room or survival kit nearest the leader within
  1 km (`KitNear`), unanchored (no grid's guard squad), following. With no kit there, joining is refused. A posted
  member keeps its post and bed on the record for standing down.
- **The leader** is whoever took the member: an online player (or, in scenarios, a bot) with a live body
  (`LeaderBody`). The leader's grid is the seat's grid, else the smallest faction grid whose box holds the leader
  (`FindLeaderGrid`). It is refreshed every reconcile pass and published as the member's `GridId`
  (`CrewAssignment.From(..., squadGridId)`), its work grid. Post and bed are published as 0.
- **Waiting** (`Reconciler.Squad`, `SquadRules.Wait/Resume`): with the leader logged off, dead or (for a deployed
  member) over 1 km away, a member that moves with the leader holds where it stands (`Waiting`, record field 32). It
  follows again when the leader is back. A member holding at the leader's order keeps its point and doesn't wait. A
  member on standby (its body removed) comes back at a kit near the leader once the leader is present.
- **Stand down** (`StandDown`): back to the post, walking if it is within 200 m, else standby there. Without a
  usable post, reserve. A leader who leaves the faction stands the whole squad down (`SquadStandDown`). Reserve
  always means out of any squad (`ClearAssignment` leaves it).
- **Orders** (`/hh`, keys, `SquadInput`): Follow, Hold (at the leader's position), Attack and Regroup go to the whole
  squad; the reply and one member's radio line acknowledge them. An Attack target is what the leader's camera ray
  hits within 500 m, ignoring the leader and what they sit in: a character, a block with its own entity, else the
  grid. The server checks it again (`TargetProblem`: it must exist, not be the faction's or a friend's, and be within
  500 m). An attack is answered by a fighter; a squad of support crew answers `order-attack-support`.
- **Keys** (`Core/KeyBindings`): `Keys.txt` in the mod's local storage, written with the defaults on first start.
  Keys are ignored while chat or any screen with a cursor is open, and need the exact modifiers.
- **Roles in a squad** (plugin): Security and Mercenaries fight as the vanilla guards (`SquadRules.Fights`). The
  other roles never chase, aim while closing in or seek out alerts: `HH_MayChase` gates the vanilla engage branch's
  chase and `HoldAndAimTarget` and the whole alert branch (the generator inserts it and fails if Keen's tree
  changes shape). Shooting what's in range and taking cover from turrets stay. An Attack order leaves them on the
  order before it (`SquadRules.Effective(..., role)`). The tree runs Attack and Hold before the role jobs, and Follow
  after them, so an away team works around its leader. Jobs are limited to 30 m around the leader (`NearLeader`):
  engineers repair there (no projection building), medics treat the leader and the squad first and need no grid
  (`SquadPeople`), and quartermasters supply the squad and the blocks near the leader.
- **Left behind** only counts while the member moves with the leader (Follow, Regroup); a member holding or
  attacking stays put.
- **Crew screen:** a third button row with **Take into my squad** / **Stand down**, and "Your squad: n / max" in the
  status line. The view carries the viewer's identity, MaxSquad and the leaders' names.
- **Not done:** a Squad panel beyond the screen button and status (orders are chat and keys). Leader emotes belong
  to crew-led squads, the escorts below; a player leader isn't animated by the mod.

## Escorts (mod and plugin; Phase 7b, user decisions 2026-11-27)

A crew-led squad that protects a player, the VIP. The VIP can lead their own squad at the same time: support crew
work around the VIP while the escort guards them all.
- **Records** (`Core/EscortRules`, record fields 33-38, assignment fields 20-24): `VipIdentityId`, `EscortRank`
  (Leader, Member, Leaderless), `EscortLeaderId` (the leader's record id, since identities change on each deployment),
  `Patrol` (None, Close, Perimeter), `PatrolIndex` and `PatrolCount`. `CrewRecord.InGroup` (squad or escort) and
  `GroupLeaderIdentityId` (the squad leader, else the VIP) let the squad code serve both: waiting, resuming, standing
  down, redeploying at a kit, the work grid (the VIP's), boarding and left behind.
- **Forming** (`HandleEscort`, `Rules.EscortProblem`): **Lead my escort** on the crew screen picks the leader:
  Security or a Mercenary above the first tier (Sergeant, Warden, Veteran, Elite). It takes MaxSquadSize members, two
  more at its role's top tier. One escort per player. The leader comes as a squad member joins (walking within 1 km,
  else out of a kit near the VIP) and recruits its members itself (`EscortRules.Candidates`): this VIP's leaderless
  members first, then fighters in reserve, then posted Security, the higher tier first in each. Each recruit must get
  there under the same rules (`CanReach`), so an escort far from a friendly kit gets no backup. It fills every slot
  at the start, then one free slot per reconcile pass while the leader is out with the VIP (`EscortPass`).
- **The split** (`EscortRules.Split`, the leader's call): one close guard while up to three are present (the leader
  counted), two for more; Security first, then tier, and on a tie the leader stays close. The rest walk the
  perimeter. Members not deployed get Patrol None until they arrive. The leader calls the split on the radio
  ("escort-split" naming the close guard).
- **Close guard** (plugin `HH_TargetCloseGuard`): a spot 2 m to the VIP's side (alternating by index), a step
  behind, walking when more than 2.5 m off, until within 1 m. It never chases (`MayChase` fails for it): it shoots
  what comes in range and stays by the VIP (`EscortRules.CloseLeashMeters` 10 m is the documented limit).
- **Perimeter** (`HH_TargetPerimeter`): a ring 40 m out, members spread around it, stepping π/6 on arrival or every
  20 s, alternate members each way. On the VIP's grid a waypoint is a stand spot inside the grid's box (40, then 20,
  then 10 m out, more than 5 m from the VIP); off grids, the planet surface; in open space, 10 m out.
- **Threats** (plugin `EscortWatch`, twice a second): whoever damages the VIP, the VIP's squad or the escort
  (`MyDamageSystem` after-damage handler, hooked per session), else the nearest Enemies character within 60 m of any
  of them. A threat is dropped when down, gone or unseen and not attacking for 10 s. The perimeter rushes it
  (`HH_TargetThreat`, shoot or chase, else close to 5 m); the close guard stays.
- **The leader's gestures** (`WatchEscort`): on a new split, EmoteAssistCome the first time, else pointing (forward,
  left, right, back) toward a perimeter member; on a new threat, EmoteCharge or EmotePointAggressive in turn, plus
  "escort-contact" naming it. Not while seated.
- **Orders:** the escort takes only the VIP's **Attack** (sent with the squad's; the reply names both). Follow, Hold
  and Regroup stay with the squad.
- **The leader gone** (`EscortRules.Repair`): the highest-tier member who can lead takes over ("escort-takeover"),
  keeps as many as it has room for, and the rest carry on leaderless ("escort-leaderless"): still escorting and
  defending, and first recruited back when a slot opens. With no member able to lead, the escort stands down.
- **Standing down:** `/hh standdown escort` (or the leader's button, **Stand down escort**) stands the whole escort down;
  a member's own stand down takes only that member. Standing down is as for squads (post, else reserve).
- **Medics in a squad** treat their squad first, then players and crew of the faction or an allied faction (Friends;
  peace alone is Neutral) within 30 m, on foot, other mods' NPCs excepted (`AlliesNear`).
- **Crew screen:** the escort button sits under the squad button; states "Escort leader", "Escort: close",
  "Escort: perimeter", "Escort: waiting", "Escort: on the way"; the status line adds "Escort: Name". `/hh squad`
  appends the escort's leader, size and patrols.

## Pilots (mod and plugin; Phase 8, user decisions 2026-11-27)

Research: .claude/docs/pilot-research.md. Ships stay player-owned, shared with the faction: the helm post links pilot
and vehicle, with no crew ownership and `BuiltBy` unchanged. The vehicle's own blocks do the flying; nothing moves
a body or a grid.
- **Drivers** (`Game/Server/Vehicle.cs`, `HelmRules.Driver`):
  - **Rover:** wheels, natural gravity and not enough lift to hover.
  - **AI blocks:** otherwise the AI Flight block with an AI Task block's waypoint mission (OneWay, speed limit,
    collision avoidance), started with the blocks' "ActivateBehavior" switch. The pilot switches both blocks on
    first, since ships are often saved with them off.
  - **Remote Control:** else its autopilot.
  - The helm's own grid is searched before its subgrids, so a docked drone's AI blocks or Remote Control on a rotor
    are never used. An active autopilot outranks the seated cockpit, so the pilot stays seated while it flies.
  - The vehicle is looked up again every few seconds, carrying over whether it was driving.
- **The rover driver** (`Core/RoverControl`): the game's autopilot never drives wheels, so the seated pilot works the
  cockpit's controls every tick (`MoveAndRotate`, a player's keys; the game applies wheel input only from the
  controlling seat with its pilot in it). It steers straight at the goal, slows on slopes, and brakes when a ray
  ahead hits anything that isn't the vehicle. A rover's distances are measured along the ground, since its helm may
  ride metres above the wheels.
- **Orders** (`RequestKind` 19-22: Fly, StopFlight, Disembark, EscortVehicle):
  - the crew screen's pilot panel (pick one of the viewer's GPS markers, Fly there or Stop);
  - `/hh fly <marker> [speed]` and `/hh stop`; without a name the order goes to the squad pilot of the vehicle the
    player sits aboard, else the faction pilot posted at its helm.
  - The speed is capped by the tier: Cadet 30, Navigator 60, Ace 100 m/s; 0 asks for the limit.
  - The flight order (record fields 39-44) is kept through standby.
- **Supervision** (`ServerCore.Pilots`, every 10 ticks; a rover's controls are held every tick):
  - Arrival is within 25 m for a ship, 8 m for a rover ("flight-arrived").
  - No metre of progress in 15 s: "can't get through" ("flight-stuck"), and a flight to a point ends.
  - A deployed pilot gets 120 s to reach its helm; a ship flies on meanwhile, a rover waits.
  - A lost helm, a station or nothing to fly with calls the order off ("flight-aborted").
  - **Standby in flight:** the flight goes on, and the pilot's lines come from its helm.
- **Squad pilots** fly the player's vehicle. A squad pilot takes a free helm when the leader boards and stays aboard
  when the leader gets out. `/hh disembark` takes everyone of the squad out of their seats, pilots too, the leader
  first. While a pilot is at a helm:
  - the squad's Follow keeps the vehicle 25 m (rover) or 60 m (ship) from the leader;
  - Hold stops it, and Regroup brings it to the leader;
  - Attack rushes the target;
  - `/hh fly` flies it to a marker while the leader rides along.
- **Escort pilots** (`EscortVehicle`: **Crew my escort** on the crew screen, with a pilot selected) crew a posted vehicle for the
  player's escort. The leader decides:
  - **Cover** while the VIP stays put: half the ring out, at its place's angle ("vehicle-cover").
  - **Patrol** while the VIP moves (10 m within 10 s): a ring of 8 points, 100 m (rover) or 200 m (ship) out
    ("vehicle-patrol").
  - **Rush** the escort's threat (the plugin's "escort-threat" event): a point 50 m short of it, zigzagging 15 m
    either side every 3 s; the turrets do the fighting ("vehicle-rush").
  - Ships on a planet keep 30 m above the people they guard.
- **Plugin** (`HiredHandsCrewActions.Helm`): a pilot with `Assignment.AtHelm` (a flight order or an escort vehicle;
  assignment field 25) goes to its helm post whatever the routine says and stays seated, in a fight too. A squad
  pilot at any helm stays seated until the mod takes it out.
- **Walking a deck near a planet** (`HiredHandsCrewActions.Deck`, `Core/DeckPath`):
  - The problem: within 500 m of a planet the game's pathfinder maps only voxels and static grids
    (`MyRDPathfinding.GetNavigationArea`, `MyNavigationInputMesh`), so a bot can't plan a path on a rover or a
    landed ship.
  - Every walk in `HHCrew` goes through `HH_GotoUntilArrival`. Standing on such a deck with its goal aboard, the bot
    walks a breadth-first route over standable floor cells (diagonals only past two open sides), replanned every
    2 s, step by step with `GotoNoPath`. Anywhere else it is the game's own walk.
  - A walk with no 0.3 m of progress in 5 s fails as the game's does, or arrives if it is within seat reach.
- **Stuck pilots** (user, 2026-11-27): after the usual stuck wait, a pilot on its way to its helm is put into the helm
  seat (`AttachPilot`, reported `teleported Stuck`) instead of beside it. This covers flush cockpits that a bot can't
  stand within 2.5 m of.
- **Getting out of a seat** (`MyCockpit.RemovePilot`):
  - A seat records where its occupant sat down from (`AttachPilot`'s `storeOriginalPilotWorld`) and puts a bot back
    there without checking the spot. A bot teleported into the seat would therefore come out inside the block, and
    a moving hull's collision killed it in a scenario (`/hh disembark` takes crew out the same way).
  - The plugin's seat teleports (stuck pilots, left-behind members) record nothing, so the game searches for a way
    out (`FindBotExitPosition`).
  - A pilot redeployed into its helm appears at the stand spot beside the seat first, so it later gets out there.
  - **A walk waits for the navigation** (`Init_DeckGoto`, 2026-12-08): the game's navigation copies the body's place
    only in its own update, so in the tick a bot gets up it still stands in the seat. A walk planned then starts from
    inside the block, and the route planner flies it by jetpack instead (`MyBotRoutePlanner.PlanGoto`), slowly and
    bumping along the floor. Every crew walk now waits, up to 1 s, until the navigation is within 1 m of the body.
    Found by `WalksToPostAndBed`, which failed whenever the bot got out on the bed's side (after `WagesPayday`, on
    `main` too): its walk back took 900 frames instead of about 330.
- **Not done:** carrier fighters (launch, fight, return, dock) are a later phase; crew-owned ships were researched
  and not taken up (ships stay player-owned).

## Field jobs (mod and plugin; Phase 10, user decisions 2026-11-28)

Planets and moons first: every field order is refused off a planet. Combat still comes first.
- **Miner role** (seventh, support with a pistol, `MaxPerGrid` 2): Prospector 15k with the basic hand drill, Driller
  30k with the Proficient (`HandDrill3Item`), Foreman 60k with the Elite (`HandDrill4Item`); Miner and Frozen skins.
  Posts: refinery, ore detector, cargo container or connector. Posted on Duty, it mines its ore (record field 45,
  the crew screen's **Ore** button, `RequestKind.SetOre` 23; empty: any ore but stone and ice) within
  `MinerAreaMeters` (100) of its post grid and hauls to that grid. `/hh mine <ore>` aimed at a grid (or a block of
  its mechanical group) sets the ore of the faction's miners posted there instead of ordering the squad
  (`FieldRules.PostedMiners`, the Ore button's checks; "ore" alone means the nearest). The order key names no ore,
  so it never changes a post's ore.
- **Squad orders** (`/hh mine [ore]`, `/hh salvage`, `/hh explore`, and `/hh forage` from Phase 13 (see "Farmer");
  Ctrl+Alt+M/G/E/B; `ServerCore.Fields`). Who does
  what is `FieldRules.Job`:
  - miners mine (a named ore within 20 m, read from the voxels; else the aimed spot; the ore named becomes the
    miner's, record field 46 holds the order's);
  - engineers salvage with a grinder of their welder's level, only unowned grids and grids of factions at war with
    the leader's (neutral and friendly grids are refused); the reputation the game takes goes to the leader
    (`Patches/ReputationPatches`, a prefix on `DamageFactionPlayerReputation` for GrindingWelding);
  - quartermasters collect and haul; medics keep treating; fighters guard the work (Hold, within 30 m);
  - Explore: everyone scouts a ring round the point, as wide as the role's (`FieldRules.ScoutMeters`); each role's
    focus decides what it reports. Ore and wrecks become GPS markers for the leader ("HH: Iron ore"), once per find
    (rounded to 20 m); threats are radio calls.
- **Assignment** (fields 26-29): the ore, the work radius, the haul grid (the leader's vehicle, the one they last
  sat in; a posted miner's grid; 0 for the nearest faction cargo in the area) and the second tool (the grinder).
- **Hauling:** at a pack 90% full, or when the work near is done. On a planet the worker uses a store it can reach
  from the ground beside the vehicle (a player's 5 m from the head, clear of the vehicle's blocks, under a chassis
  too), else one over the deck. The store picked is kept while it has room. With no cargo: "no-cargo", and the
  work stops.
- **Power:** energy is one of the six needs (see "Survival", Phase 11).
- **Digging the way a player does** (`HiredHandsCrewActions.Field`, `FieldVoxels`):
  - A voxel's value sits at the planet's corner plus its coordinate, with no half-voxel offset
    (`MyVoxelCoordSystems`). Scans and aims use those points.
  - The hand drill cuts a sphere 1 m along its aim from the weapon's origin, 0.35 m × the tier's
    `DistanceMultiplier` across (`MyDrillCutOut`). Each shot takes `255 × (0.5 + 0.5 × (r − d))` from every voxel
    in the unit box round it (`MyVoxelGenerator.CutOutShapeWithProperties`), so a voxel up to 1.1 m from the centre
    clears in a few shots. The digger aims at one voxel at a time, the one whose distance best fits the 1 m.
  - It digs crouched: the origin drops from 1.7 m to 1.1 m, so the cut reaches below its feet.
  - Higher above the ore than a 35° line at its distance, it clears the layer under its feet and ahead, and sinks;
    otherwise it tunnels ahead. So it leaves a ramp it can walk back up with its haul. It never walks while it
    drills: a new `BeginShoot` restarts the drill's heat-up, which makes no cut.
  - **Dedicated servers:** only the graphical weapon pass moves a drill's model, and a dedicated server skips it
    (`MyCharacterWeaponPositionComponent.Update`). The model keeps the matrix it was equipped with, and the drill cuts
    along it (`MyHandDrill.DirectionToTarget` feeds `ShootDirection`). The plugin points the model where the bot
    aims, as a client's pass would (`PointDrill`).
  - Ore falls as pieces and is picked up within a player's 3 m (`PickupItem_Implementation`). The next voxel of a
    vein within 4 m is dug from where the miner stands. No progress in 45 s skips the voxel.
- **Walking on the ground:** a field job's goal on a planet is a ground goal for the stuck rule, so the bot is moved
  to the ground at its goal when stuck (a rover's deck has no way down). While a walk waits on that, the branch
  holds (`HH_AwaitWalk`) instead of falling through to the post, and the work action runs only after its "at" check.

## Survival (mod and plugin; Phase 11, user decisions 2026-11-28)

Crew have a player's six needs (health, energy, oxygen, hydrogen, food, radiation) and replenish them the player's
way; a body without a helmet needs breathable air instead of suit oxygen ("Helmetless crew"). Engine facts:
`.claude/docs/survival-research.md`.
- **Suits** (`Build-BotData.py`; user 2026-11-28: crew are like players, with or without the plugin):
  `HH_Suit(_Female)`, `HH_Armored(_Female)` and `HH_Heavy(_Female)` (100, 150, 200 health) have the NPC suit's look
  with the player suit's survival fields, read from `Characters.sbc` (oxygen use, a hydrogen jetpack, a battery that
  drains, `ReducedEnergyOnSpawn`).
  - `HH_Suit(_Female)` use the player's own stat component (`Default_Astronaut(_Female)`), so a mod that changes the
    player's stats changes theirs too (More Engineers adds water and sleep).
  - The armoured suits get `HH_Survival150/200`: the player's stats and scripts at generation time, with health
    `HH_Health150/200` scaled from `SpaceCharacterHealth` (its reduced value on respawn scaled too). A mod's later
    change to the player's stats doesn't reach them until the generator is rerun with it.
  - Reduced stats on respawn (`EnableReducedStatsOnRespawn`) apply to every body as to a player's; a body whose
    record kept levels starts with those instead.
  - The `_Vanilla` definitions wear the same suits. `Core/Looks.ForSpawn` turns the vanilla NPC suits that older
    settings and records name into `HH_Suit(_Female)`.
  - Other mods' characters keep their own definitions and needs (the B1 droid of Attack of the Droids uses little
    oxygen and has its own health stat and no food; the variety faces wear player suits).
- **Without the plugin** (`ServerCore.Care`, `CrewBody`): the vanilla combat tree can't walk anyone anywhere, so the
  mod does what works on the spot, once a second by the same rules: low-need radio lines, meals and kits through
  the game's own consume call (`MyInventory.ConsumeItem`, which applies the effects and refuses while one works; a
  body that lost health in the last 10 s counts as fighting). At spawn a body packs its kit from faction-owned cargo
  on the grid it appears on, and starts with its record's health, food, radiation and immunity (energy and gas need
  the plugin). Levels go on the record every 30 s and before a standby despawn.
- **Which needs exist** (`Core/SurvivalRules.Applies`): oxygen with `EnableOxygen` and a suit that uses it, hydrogen
  with `EnableJetpack` and a hydrogen jetpack, food with `FoodConsumptionRate` > 0 and a food stat, radiation with
  `EnableRadiation` and a radiation stat, energy unless unlimited, health always. A droid without oxygen use or a
  jetpack never seeks either.
- **Thresholds** (Settings `<Survival>`): energy, O2 and H2 25%, food 30%, radiation 40%, health
  `InjuredThresholdPercent`. Past a threshold a need is low, past half of it critical; radiation is critical at the
  stat's damage level (74.5%). A low need is said once on the radio (`hungry`, `low-oxygen`, `low-hydrogen`,
  `irradiated`, `low-power`; detail: the level).
- **Seeing to a need** (`SurvivalRules.Steps`; the plugin's `HiredHandsCrewActions.Needs`): only while it is low,
  the most urgent first (critical before low, then health, energy, oxygen, hydrogen, food, radiation). Health waits
  while a medic treats or comes.
  - Out of a fight and short of critical, supplies are spared (user):
    - health: nothing while it regenerates in breathable air (the game's effect is on and reaches the threshold),
      then a carried meal that heals while food has room for it, then a healing block, then a medkit;
    - radiation: nothing while it falls, then a shelter, then a modded food that lowers it, then a radiation kit;
    - energy: a block, then a powerkit; food: a meal, then the stores;
    - oxygen and hydrogen: bottles refill the suit by themselves (the game's own), so a block, then a bottle from
      the stores.
  - In a fight or at critical, kits come first.
  - **Falling back** (user, 2026-12-03: "no one wants to die"): with health, energy, oxygen or food low, or radiation
    high (`SurvivalRules.Retreats`: every need but hydrogen, which is no emergency), a crew member fights defensively
    (`HH_MayChase` fails: no chasing, no seeking alerts; it still shoots what is in range). In a fight, once what it
    carries is used up, it walks to the need's care (a block, a seat, a shelter, the stores) ahead of the vanilla
    combat branches ("falling-back", detail: the block). A copy of the Needs branch gated by `HH_InFight` sits
    before them, so out of a fight the combat branches can still pick up a new enemy.
    - The walk (`HH_CareGoto`) fires back. The walk holds the game's one target slot (`AiTargetBase`) for its
      destination, so the plugin keeps the enemy it was fighting itself. It sees it with the game's head-to-head ray,
      within the bot definition's `SmallArmsFireRange`. It aims through the navigation's aiming, which turns the body
      apart from the walk, and fires once the aim is within 6 degrees (`ReturnFire`; the game's 3 degrees for a bot
      standing still held fire most of a walk). It keeps firing at the block it
      reached (a medical room heals while it shoots). The game's route planner flies the walk by jetpack when that is
      quicker and allowed (`AllowRouteFlight`).
    - A squad member falls back within 150 m (`SurvivalRules.CareRange`; at critical, 1 km as before). With nowhere
      to go it says "nowhere-to-recover" once and fights on defensively.
  - **Starving** (food critical, nothing carried, no meal in the stores in reach, out of a fight): it lies down in its
    own bed, else the nearest free bed or cryopod (a squad member: the leader's vehicle or a faction grid within 1 km),
    where hunger stops ("starving", detail: the bed). It gets up when a meal reaches it (a quartermaster may hand food
    to someone lying in a bed or cryopod) or the stores (checked every 5 s), or when a fight starts.
  - Eating and kits happen on the spot in the watch (twice a second, also in a fight) through the inventory's own
    consume call (`InventoryConsumeItem_Implementation`, one effect at a time); events `ate` and `used`.
  - **Meal choice** (`Core/Consumables`, from each item's definition, never a list): the biggest meal that fits the
    room left (5% slack), else the smallest of which half is used. Items that hurt are eaten only when starving,
    with nothing else carried and health to spare. Raw meat and Expired Slop have negative food and are never eaten.
  - **Walks** are the tree's Needs branch (after combat and the pre-standby deposit, before field jobs and work; its
    fight-gated copy comes before combat).
    `HH_SeeToNeeds` picks a block every 5 s: the nearest working friendly one within 150 m on the work grid's group.
    - Health: a medical room or survival kit that heals. Energy and gas: one that refuels (gas only where the grid
      has it), else a free seat on a powered grid (sitting plugs the suit into the grid, `MyShipController`'s
      recharge socket). Any seat recharges energy, chairs, couches and beds included. Gas reaches the suit only
      through the seat's own conveyor endpoint (`MyResourceDistributorComponent`), so only a conveyored cockpit or
      cryopod that reaches a working tank or generator with the gas refills O2/H2 (`SeatGivesGas`; user, 2026-12-03).
    - Beds and cryopods (both `MyCryoChamber`) also stop hunger while someone lies in them (`MyFoodStat`).
    - Shelter: a free pressurized cockpit, else a block in an airtight room (given up if the bot is still exposed
      there). Stores: food and bottles.
    - A block fills energy and gas to 99% and heals to 99% (`healed`, `recharged`, `refilled`); a shelter is kept
      until radiation is at half its threshold. A walk with nowhere to go is not tried again for 30 s, and the next
      step (a kit) is used instead.
- **Squads** go off alone only at critical (user): to the leader's vehicle first, else any friendly grid within 1 km
  ("sheltering", detail: the block; "recovered" when done; "nowhere-to-recover" once when there is none, and it keeps
  following). Below critical they use what they carry, unless they are falling back from a fight (within 150 m).
- **Radiation reaches crew** (`Crew/CrewHazards`): the game applies its hazard sources to online human players only,
  so every 100 frames the plugin runs the same sources on every crew body with the game's checks and effect
  (`CanBeAffected`, `GetCurrentExposure` scaled to 100 frames, the component's threshold, `Apply`). Other NPCs are
  untouched.
- **Personal kit** (Settings `<Kit>`, `Core/Provisions`): 2 meals, a medkit and a powerkit; an O2 bottle, an H2 bottle
  and a radiation kit where those needs apply. Supporting roles keep `Extras` (4) more of their own supplies
  (`Core/RoleDuties`: the quartermaster everything, the medic radiation kits, the chef meals in Phase 12). A medic's
  medkits are left to its own restock up to its tier's `Carry` (`RestocksItself`): with both top-ups taking from one
  store, whichever ran first decided what the medic held (`MedicTreatsCrew` failed once on it, 2026-12-03).
  On Duty with nothing else to do, a crew member tops the kit up from a store of its grid (a squad member: the
  leader's vehicle), checking every 10 s ("resupplied"). It takes the meals it would eat whole at its food threshold.
- **Supporting roles:** the quartermaster's people jobs cover crew: a kit's worth of whatever a low need calls for
  that they don't carry. A medic also treats the irradiated with radiation kits (the injured first). Overlap
  (`RoleDuties.Takes`): a specialist takes its own jobs first; a quartermaster treats only when no medic is free: a
  quartermaster on Duty with a medkit of its own picks a patient as a medic does (`HH_PickPatientIfNoMedic`, the
  tree's branch before its supply jobs) when none of the faction's medics on duty on its grid group (on an away team,
  in its squad) is without a patient. It treats with its own medkits and fetches no more for it.
- **The routine eats for real:** once a meal, when food has room for a whole one, it eats the carried meal that fills
  it best; with none, only the animation, as before.
- **Levels carry over through standby** (record field 47, assignment fields 30-42): the plugin reports the seven
  levels (`Core/Vitals`: health, energy, O2, H2, food, radiation, immunity) every 30 s and when the mod asks before it
  removes a body (`vitals-request`, answered during the call). The mod keeps them on the record and sends them in the
  assignment, and the plugin gives them to each new body once.

## Chef (mod and plugin; Phase 12, user decisions 2026-12-03)

- **Role** (eighth, support with a pistol, `MaxPerGrid` 2): Cook 15k, Chef 30k, Head Chef 60k; tiers carry
  `CookSpeedPercent` (100 / 150 / 200: hand cooking at that share of a Food Processor's speed) and `Plans` (the
  Head Chef); Retro and Racing skins.
- **Posts** (`PostKind.Kitchen` 10, `PostBlocks.Kind` by `RoutineRules.IsKitchen`): a Food Processor or a terminal
  kitchen block (inset kitchen, fridge, microwave, oven, food dispenser, vending machine). The full Kitchen, coffee
  machine, sink and bar counters have no terminal, so they can't be posts; the chef cooks at them anyway. A Food
  Processor is a chef's post only, so engineers can no longer be posted there (an engineer already there keeps it).
- **Stock:** `Settings.MealsPerCrew` (4) for each crew member assigned on the chef's grid group (the plugin counts
  its assignments; at least the chef). Meals stored (cargo, connectors, assembler outputs) and queued count.
- **Menu** (`Core/Cooking`): recipes are read from every assembler's blueprint classes whose one result is food that
  doesn't hurt, so mods' recipes and food count. A meal is worth its food plus its healing. Crew must be able to
  eat it whole at the food threshold (the routine's rule): a meal they can't eat whole counts half and comes after
  every meal they can. A Cook or a Chef cooks the best run the stores (and what it carries) allow now. A Head Chef
  picks the run after which the stores still cook the most value, playing the rest out greedily: two slaws and two
  fruit bars before a chili and a fruit bar. A chef's own meal (record field 48, the crew screen's **Meal** button,
  `RequestKind.SetMeal` 24; `/hh cook <meal>` aimed at its grid sets every faction chef posted on that group,
  `Cooking.PostedChefs`) is the only one it cooks.
- **Plugin** (`HiredHandsCrewActions.Kitchen`; the tree's Chef branch comes after the Quartermaster's):
  - with a full stock or nothing to cook, it looks again after 10 s and falls through to its post; with nothing to
    cook it reports "no-ingredients" once (again after it next cooks);
  - posted at a working Food Processor that can make the meal, it walks there and queues the runs the stock lacks
    ("queued"); the processor draws the ingredients through its conveyors, as a player's queue does;
  - otherwise it is the processor: it takes the ingredients for up to 5 runs from the nearest store holding them,
    walks to the nearest finished kitchen block of any kind, works the recipe's time (the blueprint's time over the
    processor's `AssemblySpeed`, then the world's `AssemblerSpeedMultiplier` and its tier's speed), turns one run's
    ingredients into the meals ("cooked") and, with nothing left to cook from, carries them to the nearest cargo.
    A run broken off (a fight, a meal) starts over.
- **Kit and duties** (`RoleDuties`): cooking is the chef's main duty; it keeps `Kit.Extras` more meals. Handing out
  is its secondary duty: with no quartermaster on duty in its squad or escort, or posted on its grid group, it takes
  the quartermaster's people jobs (`PlanTrip`, no blocks) with only their meals (`SuppliesOnly`), first in its branch.
  It hands over meals it carries, its cooked ones included, else fetches them from the stores.
- Ordering ingredients or whole meals: the Broker's home duties (below, "Broker"); with no broker on duty, the chef
  orders them itself.

## Farmer (mod and plugin; Phase 13, user decisions 2026-12-03 and 2026-12-05)

Research: .claude/docs/farming-research.md.
- **Role** (ninth, support, `MaxPerGrid` 2): Farmer 15k, Botanist 30k, Agronomist 60k, armed pistol / MR-20 / MR-20
  (`HH_Sidearm`, `HH_GuardLight`); Ghillie and Scavenger skins. Tiers carry `Plots` (4 / 8 / 16 tended),
  `GrowthPercent` (110 / 125 / 150: its plots grow that much faster), `BonusYield` (+1 / +2 / +3 produce per
  harvest on the game's 2-4), `Plans` (the Agronomist plans crops and makes seeds), `ForageMultiplier` (x2 / x3 / x4
  of a player's take from a bush or a kill) and `ForageMeters` (100 / 150 / 200).
- **Posts** (`PostKind.Farm` 11, `PostBlocks.IsFarm`): a farm plot (a block with `IMyFarmPlotLogic`) or an irrigation
  system (an O2/H2 generator whose subtype names irrigation).
- **Crops** (`Core/Farming`): from every seed definition (mods' too). Balanced: the crop whose produce, stored and
  growing, covers least of what the meal recipes call for (one run of each), ties to the most called for, then the
  most seeds, then the name; a crop no recipe uses comes last. A farmer's own crop (record field 49, the crew
  screen's **Crop** button, `RequestKind.SetCrop` 25; `/hh plant <crop>` aimed at its grid sets every faction farmer
  posted on that group, `Farming.PostedFarmers`; "balanced" or nothing clears it) is the only one it plants.
- **Plugin** (`HiredHandsCrewActions.Farm`; the tree's Farmer branch comes after the Chef's), on Duty:
  - it claims the nearest working plots of its post's grid group, up to its tier's count, skipping those another
    farmer holds (claims last 30 s unless renewed);
  - it stores its harvest (pack full, or nothing left to tend) in the nearest cargo ("hauled");
  - it harvests a grown plant into its pack with its bonus ("harvested") and clears a dead one ("crops-died"). A
    grown plant below full health that is healing is left until it is whole again (user, 2026-12-06): the game gives
    the full 2-4 roll only at 100 health, else 2. A plant heals only by itself, at its seed's `HealthRecoveryRate`
    (vanilla: 10 a minute) while watered and out of extreme heat or cold (`Farming.WaitToHeal`; health and the plot's
    temperature read by reflection). It empties an algae farm once half full; it plants an empty plot with the
    picked crop, fetching the seeds for its empty plots from the stores and taking them as a player's planting does;
  - "thirsty-crops" once for a dry plot with a live plant; "no-seeds" once when empty plots have nothing to plant;
  - its plots grow faster while it is on Duty and they are watered: the extra frames come off the plot's own growth
    timer (`m_plantGrowthTimeRemainingInFrames`, by reflection), never past the game's last step, which rolls the
    harvest;
  - an Agronomist with empty plots and no seeds queues seed recipes at a Food Processor of the group, as many as
    the empty plots lack less those stored and queued, and never below two of the produce ("queued").
- **Hunting and gathering** (`/hh forage`, Ctrl+Alt+B, `SquadOrder.Forage` 8, `FieldJob.Forage` 7;
  `HiredHandsCrewActions.Forage`): on a planet, within its tier's area of the aimed spot, a farmer hunts the live
  animals first (any animal bot's model: wolves, spiders, mods' animals) with the vanilla engage actions, then loots
  kills and picks wild bushes, nearest first. A kill keeps its loot in its body (WolfLoot 1-4 raw mammal meat,
  SpiderLoot 1-3 raw insect meat), taken as a player's loot screen does ("hunted", the animal's name); a bush is
  picked with the game's `MyForageableEntity.Forage(collectorId)` ("foraged"). Its tier's multiple of what came in is
  added. With nothing left it says "nothing-to-forage" once per order point and hauls what it has, like a miner;
  quartermasters collect and haul, everyone else guards. On Explore a farmer loots kills and picks bushes within
  20 m as it scouts, and hauls when its pack is full.
- **Where bushes exist:** as entities only in loaded environment sectors: near any bot on a dedicated server (its
  physics sectors, LOD -1), near the player's camera in a local game (LOD 0).
- Ordering seeds: the Broker's home duties (below); with no broker on duty, an Agronomist orders them itself. The
  quartermaster's generator stocking already feeds irrigation systems ice.

## Broker (mod and plugin; Phase 14, user decisions 2026-12-06)

Research: .claude/docs/broker-research.md. Away teams, then home duties (ordering for the base; below).
- **Role** (tenth, support): Middleman 20k, Broker 40k, Arbitrageur 80k, sidearm; Proper and Metallic skins. Tiers
  carry `HagglePercent` (5 / 10 / 15: off what it buys, onto what it sells), `ContractBonusPercent` (10 / 20 / 30 on
  contract rewards), `StationsCompared` (0 / 3 / -1 = all of the faction's visited stations) and `Plans` (the
  Arbitrageur arranges private deals).
- **Posts** (`PostKind.Trade` 12): a store, ATM or contract block (vending machines and food dispensers stay
  kitchens). A posted broker orders for its base (home duties, below).
- **Authority** (`Core/BrokerAuthority`, record field 50 "0000000000|50000"; all off at hire): Off / Ask / Auto for
  each of ten categories (`TradeCategory`: buying, selling, deliveries, acquisitions, ship hauling, combat, escort,
  find, repair, salvage) and a per-deal credit cap. `/hh broker [<category> <level> | contracts <level> | trade
  <level> | cap <credits> | off]` sets the brokers in the sender's squad, else those posted on the grid group the
  sender aims at (`Brokerage.PostedBrokers`; `RequestKind.Broker` 26; faction managers only, `Rules.BrokerProblem`);
  the crew screen's **Trading** button cycles buying and selling together and its hint
  shows the rest.
- **Lists** (record fields 51-52, `TradeLists`): a wish list (`/hh want <item> | remove <item> | clear`) and a sell
  list with a reserve kept in the cargo (`/hh sell <item> [keep N] | remove <item> | clear`). Items by the name the
  game shows, matched against every public physical item (`ItemNames`, `Brokerage.MatchItem`).
- **Plugin** (`Crew/BrokerWatch`, every half second, each broker in a squad, and posted brokers at a docked base; no
  tree branch, it follows the squad):
  - **At a station:** within 150 m of the grid of an NPC faction's `MyFactionStation` with a store. On arrival the
    leader's identity records the visit (`AddVisitedStation`), the broker hands in delivery packages it carries for
    this station, and it radios the top three deals ("deal-tip", one every 4 s, each price once): offers under cost
    and orders over cost here, and price gaps against the stations its tier compares (`Brokerage.Tips`). New tips
    follow each change of the store's prices (an economy tick).
  - **Trading**, every 5 s, one deal at a time, each item once per price change: buying (the squad's kit items short
    of members x kit, then the wish list, only at or under cost after haggling) before selling (the sell list above
    its reserve, only at or over cost); amounts within the cap, the stock, the space and the faction's (or the
    station faction's) balance (`Brokerage.BuyAmount`, `SellAmount`). Prices are the store's, haggled; the faction's
    account pays and is paid, the station faction's the other side; the store's amount changes as the game's own
    purchase does. Goods go to and from the squad's vehicle (`HaulGridId`, else the leader's grid) while it is docked
    to the station (same logical group), else the broker's pack. "bought", "sold", "no-funds".
  - **Ask:** the broker radios the deal ("deal-offer") and waits up to 2 minutes for `/hh deal yes|no`
    (`RequestKind.DealAnswer` 27, `PluginMessageKind.DealAnswer` to every broker of the squad); yes re-checks and runs
    it, no says "deal-declined". With no broker in the sender's squad, a faction manager's answer goes to the oldest
    deal a crew member at a base proposed in the last 2 minutes (the mod notes each "deal-offer" until a result).
  - **Contracts** at the station's contract list: the category is the contract type's subtype
    (`Brokerage.ContractCategory`). Deliveries and acquisitions are taken in the broker's own name (its 3 slots; the
    faction pays the deposit, and the broker's account is emptied into the faction's after each), the rest in the
    leader's. A bot's identity has no bank account (the game opens them for players), so the broker opens one
    (balance 0) before its first contract; without it the accept failed silently. The reward and the deposit must stay
    under 1,000,000 (`Brokerage.OwnAccountLimit`): the game's "MillionaireClub" check runs when an account reaches a
    million and, for a bot's identity, throws on a dedicated server in the middle of the payout (the deposit was
    lost); a bigger one is taken in the leader's name. The reward is raised by the tier's bonus once accepted
    (`RewardMoney`, by reflection). An acquisition is taken only when the docked vehicle or the broker's pack holds
    the items and the reward beats their best order here, and is handed in at once from whichever holds them; what
    it holds for this station and didn't finish is handed in again every 5 s (`FinishHeld`). Stations' own
    acquisitions take the items away; a mod's (`IMyContractAcquisition`) pushes them through the contract block's
    conveyor port into the station's cargo, and fails while none is connected. "contract-taken", "contract-done".
  - **Arbitrageur:** with acquisitions authority, it sells its sell list as a private deal at the order's price plus
    its bonus (30%) instead of haggling ("deal-arranged"); no contract entry appears in the game's list.
- **Wish list stock** (user, 2026-12-06): `/hh want <item> [N]` (or `keep N`) keeps N in stock: the vehicle's cargo
  and the pack away, the base's stores at home (`Procurement.WishWanted`). Without N, an away team buys what one deal
  allows each price change, and a home broker none. The record's text is the sell list's ("id=N;..."); an older list
  of bare ids reads as items without a stock.
- **Home duties** (`Core/Procurement`, plugin `Crew/OrderWatch`; user, 2026-12-06): a broker posted (not in a squad
  or escort) and on Duty, with buying not Off, orders for its base (the post's grid group) every 10 s.
  - **Needs** (`OrderWatch.Needs`, most pressing first; what is on its way counts as stored): kit supplies (medkits,
    powerkits, O2 and H2 bottles, radiation kits: each crew member's kit on the base, with the supply roles' extras,
    less the stores); meals (`MealsPerCrew` for each crew member on the base, less the stored and queued meals: with
    a chef posted there, nothing while it can cook from the stores, else the one ingredient a recipe lacks,
    `Procurement.MissingIngredient`, raw meat for cooked meat since stations sell no produce; otherwise meal packs by
    value for credits, meals eaten whole first, `RankMeals`); seeds for empty plots when a farmer is posted there (the
    crops in the order the farmers would plant them); then the wish list up to each stock. Engineers' parts aren't
    ordered.
  - **Remote orders:** from the nearest station, of an NPC faction not hostile to the player's, offering the item at
    or under cost after haggling (`Brokerage.BuysAt`; no visit needed). The amount fits the stock, the base's cargo,
    and the cap and the balance with the fee (`Procurement.OrderAmount`). The station's stock is held at once
    ("ordered"); after `DeliveryBaseSeconds` plus a minute per `DeliveryKmPerMinute` km (60 s and 50 km, no cap) the
    goods go into the base's cargo and the faction pays the goods plus the fee (`DeliveryFeePercent` 5% of the goods
    and `DeliveryFeePerKm` 1 SC a km) to the station's faction ("delivered"). What doesn't fit goes back to the
    stock; with no room at all it waits 10 minutes, then goes back ("no-room"); unpaid, it goes back ("no-funds").
    Orders on their way live in the plugin's memory: a restart loses the time, never credits.
  - **Ask:** the order is proposed ("deal-offer", with the price, fee and arrival) and the same item at most every
    10 minutes; a faction manager answers with `/hh deal yes|no`. "no-funds" is said at most every 10 minutes per
    item, "no-station" (nothing at a fair price; stations never sell radiation kits) once per item until a station
    has it.
  - **In person:** a posted broker whose post grid is docked to a station (the same logical group) trades there as an
    away team does, for the base's needs and its lists, without contracts (`BrokerWatch`), and orders nothing remotely.
  - **Overlap** (`Procurement.Orders`, `OrdersNow`): with no broker on duty in the faction (posted, buying not Off),
    the chef orders meals and raw meat, the quartermaster kit supplies and the farmer tier that plans (the
    Agronomist) seeds, with no haggling and double the fee. Their record's authority holds it: the crew screen's
    **Ordering** button (beside the Meal or Crop button) cycles their buying Off / Ask / Auto (`RosterView.Orderers`
    says who has it; `Rules.OrderProblem`); `/hh broker` doesn't reach them.

## Wages (mod and plugin; Phase 15, user decisions 2026-12-06 and 2026-12-07)

On by default, old worlds included; Settings `Wages` false turns wages, morale, promotion and the crew's own shopping
off (the ledger's trade amounts and the memorial stay). The rules are in `Core` (harness-checked); the mod's side is
`ServerCore.Wages`, the plugin's `Crew/PurseWatch`.
- **Pay** (`Core/Payroll`): hiring costs `HireFeePercent` (50) of the offer's price; each tier's `Wage` (-1: 1% of
  its price; Guard 150, Elite 1,000 SC a day) is paid from the faction's account (`IMyFaction.RequestChangeBalance`)
  at the start of each routine day (`Payroll.DayIndex`: the sun rotation from the world's start; the ledger keeps the
  last payday, state line "W"; a longer sun rotation since the save moves it back, so the next boundary pays, and
  brings refused raises' waits (`Promotion.RebaseRetry`) and the memorial's dates onto the new count; the scenario
  hook "newday" moves the clock itself). Owed wages are paid only on paydays, as far as funds allow: first, all of
  them, then the day's, longest-serving first; what the account can't cover is owed (record fields 53-54, `Balance`
  and `Owed`). The server logs "Payday for TAG: ...". Open hiring offers
  remember the fee rule they were posted under (`Offer.FeePercent`); the top-up withdraws and reposts those posted under
  another (offers from before wages).
- **Morale** (`Core/Morale`, record field 55, 60 for new and old crew): each day's end drifts it a tenth of the way
  back to 60, then +4 paid in full or -6 per day owed (at most -20), and for crew on a grid +2 with a bed of their own
  or -2 without. Events: a cooked meal (one a loaded recipe makes) +2, a ration 0, a drink or snack on a break +2 (two
  a day), hungry or starving -4 (once a day), a target down +3 (two a day), a crewmate's death -10 in the same squad
  or grid, -4 elsewhere, a raise +10, refused -8. The plugin says what was eaten ("meal": cooked, ration or treat).
  Moods: content at 70+, unhappy under 30; lines with `Mood="content"` or `"unhappy"` are used only in that mood, and
  twice as often as plain ones; a conversation part with mood lines is cast only to a speaker in that mood (the cast
  backtracks, so an earlier part gives way). Work speed: the chef's cooking, the farmer's growth and the broker's
  haggling move up to 10% either way (`Morale.WorkPercent`: 100 at 60, 110 at 100, 90 at 0; the tools' own speeds
  are the game's).
- **Quitting** (`Morale.Quitting`, fields 56-57): three days in a row ending under 25 and the crew member gives notice
  ("giving-notice"); still under 25 at the next, it quits ("quitting": the body goes, it leaves the faction, what is
  owed is forgotten); a better day takes the notice back ("staying"). Notice, staying and quitting always reach the
  faction as a notice too, not only on the radio. A faction's last member never quits.
- **Experience and promotion** (`Core/Promotion`, fields 58-60): +1 day for each day's end assigned to a grid, +0.1
  for notable work (fights won, repairs, cooking, harvests, trades and the like; at most +0.5 a day). Tier 2 needs
  10 days, tier 3 40 (`ExperienceDays`, -1: those defaults). From halfway there, crew whose next tier carries better
  gear (its tool, field tool or the weapons of its loadout, `Loadouts.Weapons`; suits come with the tier) buy it
  (`Assignment.Upgrade`; the record's `Gear` ticks it off). With experience and gear, at a day's end it asks: a deal
  prompt of its own kind (`DealPrompts.RaiseKind`, so a broker's trade and raise prompts stand side by side and a click
  answers only its own) and "raise-asked" to whoever answers its deals; `/hh deal yes|no` answers it when no deal
  the sender may answer waits (brokers in the squad with a deal open, else a base deal for a manager). Yes:
  the next tier, its wage, +10 morale, its suit from the next deployment ("promoted"). No: -8 and it asks again in 3
  days ("raise-refused"); unanswered within 2 minutes, it asks the next day.
- **Own money** (`Crew/PurseWatch`, assignment fields 62-65: `Wages`, `Balance`, `Upgrade`, `Settled`): every 30 s a
  crew member, at its post or out with a squad (a Mercenary is never posted), orders, from the nearest station of an
  NPC faction not hostile to it at or under cost, one thing at a time: what its kit lacks that its base's stores have
  none of, then its upgrade gear, then, when it isn't saving for gear and carries none, two drinks or snacks
  (`Morale.TreatSubtypes`: Clang Cola, Cosmic Coffee, Fruit Pastry) with at most a quarter of its balance. The fee is
  the non-broker one (double); the goods go into its own pack after the delivery delay, the station is paid on arrival
  and the mod takes the cost from its balance ("bought-own" "cost|item|name|crew id|receipt", found by crew id);
  undelivered goods go back unpaid. Kit meals it can eat whole at the food threshold come first. Receipts are
  numbered; the mod puts the last one it took off in the next assignment (`Settled`, not saved), and the crew member
  spends its published balance less the receipts still to come off (held until acknowledged), paying on delivery only
  what that covers. It has a treat on free time (Lounge) at most every 15 minutes. With wages on, base orderers no
  longer order crew kits.
- **Ledger** (`Core/Ledger`, state lines "L"; kept with wages off too): today's and yesterday's sums per faction:
  wages, hiring, orders (base deliveries), bought and sold (brokers' trades), contracts (deposits and rewards through
  a broker's account); the plugin reports its amounts as "ledger" events naming the faction (the crew member may be
  gone when it is read). Each morning a broker, else a quartermaster, else the longest-serving deployed crew member
  radios yesterday's summary ("ledger-summary"; nobody deployed: a notice).
  `/hh ledger` (`RequestKind.Ledger` 29, answered with a `TextPage`) and the crew screen's **Ledger** button show both
  days in the same Rich HUD window, or as chat lines without Rich HUD.
- **Memorial** (`Core/Memorial`, state lines "R", the newest 50 a faction): name, tier and role, day and grid of each
  crew member killed. A crewmate near the death says "crew-lost"; for 5 days three in ten single banter lines
  remember one of the recent dead ("remember"). The crew screen's **Memorial** button lists them.
- **Crew screen**: with wages on, the detail line shows morale, pay, balance, what is owed and experience against the
  next tier (`CrewScreenModel.WageLine`); Ledger and Memorial open a Rich HUD text window in pages of 15 lines
  (`TextWindow`), or print to chat without Rich HUD.
- **Scenarios:** `WagesPayday` (paid, owed, owed paid first, `/hh ledger`; the scenario hook's "newday" starts a day)
  and `CrewBuysOwnKit` (a medkit, then the upgrade welder, then coffee, into its pack, the station paid).

## Helmetless crew (mod and plugin; Phase 16, user decisions 2026-12-07)

Models whose definition sets `NeedsOxygen` (no helmet to close, such as `Astronaut_Nosuit`) can be chosen for crew.
Engine facts: `.claude/docs/helmetless-research.md`.
- **Breathing** (the game's `MyCharacterOxygenComponent`): such a body breathes a pressurized seat's air, else its
  airtight room's, else the place's (planets only), and never its suit tank. Damage starts at the definition's
  `PressureLevelForLowDamage` (0.5); in vacuum it dies in about 24 s. With oxygen on, `Need.Air` replaces Oxygen for
  it (`SurvivalRules`): low below Settings `Survival/AirPercent` (60), critical at the definition's damage level. Air
  is read live from `EnvironmentOxygenLevel` and never kept on the record. The air wanted for spawning, walks,
  refuges and recovery (`SurvivalRules.AirWanted`, the mod's and the plugin's alike) is `AirPercent`, or 5% above
  the model's damage level when that is higher (a low `AirPercent`, or a mod's definition).
- **Choosing a model:** never rolled (`RollLooks` keeps the helmet filter); the appearance pane takes it with a note,
  `Rules.AirNote` explains it after the change, and the squad button's hover warns (`CrewScreenModel.SquadAirNote`).
- **Spawning** (`ServerCore.Air`): `AirProblem` asks the plugin for the air at the spawn point's head height, or in
  the helm seat for a pilot (`AirRequest`/`AirReport`; the plugin's `AirAt` mirrors the game's breathing). Below
  the air wanted the crew member stays on standby and the faction is told once why. A tier whose bot definition fixes
  the model spawns that model, so a helmetless look saved on the record doesn't hold it back. A post without air is accepted with
  that warning (user: posts in vacuum are allowed; spawning waits for air).
- **Without the plugin** (`ServerCore.SpawnModel`): a helmetless model spawns in its tier's own sealed suit, logged,
  and keeps the chosen model on the record. So does it with an older plugin, which answers the handshake with the
  same protocol but not the air request (`PluginLink.AnswersAir`, a synchronous probe). A Reserve hire joining a
  squad at a kit without air stays in the squad on standby and comes out when there is air (`Redeploy`); the leader
  is told why and that standing it down frees the place for someone else (user, 2026-12-09). A deployed member
  joining from afar has left its post by then.
- **Short of air** (plugin `HiredHandsCrewActions.Air`, `Needs`): it radios "short-of-air" and goes alone, even from
  a squad (`GoesAlone`), to the nearest air: a free pressurized cockpit with air in it or O2 on its conveyors, a place
  whose air is at `AirPercent`, and a working, O2-fed cryo chamber last. In a seat it stays until the room around it
  has air again. With nowhere to go it seals its room ("sealing"): the open doors touching its leaking room within
  12 m, closed by a button whose action closes them or directly, tried again every 5 s. Low air ends any other care
  under way (resting for food, say) unless that care is breathing from its seat, and low air comes before every
  other need, critical ones too (`SurvivalRules.Worst`). Its pilot breathes only a pressurized seat's own oxygen, which
  a room's air never fills (only O2 on its conveyors, bottles on its grid below 20%, or a planet's air:
  `MyCockpit.UpdateBeforeSimulation100`), so care picks such a seat only by that (`SeatHasAir`), whatever the room
  has. Staying aboard for air, it still eats a meal or uses a kit it carries, without getting up.
- **Jobs in vacuum are skipped:** every walk (`HH_GotoUntilArrival`, which the care walk uses too) refuses a goal
  whose air is too thin, except the walk to air, logged once per goal; the goal's air is read again every 0.5 s or
  0.25 m. A deck walk (a vehicle's deck near a planet) keeps to cells with air (the goal's cells too, unless the
  goal is a pressurized seat), and fails rather than taking the
  game's unchecked walk when only airless cells block it. The game's own navmesh walks check only the goal, so a
  route through a vented corridor between two rooms with air is still walked. No recovery teleport (stuck, left
  behind, a stuck pilot into its helm) lands it without air: the spot, or the seat's own air for a seat; boarding
  and a left-behind fetch pick the nearest free seat with air, not just the nearest (`FreeSeat`'s filter). A job
  picker may keep choosing the same airless job, so that crew member idles rather than doing another.
- **Squads:** on airless ground a helmetless member stays aboard ("staying-aboard") until the leader's air is good
  and there is air where it would get up (the leader may sit in another pressurized cockpit out in vacuum). It keeps
  a pressurized seat it breathes from when the leader gets out (`BreathesFromSeat`), and stops staying aboard to
  fight.
- **Doors, all crew** (`Crew/DoorControls`, `Patches/DoorPatches`): the game's bots open every enabled door on their
  route (`MyPathSteering.OpenDoorsAlongPath`). A prefix on `MyDoorBase.ApplyOpenRequest` turns a crew member's
  request for a closed door that button panels drive into one press of a usable button within 6 m, on its side of
  the door (the door's passage axis). Buttons count when their action reaches the door directly, through a group, or
  through timers up to 3 deep (a timer's Stop and OnOff_Off aren't followed; a timer reached again by a shorter path
  is followed again). The map is kept 10 s, and a button whose slot was changed since isn't pressed. A button whose
  direct action on the door doesn't open it (OnOff_On, say) isn't pressed to open it; one that refuses the press (a
  disabled slot, a group the crew can't use) gives way to the next. The walk holds at the door
  (`WaitForClearPathCountdown`) while a cycle runs (a timer counting down, a vent changing pressure, a door moving,
  whoever started it) and never presses again meanwhile; the wait doesn't count as being stuck and
  starts no teleport cooldown (`MoveWatch.Paused`). After 60 s, or with no usable button in reach, the game opens
  the door itself; coming back to the door more than 3 s later is a new crossing. A button on the far side is used
  only when none on the near side is in reach: pressing it keeps the cycle, where opening the door directly would
  vent it.
  Doors no button drives, and other bots, are left to the game. Disabled doors are navmesh obstacles, so crew never
  route through them; airlocks run by programmable blocks are opaque to this and the door opens directly.
- **Radio:** `short-of-air`, `sealing` and `staying-aboard`, two lines each.
- **Scenarios:** `HelmetlessCrewKeepsToAir`, `HelmetlessSquadStaysAboard` (eating while aboard too),
  `HelmetlessCrewSealsRoom`, `HelmetlessCareGivesWayToAir` (a recharge in a seat ends when the room is breached),
  `HelmetlessCrewSkipsEmptySeat` (a pressurized seat with an empty tank in a room with air), `CrewCyclesButtonDoor`
  (`tools/scenarios/AirScenarios.cs`), and `CrewWearsSkins`'s helmetless hire posted in vacuum.

## Mod compatibility (mod and plugin; user decisions 2026-12-09)

Other mods' bots, items, blocks and survival rules work with the crew as the game's own do. Plan and research:
`.claude/docs/mod-compat-plan.md`. Each group's scenario loads the real Workshop mods in a pass of its own
(`Run-Scenarios.ps1`), and passes with a note when they are missing.

- **Other mods' bot definitions:** a tier whose `BotSubtype` names one spawns the model the mod rolled: the plugin
  answers `SpawnModel` and patches `MyAgentDefinition.GetBotModel`, so bands, helmets and looks are checked as for
  ours. A helmetless body short of air with nowhere to breathe and nothing to seal goes on standby
  (`no-air-standby`) and comes back like a Reserve waiting for air.
- **Items by what they do** (`Core/KitKinds`): an item's kit kind is its main benefit, but food stays food unless
  another benefit is 3 times its food (`Dominance`). Bottles go by the gas they hold, and the jetpack's fuel gas is
  read from the suit. Tools, ores and treats come from the loaded definitions (`ToolChoice`, `FieldRules`,
  Settings `<Treats>`).
- **Blocks by what they do:** a kitchen is a block named for one (plus Settings `<KitchenBlocks>`) or an assembler
  that makes meals. A bed is a cryo chamber or a cockpit with a lying pose. Irrigation is a gas generator that makes
  water.
- **Other crew mods** (`Core/OtherCrewRules`, plugin `OtherCrews`): Living Crews, Controllable Crew and AiEnabled
  bots, and any other bot that isn't ours, are crewmates when the game calls them allies:
  - the medic treats them and the quartermaster supplies them;
  - the routine greets them with a one-sided line per mod (`othercrew-*`), never as players (a player is neither an NPC
    identity nor a bot's, whose player id has a serial above 0);
  - an allied AiEnabled bot waves back through AiEnabled's API (`Perform`).
  - A spawn the game refuses (the shared bot limit, another faction's squad on the grid) tells the owner once why.
  - The hire contract hook is checked every minute and chained if another mod replaced it.
- **iSurvival** (3362875472, through its NEEDS channel only):
  - Crew stats follow the player's: `HH_Survival150/200` are rebuilt from `Default_Astronaut` after every mod loads.
  - While Settings `Survival/ModNeeds` is on (default), the plugin, which feeds them, lists every crew body every 5 s
    so iSurvival drains them as players.
  - New needs: Thirst (Water, 30%), Diet (the lowest food group, 30%) and Rest (Fatigue, 25%; sleep to 90%).
    - They drink and eat what they carry: the drink that fills most without going over, food for the lowest group,
      never into a full stomach.
    - Otherwise they fetch from the stores, and sleep in a bed iSurvival counts (a cryopod, or a block named bed or
      cryo).
  - Kits, quartermasters and brokers carry drinks and food by turns. Radio: `thirsty`, `tired`.
  - Crew buying their own kit (Wages) fill half of its meals with drinks and half with food. Food is bought for the
    lowest group first, then the next best. When the food half is full but nothing in it helps the lowest group, they
    buy one food that does, at most two beyond the half (user, 2026-12-10); with nothing for it on offer, they wait.
- **Water Mod** (2200451495, its API on channel 50271):
  - A head under water has no air: helmetless crew don't walk in, and spawns and teleports need air.
  - No walk goes deeper than 80% of its crushing pressure.
  - A helmetless crew member caught under water with no air in reach stands by.
- **Daily Needs Survival Kit** (1608841667): not supported (its needs are per Steam id, so every bot shares one). The
  mod logs it and tells admins once.

## Controls on Rich HUD (mod; user decisions 2026-12-06)

Chat commands and Ctrl+Alt keys still work; these controls are the easier way. They are drawn with DarkHelmet's Rich
HUD Framework: the client 1.3.0.0 (MIT) is copied unchanged into `Data/Scripts/HiredHands/RichHud/`, and Rich HUD
Master (Workshop 1965654081) is a required mod. Without it the controls don't start, and `SquadInput`, `Keys.txt` and
chat work as before. The choices sit in `Core` (harness-checked); the game side (`Game/Client/Hud/`) only draws and
sends requests the server already checks.

- **Keys** (`HudControls`): a Rich HUD bind group, changed in Rich HUD's settings (F2, or `/hh keys`, which opens
  the page). Defaults: the wheel on mouse button 5, the orders on Ctrl+Alt+F/H/A/R/M/G/E/B. The first time, the
  defaults come from `Keys.txt` if the player had one, then that file is deleted; the binds live in `Binds.xml` in
  the mod's local storage. While Rich HUD runs, `SquadInput` reads no keys.
- **Command wheel** (`Core/WheelMenu`, `CommandWheel`): held on its key, ten slices (the eight orders, Disembark,
  Stand down), picked by the way the mouse moves (Rich HUD's gesture input; the cursor is on, so the view stays
  where the attack or mine order aims), given on release.
- **Quick menu** (`Core/QuickMenu`, `QuickMenuBox`): Use (the game's control, F by default) on a character in the
  middle of the view within 6 m sends `RequestKind.Interact`. A living character has no use action in vanilla
  (`MyCharacter.IMyUseObject.SupportedActions` is None unless dead), so nothing else happens. The server answers
  only for its faction's crew within reach (`ServerCore.Controls`), with a `CrewContact`: a squad member offers
  Follow me, Wait here and Stand down; other crew Take into my squad when `Rules.JoinSquadProblem` allows; all open
  the crew screen at their post. Escape, a pick or walking 6 m away closes it.
- **Deal prompts** (`Core/DealPrompts`, `DealPanel`): on a `deal-offer` the server sends the proposal to the squad's
  leader, or for crew at a base to the faction members who manage crew, and withdraws it when the deal closes
  (declined, bought, sold, arranged, contract taken, ordered). The prompts sit at the screen's right edge with Yes
  and No, the time left (2 minutes) and "Press Enter, then click": Rich HUD's cursor shows only when a mod asks, so
  the mod asks while chat is open and a prompt waits. Each proposal is numbered by the plugin ("deal-offer" detail
  "number|text", `Brokerage.ProposalDetail`); a click answers that crew member's deal alone, and only while that
  proposal is the one open (`DealAnswer` with `CrewId` and `Proposal`; else "That deal has closed."). `/hh deal` still
  answers the squad's or the oldest base deal; the plugin ignores an answer naming another proposal. A close names
  the proposal too, so a late close never takes a newer prompt.
- **Item window** (`Core/ItemListModel`, `ItemWindow`): the crew screen's **Lists...** button on a broker (shown
  only with Rich HUD) opens a window with the wish list and the sell list, a search over every public item
  (display name or subtype, any case), at most 12 rows, and per row the stock with − and + (steps of 1, 10, 100,
  1,000) and Add or Remove. A new wish starts at 10, a new sale at 0. Each change is sent as the chat command, naming
  the item by subtype and type ("want SteelPlate Component keep 500") so exactly one item matches.
- **Lint:** the vendored folder is marked `generated_code` in `.editorconfig`, so the style and quality analyzers
  skip it; the whitelist (MDK01) still checks it.

## States (`Core/Reconciler.cs` is the table)

| State | Faction member | Body | Assignment |
|---|---|---|---|
| Reserve | bodiless placeholder | none | none |
| Deployed | the bot's own identity | live bot in the grid's squad | grid + post (+ bed, watch) |
| Standby | bodiless placeholder | none (despawned) | kept; redeploys when any player is near |

The server reconciles every record every 2 s and right after a death or a close. Decisions:

- **FactionGone:** the faction no longer exists.
- **Died:** the bot was killed.
- **KickedByFaction:** someone kicked the crew member on the faction screen, which counts as dismissal.
- **CreatePlaceholder:** the record has no faction member yet.
- **BodyLostToStandby / BodyLostToReserve:** the body vanished without dying.
- **RecallBody:** a recall was requested.
- **PostGone:** the post block or its grid is gone or no longer the faction's.
- **BedGone:** the bed is gone or no longer the faction's.
- **Redeploy:** a player of any faction came near a crew member on standby; for a squad member on standby, its leader
  is present and there is a kit near them.
- **SquadWait / SquadResume:** a squad or escort member's leader (or VIP) went away (logged off, dead, over 1 km) or
  came back.
- **SquadStandDown:** the leader (or VIP) left the faction.

A deployed squad or escort member skips the post and bed checks; one whose body the game removed stands by for its
leader. Escort leadership (takeover, refill, the split) is the server's `EscortPass`, after each reconcile pass.

A 3 s grace period after each change hides membership updates that are still on their way.

## Storage and network

- **World storage** (`<save>/Storage/<script assembly scope name>/`):
  - `Settings.xml`: `Core/Settings` through the game's XML serializer, rewritten with every element at load unless
    it fails to parse. The folder follows the checkpoint's session name (`MySession.Load` sets `WorldSavePath` from
    it), not necessarily the save folder's name;
  - `Roster.txt`: records (with role, tier, watch, post, bed and squad fields) and open offers (with role and tier),
    as `Core/TextCodec` lines; fields are only ever appended, so older lines still read.
- **Network:** one channel, 28761, carrying `Core/MessageCodec` text.
  - Clients send requests: RosterQuery, Assign, Recall, Dismiss, SetAppearance, AssignBed, ClearBed, SetWatch,
    PostsQuery, JoinSquad, StandDown, SquadOrder (with the order and target), SquadStatus, Escort, StandDownEscort,
    Fly, StopFlight, Disembark, EscortVehicle, SetOre (and the weld-order and supply requests).
  - The server answers with a `RosterView` (with the block's kind, titles and block names) and notices, and sends
    the posts lines to a faction's members. It also sends radio lines as `ChatLine`s, only to the
    members who hear them.
  - Every request is re-validated on the server with `Core/Rules`.

## Verification

The user does all in-game testing. These gates run instead:

1. `tools/preflight/Compile-ModScripts.ps1`: compiles against the real Bin64.
2. `tools/mdk2`: the game's mod whitelist (MDK01), built from the installed game, plus lint.
3. `tools/harness`: compiles the `Core` sources unchanged and checks codecs, settings, rules, every reconciler decision,
   the crew screen's layout, input and draw list, antenna reach (suit radio, relays, laser links, beacons, pilots)
   and merged radio lines, the plugin protocol and handshake, roles and tiers (settings, offer picking, caps, records,
   assignments), the radio line sets and conversations, the mod's own file included, and posts, beds, watches,
   spawn points, the banter clock, casting and the scenario hook, and squads (join and order rules, waiting, the
   reconciler's squad branch, chat words and the wire format, order keys, the squad button), and escorts (who leads
   and how many, the split, recruiting order, takeover and leaderless members, the reconciler, the wire, the escort
   button), and pilots (drivers, speeds, order rules, the vehicle's goal, rings and the zigzag, the rover controls, the
   stuck watch, flight records and the wire, chat words, the pilot panel, the deck walk's cell route) (2026-11-27:
   1261 checks), and field jobs (jobs by role, areas, ores, scout reports and markers, salvage standing, orders and
   chat words, miner posts and tiers, the wire, the Ore button, `/hh mine` aimed at a post's grid) (2026-11-28: 1392
   checks), and survival (which needs exist, thresholds and levels, the order of care, meal choice, the kit, role
   duties, the suits with and without needs, `Looks.ForSpawn`, the levels' wire and record fields, the survival radio
   lines, falling back, starving) (2026-12-03: 1517 checks), and the chef (posts, tiers, settings, duties, the menu
   and the Head Chef's plan, the stock, meal names and `/hh cook`, the wire, the Meal button) (2026-12-03: 1607
   checks), and the farmer (posts, tiers, crops, seeds, plots, bonuses, crop names and `/hh plant`, the wire, the Crop
   button, hunting and gathering: loadouts, multiples, areas, `/hh forage` and its key, jobs by role, refusals)
   (2026-12-05: 1709 checks; 2026-12-06: 1714 with waiting for a plant to heal), and the broker (authority and its
   text, `/hh broker`, lists and item names, haggling, deals and tips, amounts, contract categories and holders,
   tiers, the record and wire fields, `/hh deal`) (2026-12-06: 1832 checks), and home ordering (who orders what, fees,
   delays, amounts, wish stocks, meal ranking, the missing ingredient, the radio texts, the Ordering button, the
   contract holding limit) (2026-12-06: 1875 checks), and the controls on Rich HUD (the wheel's slices, the quick
   menu by state and its requests, deal prompts replacing and lapsing, item list commands that parse back to one
   item, search and steps, the new messages, the broker's Lists button) (2026-12-06: 1924 checks), and wages (pay and
   the hire fee, paydays and what is owed, morale by day and event, quitting, experience and gear, the ledger and its
   summary, the memorial, mood lines, the record, assignment and view fields, the screen's wage line)
   (2026-12-07: 2034 checks), and helmetless crew (when Air applies, its threshold, levels and care step, going alone,
   the live reading, the assignment's AirPercent field, the air request and report, the model notes, the air wanted
   by damage level) (2026-12-09: 2103 checks), and mod compatibility (spawn models, kit kinds and tool tiers by
   definition, common and bulk ores, treats, kitchens and beds, other crews and refusals, the NEEDS list, iSurvival's
   needs, drinks, diet meals and beds, the Water Mod's depth, buying food by group) (2026-12-10: 2217 checks).
4. SE Offline `bot-model Mercenary Data/Bots_HiredHands.sbc Default_Astronaut NPC_Astronaut_Female --mod .`
   (2026-11-21: all ok).
5. The plugin build (Pulsar and Magnetar, net48 and net10.0) and SE Offline `bt-check HiredHandsCrew --plugin ...`
   (2026-11-26: registered, 177 actions, `CombatBehavior` and the scenario tree compatible; 2026-11-27: 178 actions,
   `HHCrew` with `HH_MayChase` compatible; with escorts, 184 actions, 67 the plugin's, `HHCrew` (116) compatible; with pilots, 187 actions, 70 the plugin's,
   `HHCrew` (118) compatible; 2026-11-28 with field jobs, 210 actions, 93 the plugin's, `HHCrew` (141) compatible).
6. SE Offline-Server scenarios (`tools/scenarios/Run-Scenarios.ps1`): the real dedicated server under Magnetar, with
   this mod, the net48 server plugin and the scenario-only `HHScenarioTestMod`. 2026-11-21, all pass:
   - the plugin registers `HiredHandsCrew` with the server's own bot factory, once;
   - the mod logs "Server plugin found ... protocol 1", and the plugin answers a fresh Hello;
   - the Mercenary bot spawns through `SpawnBot` and is alive, bot-driven, 600 frames later;
   - a `HiredHandsCrew` bot runs `HH_` actions: it reports `no-assignment`, then `role-engineer` once after an
     Engineer assignment arrives over the protocol.

   2026-11-22, on a test station built in code (floor, battery, gravity generator, button panel, bed):
   - on Duty a bot walks to its post (about 7 s), on Sleep to its bed and lies down, and back on Duty gets up and
     returns, never moving more than 1 m between 5-frame samples and never teleported;
   - a bot walled into one cell is moved next to its post after 22 s, once, then walks the last step;
   - a bot whose station jumps 500 m is fetched next to its post within half a second, once.

   2026-11-26, all scenarios now in survival (10 pass):
   - an Engineer with a welder and 20 steel plates repairs a floor block shot down to 30 % (7.5 s), using 17 of its
     own plates, reports `repaired` and walks back to its post, never teleported;
   - an Engineer with a welder and no plates reports `out-of-parts` "SteelPlate x20"; the block stays damaged;
   - the game's distant-bot pass on the empty test server keeps crew with `KeepCrewWhenNobodyOnline` and still
     removes other bots; with the default it removes crew too. Both removal patches apply.
   Scenario bots are removed with `MyAIComponent.RemoveBot`, and station scenarios switch the toggle on: the test
   server has no players, so the 2-minute pass removed a later scenario's bot.

   2026-11-26, the station also has a small cargo container and a basic assembler (14 pass):
   - an Engineer with only a welder walks to the cargo, takes exactly the 17 plates the block needs and repairs it;
   - with nothing in store it walks to the assembler, queues the 20 missing plates there once, then reports
     `out-of-parts`; with the assembler off it reports `out-of-parts` and queues nothing;
   - pre-standby, a crew member walks 10 picked-up plates to the cargo and keeps its whole kit, then returns to its
     post; caught by the removal pass first, its 5 plates are moved into the cargo, and none of its kit.
   - (16 pass) an engineer that can't supply the floor queues its plates, repairs the button panel from the cargo
     instead (with its faction's research), reports "waiting-for-materials: Iron Ingot x140" once after 30 s, and
     repairs the floor 5.3 s after plates appear; in a faction without research it reports the panel
     "not-researched" once and leaves it alone.
   - (18 pass) six floor blocks shot down to a tenth: with room for 55 plates, the engineer welds them in three
     trips of 44 plates (two blocks each) from the cargo, never short of room; two engineers weld two damaged
     blocks, one each, and with a single damaged block left both weld it.
   - (20 pass) a projector projects the station's own blueprint with a floor block and a button panel gone.
     Unordered, the engineer mentions it once and builds nothing; ordered, it places each with its welder ("placed"
     twice), never has two unfinished, and rebuilds both from the cargo in about 35 s. The bot is then owner and
     author, as for any welder, and the ownership pass gives the panel to the station's owner, shared with the
     faction, with both blocks' `BuiltBy`. With a ship welder over the hole the projection is never mentioned, and
     ordered anyway it is built.
   - (24 pass) quartermasters:
     - an empty Gatling turret with its conveyor off is filled to its 50 % target (12 boxes), and the cargo loses
       exactly those;
     - a Supply Officer leaves a reactor and an O2/H2 generator with their conveyors on alone for 10 s, then takes
       15 uranium (60 minutes of the small reactor at full power) and 3,187 kg of ice in one trip, reactor first;
     - with no ammo anywhere it queues 12 boxes at the large assembler, nothing at the basic one, and reports
       "out-of-supplies" once;
     - a guard down to one (loaded) magazine is brought 5 from within 2 m; with 3 it needs nothing, and a supply
       request tops it up to 5.
   - (26 pass) a medic with two medkits walks to a guard shot down to 30 % and treats it from within 2 m with one;
     the guard reaches 55 %, above the threshold, and gets no second. Hurt itself, the medic treats itself with its
     last; with the guard hurt again it takes its tier's two from the cargo and treats it. A guard at 30 % with no
     medic walks to the survival kit, heals to full ("healed", about 25 s) and returns to its post, on foot.
   - (31 pass, twice in a row) squads, with a bot standing in for the leader:
     - two Mercenaries walk into their wedge slots behind the leader, one to each side, 4.7 m away; when the leader
       moves 7.5 m on they follow on foot into the new slots; ordered to regroup, they report it;
     - a member holds its point while the leader walks off, and put 15 m away walks back;
     - ordered to attack a hostile character, a following member shoots it down with a rifle, reports "target-down"
       and goes back to its slot;
     - with the leader in a cockpit seat, two members take the passenger seat and the bed, one each, never the
       cockpit; when the leader gets up, so do they, and fall in behind;
     - the leader's ship jumps 500 m with the member on the station: it is put into the ship's passenger seat, once.
   - (34 pass) the routine, with a kitchen and two couches: at lunch two crew share one mess couch: one eats seated
     by the kitchen, the other stands at the kitchen (2.3 m away); neither takes the bed. In free time a member
     passes the nearer mess couch for the lounge couch, greets a faction player who stands 3.5 m away once and not
     again 10 s later, and back at its post plays idle emotes. Without a bed it walks to its post and lies down
     there, with the pose found.
   - (35 pass) radio lines: the server reads RadioLines.xml from this mod (19 sets, 259 lines) and from the scenario
     test mod, and logs the test file's bad line with the mod's name.
   - (37 pass) the mod's bot data, by the hook: a hired Guard is HH_Crew on HHCrew, in one of its models (100) with
     the MR-20, and walks from the survival kit to its post by itself; a Warden's owner can't dress it in a 100-health
     model, and it spawns as HH_CrewHeavy in a 200-health suit with the MR-30E; an Engineer at a battery carries
     its welder after its pistol; a Medic carries two medkits. The whole suite now runs on the mod's HH_Crew and HHCrew
     (the scenario test mod's bot and tree are gone).
   - (38 pass) crew looks, with the three Workshop mods loaded (Run-Scenarios passes them): a hired Guard wears one
     of its tier's models and the Policeman skin; a Male Astronaut 1 guard wears it through the added component, and
     its saved state carries the component and skin list, whose type and `Default` definition the rebuild needs; a
     Warden in the Combat Engineer suit has 200 health and no skin component, silently; a hire given a helmetless
     model is told what it means, and posted at the airless cargo it takes the post but stays on standby.
   - (36 pass) posts through the mod's server, by the scenario hook: a hired guard is posted at a button panel and
     first appears at the survival kit; the plugin is told its post, grid, bed and Duty, and the new watch's activity;
     a deployed guard isn't posted twice; an engineer is refused the panel; with the kit off a second guard appears
     beside its cargo post and goes back to reserve when the container is torn down; the first guard's death makes
     the plugin forget it and frees the panel; the second guard's body removed, it stands by, and goes back to reserve
     when the panel goes too. (The mod's bots run the plugin's trees only from Phase 6.)
    - (43 pass) squads: a Mercenary taken from reserve appears at the survival kit near its leader (the station bot
     standing in), following, its work grid the station; status, Hold and the friend check are answered; with the
     leader 1.5 km away it holds where it stands (no left-behind teleport) and follows again when the leader is back;
     stood down without a post it goes to reserve. A posted guard taken in walks over with its body and, stood down,
     is told its post again. A Medic told to attack a neutral bystander keeps following and leaves it alone; an
     away-team engineer repairs a block by its leader and falls in again; an away-team medic treats its leader with
     its own medkit without a grid.
   - (47 pass) escorts: a perimeter member walks out to the ring around the VIP and on around it; a raider of a faction
     at war appearing 10 m from the VIP is called ("escort-contact") and shot down; the close guard stands beside the
     VIP and moves with it, on foot; a squad medic treats a hurt crew member of an allied (Friends) faction. Through
     the mod: a Sergeant leads the VIP's escort and recruits a second Sergeant and a Mercenary, all three come out,
     the plugin is told whom they escort and the split, `/hh squad` shows the escort; killed, the leader is replaced
     by the second Sergeant, the plugin is told, and `/hh standdown escort` sends the escort back.
     `EngineerLeavesPrintersAlone` failed in two of three full runs: the plugin had counted the bot's kit when the
     stand-in's idle assignment arrived, before the scenario handed it its welder, so the parts run put the welder
     down as junk. Hand tools and weapons are now never surplus (`Surplus()`), and it passes.
   - (54 pass, about 14 minutes) pilots, in Workshop vehicles (user: small and large grid, never home-made builds;
     `WorkshopVehicle` spawns them from Steam's Workshop folder):
     - **Remote Control:** a Navigator posted at the SHR-G370's cockpit walks to it from the medical room and flies
       the ship 400 m by Remote Control, to within 21 m.
     - **Standby in flight:** on the LIM Vyne Mk3, the pilot switches the saved-off AI blocks on, and they fly it.
       Despawned in mid-flight, the pilot goes to standby; the flight goes on and arrives within 19 m, and the
       arrival line comes from the helm.
     - **Squad pilot:** it takes the G370's helm when the leader sits in a passenger seat, and flies the leader to
       `/hh fly`'s point. It stays seated when the leader gets out (unhurt, through the game's exit search), and
       gets out on `/hh disembark`.
     - **Escort vehicle:** the G370 covers a VIP who stays put from 122 m (half its 200 m ring), and patrols out to
       201 m while the VIP moves.
     - **On a moon spawned in code** (a flat spot found first), each pilot walks out of the vehicle's kit across its
       deck or comes from the ground, sits, and gets to a point about 155 m ahead and 40 m aside:
       - the Large Grid Starting Rover (large, 4 wheels), to within 5 m at up to 12.5 m/s (ordered 12);
       - Sharlie (small, 6 wheels), to within 6 m at 13.2 m/s;
       - the Vargr Strike Fighter (small), by Remote Control to a point 30 m up, within 20 m at 20.2 m/s
         (ordered 20).
   - (56 pass, about 17 minutes; 2026-11-28) field jobs on moons spawned in code:
     - **Posted miner:** a Prospector posted at the Large Grid Starting Rover's refinery, set to iron, digs a ramp
       down to iron painted 2-4 m into the moon with its basic hand drill, picks the pieces up, and hauls 0.9-1.7 t
       into a rover connector ("hauled").
     - **Squad on the moon:** Salvage is refused for the leader's own rover and a neutral faction's grid; Explore
       marks the iron and an unowned Workshop wreck for the leader; the engineer grinds blocks off the wreck; the
       Driller digs iron where the leader aims; the guard stays by the work.
     A first full run caught the field branch standing up every seated bot (meals, lounges, boarding); it now starts
     with `HH_IsFieldJob Any`.
   - (61 pass; 2026-12-03) survival: a hungry guard eats the Lasagna over the Steak Dinner; a hurt one eats a Chili
     and keeps its medkit; low energy recharges at a survival kit, and, with no kit, in a passenger seat; the suit
     breathes from its tank in vacuum and a bottle refills it. The posted miner's ore is also set by `/hh mine nickel`
     aimed at the rover. One run failed `SquadFieldJobsOnMoon` in setup (the moon's rock at its one paint spot didn't
     take iron), so it now tries four spots, as the posted miner does.
   - (63 pass; 2026-12-03) falling back and starving:
     - **Falling back:** a Mercenary attacking an unarmed raider, wounded to 35% with no medkit, falls back 17 m to
       the survival kit. It hits the raider 12-38 times on the way and heals to 99%.
     - **Starving:** a guard at 10% food with nothing to eat lies in its bed, where food holds at 9.57%. It gets up
       when a Chili reaches the cargo, fetches it and eats.
     - **Fixes found by the scenarios:**
       - the walk's destination takes the game's target slot, so the plugin keeps the enemy itself;
       - a rifle at its burst limit must end the burst and begin again, as the game's `ShootTarget` does;
       - a 3-degree aim on the move held fire for a whole walk in one run of six, so it is now 6 degrees.
   - (2026-12-03) the chef, with a Grain and a Fruit in the cargo and one meal per crew member:
     - **At a kitchen:** a Head Chef posted at the button panel takes both from the cargo, cooks a Fruit Bar at a
       full Kitchen block (no terminal), stores it in the cargo, and then rests with the stock full.
     - **At a Food Processor:** a Cook posted there queues one Fruit Bar and nothing more, leaving the ingredients
       to the processor.
     - **Handing out:** with no quartermaster and no stock to keep, a Cook fetches a hungry guard's kit of two Chilis
       from the cargo and hands them over; the guard eats. This found that a crew member's job was offered only
       what the stores held, so it was dropped once the supplier had taken the last of it (the quartermaster's too):
       a person's job now also counts what the supplier carries (`Offered`).
   - (2026-12-05) the farmer:
     - **Harvest and replant:** a Farmer posted at a plot with a grown Grain plant, two Grain seeds in the cargo and
       a half-full algae farm harvests the Grain with its +1, empties the algae farm, stores both in the cargo and
       replants the plot with one seed fetched from the cargo, on foot and without complaint.
     - **Agronomist:** a watered Grain plant it tends grows 1.47 times the untended pace over 600 frames; with an
       empty plot, no seeds and four Grain in the cargo it queues one Grain seed at a Food Processor and then waits
       for it. This found that it said "no-seeds" with seeds already queued. The test station is in open space, whose
       cold kills a plant in seconds, so the scenario keeps the plant's health up.
     - **Hunting** (on a moon, with the rover): a Farmer in the leader's squad takes `/hh forage` aimed at a wolf
       25 m off (told x2 within 100 m), kills it with her pistol, loots it ("hunted": wolf) and has 8 raw meat from
       the wolf's 4.
   - (2026-12-06) the broker: the test station made a trader faction's `MyFactionStation` in code (Medkit and Steel
     Plate offers at 0.9x cost, a Gold order at 1.05x). A Broker in the leader's squad with buying on Auto and selling
     on Ask radios the three deals, buys the two Medkits the squad's kits lack and Steel Plates for its wish list
     within the cap at its 10% haggled price (the faction's balance falls by exactly that), proposes selling Gold above
     its reserve, and sells as much as one deal's cap allows when told yes.
   - (2026-12-06) home ordering and contracts: a Broker posted on the test station with a trader faction's station
     50 km away (a `MyFactionStation` without a grid) orders the 30 Steel Plates its wish list keeps; the station's
     stock drops at once and nothing is paid; after the delay they are in the cargo and the faction has paid the
     haggled price and the fee exactly, and it orders no more. On Ask it proposes 5 Medkits and orders and receives
     them after a yes (`BrokerOrdersForBase`). A squad's Broker carrying 25 Gold takes an acquisition of 20 added at
     the station in its own name, raises the reward by 20% and hands the gold in from its pack; the faction ends up
     with exactly the raised reward (`BrokerFillsAcquisition`). This found that a bot's identity has no bank account
     (the accept failed silently) and the game's million-credit achievement check throwing mid-payout.
   - (2026-12-08) helmetless crew, on the test station in vacuum with an airtight two-cell room (an air vent on the
     grid, or the game computes no rooms): a guard without a helmet posted out in vacuum never walks there; when its
     room is breached it radios "short-of-air" and walks to the pressurized cockpit in vacuum rather than the plain
     seat in the breached room, and sits unharmed (`HelmetlessCrewKeepsToAir`). A squad member stays aboard in the
     room's seat while its leader stands on the airless floor and gets up when the leader comes in
     (`HelmetlessSquadStaysAboard`). With its door left open and nowhere to go it radios "sealing" and shuts the door,
     and the room is airtight again (`HelmetlessCrewSealsRoom`). A helmeted guard leaving through a door that a button
     drives through a 3 s timer presses the button once, waits for the timer and walks out, never teleported
     (`CrewCyclesButtonDoor`). This found that the game computes rooms only with a vent on the grid, and that a room's
     `Blocks` list is empty outside `GetRooms` (the plugin reads its cells instead).
   - (2026-12-09) helmetless review fixes: a guard recharging in the room's seat stays while the room has air and gets
     up for the pressurized cockpit when the room is breached (`HelmetlessCareGivesWayToAir`); a squad member staying
     aboard eats a meal it carries without getting up (`HelmetlessSquadStaysAboard`); a pressurized seat with an empty
     tank in a room full of air is never chosen for a recharge (`HelmetlessCrewSkipsEmptySeat`). This found that the
     old choice picked that seat again and again, each time refusing the walk to it, because a room's air never fills
     a seat's tank in space.
   - (2026-12-10) mod compatibility, each with real Workshop mods in a pass of its own: a tier naming Living Crews'
     definition wears the rolled model (`OutsideDefinitionWearsPick`); a helmetless guard in a breached room with
     nowhere to breathe stands by (`HelmetlessCrewStandsByWithoutAir`); Aloe's tablets are a radiation kit
     (`CrewUseModdedKits`); a chef cooks at DLC Food Block Expansion's Macrowave (`ChefUsesConvertedKitchen`); a medic
     treats a friendly NPC faction's bot, in the bed it lay down in, and crew greet it as another crew's bot
     (`OtherCrewsAreCrewmates`); under iSurvival crew are listed on its NEEDS channel, eat for their lowest group, say
     "thirsty" and sleep when tired (`CrewLiveUnderISurvival`); with the Water Mod's sea a head under water has no
     air, and a helmetless guard put there says so and stands by (`HelmetlessCrewKeepsOutOfWater`). This found that
     the game's `IsBot` is false for `SpawnBot` bots, that NPC relations go by each person's reputation, that
     `GetPhysicalItemDefinition` returns another item for a missing id, and that AiEnabled spawns nothing without
     players. The full suite then passed (87 in the main pass, every compat pass), after `DutyWatch` stopped picking
     a watch about to go to its meal (posted scenarios had failed now and then, depending on the run's clock).
  Scenario notes: faction tags must be unique across the whole run (one world); `Walk` starts sampling afresh after a scenario wait (the "1.6 m jumps" were waits between walks);
   bots that stand in for players get an idle assignment, or the 2-minute removal pass takes them; the spawn kit is
   random, so the attack scenario hands its member a rifle (a pistol took too long).

**Untested in game.** A player in game is the first to see these:

- mod compatibility (2026-12-09), none of which a current Workshop mod lets a scenario show: another mod's bot
  definition that rolls a helmetless model; AiEnabled's own bots (it spawns none on a server without players), its
  wave-back, and recognising them by its API; Living Crews residents and Controllable Crew bots as patients and in
  greetings; a cockpit-type bed with a lying pose; modded medkits, powerkits and bottles of another gas; the hire hook
  chained after another mod replaces it; spawns refused for the bot limit or another faction's squad;
- iSurvival with real players and over days: drinking (iSurvival adds no drink, and no current mod adds one with a
  Water effect), its drain on crew at rate 1, thirst and starving damage, brokers and
  quartermasters carrying drinks, and a stomach filling up; Water Mod with walks along real shores, swimming,
  helmeted crew in shallow water, the crushing depth on real planets, and spawn points by the water.
- offer titles and descriptions with roles and tiers in the Contracts screen, and the role refusals at accept time;
- the role radio lines from real crew (the scenarios send their own assignments, so no roster member reports), the
  speaker's gender from a modded character's definition, and the listener's gender from a real player;
- line sets shipped by a Workshop mod (the scenario reads one from a local test mod);
- the Crew button on every kind of block and the "Crew: Name (post)" info line on clients; the stand spot on real
  ships, small grids, in zero gravity and on planets; appearing at a bed on redeploy, and redeploying at all (both
  need a player nearby, and the test server has none); medical rooms (the scenario uses a survival kit);
- banter clusters and conversations heard by real players, and their pacing;
- crew fighting as the vanilla combat tree has them do while posted, at work or asleep (no scenario starts a fight
  with posted crew); the armoured suits' look, and the `_Vanilla` fallback on a server without the plugin;
- how the skins look on the NPC suits, the variety faces and the armoured suits; that clients and a reloaded world
  show an added component's skin (only its saved state is checked); female radio lines for the variety faces;

- squads with a real player: the order keys and `Keys.txt`, chat commands from a client, the attack raycast from
  first and third person and from a seat, waiting when the player logs off, joining at a medical room, and support
  roles in a real fight (`HH_MayChase` is checked by `bt-check` and the generator, not in a firefight);
- escorts with a real player: the perimeter on real ships, small grids, in space and on planets (the scenarios walk
  it on the test station's floor), the leader's gestures as seen, the threat watch in a real fight with several foes
  and turrets, the close guard holding beside a player who runs, and an escort and the player's own squad together;
- survival (Phase 11) with real players nearby (the game's own hazard pass then runs too, for players only); weather,
  block and solar radiation and shelter in a real sun; temperature drain on real planets; other mods' suits and
  foods; refill stations and medical rooms with gas on the conveyors (the scenarios use a survival kit and a bottle);
  O2/H2 from a conveyored cockpit or cryopod, beds as refills (the scenario recharges energy in a passenger seat), and
  pressurized cockpits as shelter; squads sheltering alone; the quartermaster and medic
  supplying crew; the kit top-up; levels carried through standby (the test server has no player to redeploy for);
  survival without the plugin (`ServerCore.Care`: meals and kits on the spot, the kit packed at spawn, levels on the
  record; the scenarios always run with the plugin); reduced stats on respawn in the crew suits; More Engineers'
  extra stats on `HH_Suit`; falling back from an armed enemy or turret fire, by jetpack, and from a fight on foot
  away from a grid (the scenario's raider is unarmed and the walk crosses a station deck); a quartermaster handing
  food to a crew member resting in bed (the scenario's food comes through the stores);
- the chef (Phase 12) in a real game: a Food Processor actually cooking what a chef queued (the scenario's
  processor has no conveyor to the cargo), the inset kitchen and the small kitchen blocks as posts, mods' recipes,
  two chefs sharing a kitchen, cooking while the routine's meals run, and the Head Chef's plan against vanilla's
  full menu;
- the farmer (Phase 13) in a real game: irrigation and plots in an airtight room, several farmers sharing a group's
  plots, the balanced crop choice over a whole menu, a Food Processor actually making the seeds it queued, mods'
  seeds and plots, the growth boost across save and reload, and waiting for a hurt plant to heal (the test station's
  cold stops healing, so the scenario only covers harvesting a plant that isn't healing); picking wild bushes (no scenario has an Earth-like
  planet; in a local game they exist only near the player's camera), spiders, hunting with a rifle, and farmers
  gathering while they scout;
- the broker (Phase 14) in a real game: generated stations and their economy ticks, a vehicle docked to the station
  (the scenarios trade through the broker's pack), contracts other than an acquisition from the pack (taken in the
  leader's name, the raised reward shown in the game's screens, a delivery handed in at another station, an
  acquisition from the vehicle, a mod's acquisition pushed through a contract block's conveyors), comparing stations,
  the Arbitrageur's arranged deals, `/hh broker`, `/hh want`, `/hh sell` and `/hh deal` from a client (a faction
  manager's answer for a base among them), and the Trading and Ordering buttons;
- home ordering in a real game: kit, meal and seed needs (the scenario orders the wish list), the chef's raw meat,
  ordering by the chef, quartermaster or Agronomist without a broker, a posted broker trading in person at a docked
  base, hostile stations left out, and a quartermaster treating when no medic is free;
- the controls on Rich HUD (all of them are drawn, and the test server has no HUD): the wheel's look and gesture
  feel, mouse button 5 and other binds, the `Keys.txt` carry-over, `/hh keys` opening Rich HUD's page, Use on crew
  (the ray, the menu's place, closing it), the deal prompts and the cursor while chat is open, the item window
  (search typing, steppers, the server's replies on every click), and Rich HUD Master's recent Workshop comments
  (Steam rate-limited the check on 2026-12-06 and again on 2026-12-07);
- wages in a real game: paydays from a real faction account over real days, the morning summary heard on the radio,
  morale from real meals, beds, fights and deaths, notice and quitting, the raise prompt and its answer, promotion's
  new suit at the next deployment, crew buying kits, gear and drinks from real stations (stations may not stock hand
  tools or weapons), drinks on breaks, the memorial and ledger windows, the wage line's fit on the crew screen, and
  the balance of pay against prices (needs play to tune);
- helmetless crew in a real game: rooms on ships and bases with real airlocks (several doors, vents and timers,
  hangar door groups, buttons on both sides, sensors), airlocks run by programmable blocks or other mods, crew
  walking up to an airlock door from beyond 6 m of its buttons, planets' air at altitude, cryo chambers and cockpits
  fed by real conveyors, the spawn notice and the crew screen's notes on clients, squads aboard a moving ship, a
  helmetless pilot at a pressurized helm, and the `_Vanilla` fallback's sealed suit on a server without the plugin;
- contracts appearing at stations;
- placeholder adoption timing;
- kicks on a listen server;
- the squad treating a player faction's bots as allies;
- bodies surviving save and reload;
- the colour call on bots;
- `MyModScreen` rendering and the scissor rectangle;
- modded character models lacking bot animations;
- radio lines matching who the game's own antenna HUD shows as connected, and `ShowMessage` on clients;
- the plugin under Pulsar (single player, listen hosts) and under `MagnetarInterim` (.NET 10): the scenarios run only
  `MagnetarLegacy` with the net48 build;
- the welding look (aim, sparks, sound) and welding blocks other than a floor block;
- `BotRemovalRangeMeters` with real players at a distance (the test server has none), the fauna patch on a fauna
  planet, and the Pulsar settings screen's two controls;
- the distance thresholds of the surplus deposit (redeploy cap, removal range − 50 m) with a real player walking
  away, and assemblers actually building what an engineer queued;
- research sharing with real faction players (the scenarios unlock everything for a bodiless faction member), and the
  "waiting-for-materials" ingot amounts against a real assembler's efficiency setting;
- batches on a large build (hundreds of placed blocks; the scenarios weld six), and two engineers on one block in
  tight spaces.
- the "Crew: weld projection" checkbox and the radio prompt in a real game, and the checkbox's state on clients;
- the placement look (the welder's sparks and sound for a projected block), large projections and shipyards, and
  projectors on moving ships;
- block limits and PCU for bot identities in the up-to-5-minute window before the ownership pass hands blocks over;
- the quartermaster with real players: kits and food for low health, energy and food, `/hh supply` from a client
  (the chat hook and the server's reply), and following a player who walks about; refills during a fight; modded
  weapons, reactors and generators.
- medics and injured crew with real players, medical rooms (the scenarios use a survival kit), modded medkits, and
  the medic's behaviour in a fight.
- squads with a real player as leader: the leader's facing as it walks, keybinds and chat orders (Phase 7), formation
  on narrow ships, stairs and ladders, boarding a moving ship on foot, attacking blocks and grids, and members in
  each other's line of fire.
- the routine in game: the floor lying pose (made for a bed), emotes and the wave as clients see them, eating with
  ConsumablesAnimated loaded (not in the scenarios) and whether it still works, seated eating, greeting real players,
  and modded kitchens and seats.
- pilots in game: how the rover driver feels at the wheel (bot `MoveAndRotate` on real terrain, slopes, turning
  circles), cover and patrol on planets with a real VIP, the zigzag rush under fire, the pilot panel and `/hh fly`
  from a client, squad pilots boarding a real player's ship, standby in flight with a real player coming back into
  range, AI-block flights in gravity, and ships whose thrusters the owner left off (the pilot switches on only the AI
  blocks; the scenarios ready Workshop ships first);
- deck walks on small-grid decks (a small rover's pilot was seated by the stuck teleport), past doors (a closed door
  blocks the cell route), ladders and stairs, and on ships that move while the bot walks;
- getting out of a seat after a teleport into it, on a ship still moving or in a tight cabin: only a stand-in on a
  stopped ship was checked, through the game's exit search.
- field jobs in game: digging on real planets (the scenarios dig painted iron in a moon spawned in code), the drill's
  look and aim on a listen host or single player (`PointDrill` acts only on dedicated servers), ramps on slopes and
  near water, hauls to small grids and to cargo reachable only over a deck, GPS markers and Explore with a real
  leader, the order keys and `/hh mine` from a client, the reputation charged for salvage with real factions, and
  scouting on asteroids (refused for now).
