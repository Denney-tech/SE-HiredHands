# Hired Hands

This mod lets players hire NPC crew at economy stations. Hired crew become real members of the player's faction and
work as a player would, on foot with their own tools, in ten roles:
- **Security** guards a grid.
- **Mercenaries** fight in your squad.
- **Engineers** repair, fetch parts and queue them.
- **Medics** treat the hurt.
- **Quartermasters** carry ammo and fuel.
- **Pilots** fly ships and drive rovers.
- **Miners** dig ore with hand drills.
- **Chefs** cook meals for the crew.
- **Farmers** tend farm plots, and hunt and gather on away teams.
- **Brokers** trade at stations and order supplies for the base.

Crew keep a daily routine, can go out with you as a squad or an escort, and talk on the radio.

It needs Space Engineers 1.211 (Warfare 3) or later. It works in single player, on listen servers and on dedicated
servers, and every player needs the mod (Workshop mods download automatically). Its menus use **Rich HUD
Master**, which downloads with it. Most roles also need the **Hired
Hands server plugin** on whoever hosts: Pulsar for single player and listen servers, Magnetar for dedicated servers
([Plugin/README.md](Plugin/README.md)). Players joining a server don't need it. Without it, only Security and Pilots
are offered.

## Playing

1. **Hire.** Open the **Contracts** screen at an NPC economy station and look for **Crew for hire**. Each offer
   names the crew member, their tier and role. The fee is shown as collateral. Accept the contract and the crew member
   joins your faction straight away. You pay the fee once, and the contract shows as completed.
2. **Post.** Open the terminal of a block your faction owns and press **Crew**. Select a crew member, pick their
   watch (**Watch 1 of 3**: watches take turns at duty, meals, free time and sleep through the world's day) and choose
   **Post here**. Where each role can work:
   - Security: any block but a bed (a door, a turret, a seat, a button panel...);
   - Medic: a medical room or survival kit;
   - Engineer: an assembler, refinery or ship welder, or a power block (reactor, battery, engine, solar panel, wind
     turbine);
   - Quartermaster: a cargo container or connector. When no medic is free, a quartermaster treats the injured with
     its own medkits;
   - Pilot: a cockpit or remote control;
   - Miner: a refinery, ore detector, cargo container or connector. On duty a posted miner digs its ore within
     `MinerAreaMeters` (100 m) of the grid with its own hand drill and carries it back to the grid's cargo. Pick the
     ore with the crew screen's **Ore** button (the nearest ore, stone and ice aside, if none is picked), or say
     `/hh mine <ore>` while aiming at the miner's grid (`/hh mine ore` goes back to the nearest);
   - Chef: a Food Processor, or a kitchen block with a terminal (inset kitchen, fridge, microwave, oven, food
     dispenser, vending machine). On duty a chef keeps `MealsPerCrew` (4) meals in the grid's cargo for each crew
     member on the grid. At a working Food Processor post it queues the meals there, and the processor draws the
     ingredients through its conveyors. Otherwise the chef cooks by hand: it takes a meal's ingredients from the
     stores, cooks at the nearest kitchen block of any kind (the full Kitchen, sink and bar counters too) and carries
     the meals to the cargo. It cooks the best meals the stores allow that the crew eat whole; a Head Chef plans the
     menu to get the most out of the stores. Pick one meal with the crew screen's **Meal** button, or say
     `/hh cook <meal>` while aiming at the chef's grid (`/hh cook` alone goes back to the menu);
   - Farmer: a farm plot or an irrigation system. On duty a farmer tends the nearest farm plots of the grid (4 / 8 / 16
     by tier, not those another farmer tends): it harvests grown plants with extra produce (+1 / +2 / +3), clears dead
     ones, replants with seeds from the cargo, empties algae farms and stores the harvest in the cargo. The plants it
     tends grow faster (1.1 / 1.25 / 1.5 times) while they are watered. It plants what the chef's meals need most from
     what's in stock; pick one crop with the crew screen's **Crop** button, or say `/hh plant <crop>` while aiming at
     the farmer's grid (`/hh plant` alone goes back to balanced). An Agronomist out of seeds queues them at a Food
     Processor from produce, keeping two back for the chef;
   - Broker: a store, ATM or contract block. A posted broker orders for its base; in your squad it trades at
     stations (see **Brokers** below);
   - Mercenaries have no post: they go with a player.

   One crew member per block. The first time, they appear at your faction's medical room or survival kit nearest the
   post; with none, beside the post. Posted crew join the grid's guard squad: they react to damage and gunfire, take
   cover from hostile turrets and stay near the grid. The block's info in the control panel shows "Crew: Name
   (post)". Programmable blocks, timers and event controllers never take crew.
3. **Beds.** On a bed or cryo pod on the same grid, **Bed here** makes it a posted crew member's bed: they sleep
   there, and come back there after standby. **Take bed away** undoes it; without a bed they sleep on the floor at
   their post. If the post is torn down or changes hands, the crew member returns to your reserve; a lost bed is
   simply forgotten.
4. **Recall or dismiss.** **Recall** takes a crew member off the grid and back to your reserve. **Dismiss** (click it
   twice) lets a reserve crew member go, and the fee is not refunded. Kicking a crew member on the faction screen also
   dismisses them.
5. **Appearance.** Crew arrive dressed for their job: a model and a skin from their tier (a Guard in the Policeman
   skin, a Pilot as an Aviator; see "Looks" below). You can pick another humanoid character model loaded in the
   world, including other mods' models, and a suit colour, or keep the faction colour. The screen offers only models
   whose health fits the crew member's tier (a Warden needs a 151-health suit or better) and shows each model's
   health. A model without a helmet (the game's suitless astronaut) is never picked for you; choose one and the crew
   member breathes the air around it (see "Survival" below). A colour change shows at once. A model change shows the next time the crew member
   deploys.
6. **Squads.** In the crew screen, **Take into my squad** puts a crew member in your squad (up to MaxSquadSize).
   Crew already deployed within 1 km walk over; the others come out of your faction's medical room or survival kit
   nearest you, within 1 km (with none, they can't join). Give orders with chat commands or keys:
   - `/hh follow` (Ctrl+Alt+F): walk in a wedge behind you, and board your ship with you;
   - `/hh hold` (Ctrl+Alt+H): hold where you stand, fighting within 10 m of it;
   - `/hh attack` (Ctrl+Alt+A): attack what you aim at (a character, block or ship within 500 m, not a friend's);
   - `/hh regroup` (Ctrl+Alt+R): break off and come back to you;
   - `/hh squad`: who's in it and what they're doing; `/hh standdown` sends the whole squad back (the crew screen's
     **Stand down** does one member).
   - Field jobs, on planets and moons only (fighting still comes first):
     - `/hh mine [ore]` (Ctrl+Alt+M): miners dig the named ore within 20 m of you, or the spot you aim at, and
       the ore named becomes theirs;
     - `/hh salvage` (Ctrl+Alt+G): engineers grind the grid you aim at with their own grinder, if nobody owns it
       or its faction is at war with yours (the reputation loss is yours);
     - `/hh explore` (Ctrl+Alt+E): everyone scouts around you; ore and wrecks they find show up as GPS markers
       for you, threats as radio calls; farmers pick wild bushes and loot kills they pass;
     - `/hh forage` (Ctrl+Alt+B): farmers hunt wildlife (wolves, spiders) and pick wild bushes around the spot you
       aim at (100 / 150 / 200 m by tier), taking 2 / 3 / 4 times what a player gets. Wild bushes exist only near
       you in a local game; on a dedicated server, near the crew too.

     Quartermasters collect and carry, medics keep treating, fighters guard the work. The haul goes to the vehicle
     you last sat in, else the nearest faction cargo nearby; with none, they say so and stop. Crew low on suit
     power recharge at a medical room or survival kit.

   Stood down, crew go back to their post: they walk if it's within 200 m, else they're there the next time someone
   comes near. Crew without a post (Mercenaries) go back to reserve. If you log off, die or go more than 1 km away,
   your squad holds where it is and follows again when you're back. If you leave the faction, your squad stands
   down. Security and Mercenaries fight as guards do. The other roles do their jobs around you (engineers repair
   your ship within 30 m of you, medics treat you and the squad first, then any friendly or allied people nearby,
   quartermasters supply you) and fight only in self-defence: an attack order leaves them supporting you.
   `/hh keys` opens your keys in Rich HUD's settings (F2), where you can change them. Without Rich HUD Master,
   edit `Keys.txt` in the mod's folder under `%AppData%\SpaceEngineers\Storage` instead (one `Order=Ctrl+Alt+Key`
   line each, key names as the game's: F, H, NumPad5...).
7. **Escorts.** **Lead my escort** on a Sergeant, Warden, Veteran or Elite makes them lead a bodyguard for you,
   alongside your own squad if you have one. The leader brings up to MaxSquadSize more (two more for a Warden or
   Elite) by itself: your leaderless escort members first, then fighters in reserve, then posted Security, each
   walking over or coming out of a kit near you, as squad members do. Far from your kits, no backup comes. The leader
   keeps one or two by your side (Security first) and sends the rest to patrol about 40 m around you. Whoever hurts
   you, your squad or the escort, or any enemy within 60 m, is rushed by the patrol while the close guard stays with
   you. The escort follows your Attack order. If the leader dies, the best member takes over; members beyond its
   room carry on leaderless until a slot opens. `/hh squad` shows the escort too; `/hh standdown escort` (or
   **Stand down escort** on the leader) sends it all back. One escort per player.
8. **Pilots.** Post a pilot at a cockpit or Remote Control (**Crew** on that block). With the pilot selected, the
   crew screen's pilot panel picks one of your GPS markers: **Fly there** sends the ship or rover to it, **Stop**
   brings it to a stop. In chat, `/hh fly <marker> [speed]` and `/hh stop` work for the vehicle you sit aboard. The
   pilot goes to the helm and stays seated, even in a fight. It flies with the ship's AI Flight and AI Task blocks
   (switching them on), else its Remote Control. On a planet it drives a rover with the seat's own controls, as you
   would. The speed is up to 30 m/s for a Cadet, 60 for a Navigator and 100 for an Ace. The pilot calls out arrival,
   and "can't get through" after 15 s without progress. If the pilot goes on standby, the flight goes on. Thrusters
   you switched off stay off.
   - **In your squad,** a pilot takes the helm when you board, and stays aboard when you get out; `/hh disembark`
     brings everyone out, pilots too. Follow, Hold, Regroup and Attack then move the vehicle; `/hh fly` flies it
     with you aboard.
   - **Crew my escort** on a posted pilot puts its vehicle in your escort. It covers you while you stay put and
     patrols 100 m (rover) or 200 m (ship) around you while you move. It rushes threats, zigzagging, and leaves
     the shooting to its turrets.
9. **Brokers.** Take a broker into your squad and bring it to an NPC trade station (within 150 m of it). It tells
   you the three best deals there over the radio: goods for sale under their usual price, goods the station pays
   over it for, and (Broker and Arbitrageur) price gaps against 3 or all of the stations your faction has visited.
   New prices bring new tips. It does nothing else until you give it authority, for each kind of deal Off, Ask (it
   asks first: answer `/hh deal yes` or `/hh deal no` within 2 minutes) or Auto, with a credit cap for any one deal:
   - `/hh broker buying auto`, `/hh broker selling ask`, `/hh broker contracts ask` (every contract kind),
     `/hh broker trade auto` (buying and selling), `/hh broker cap 20000`, `/hh broker off`; `/hh broker` alone shows
     it. Contract kinds: deliveries, acquisitions, ship hauling, combat, escort, find, repair, salvage. Only faction
     managers may set it. On the crew screen, **Trading** switches buying and selling together;
   - **buying:** the medkits, powerkits, radiation kits and bottles your squad's kits lack, then your wish list
     (`/hh want <item> [N]` keeps N in stock, `/hh want remove <item>`, `/hh want clear`), only at or under the
     item's usual price;
   - **selling:** your sell list (`/hh sell <item> [keep N]`, `/hh sell remove <item>`, `/hh sell clear`), keeping N
     in your cargo, only at or over the usual price.

   A broker haggles 5 / 10 / 15 % off what it buys and onto what it sells (Middleman / Broker / Arbitrageur), paid
   from and into your faction's account. Goods go to and from the vehicle you last sat in while it's docked to the
   station, else only what the broker carries. Contracts get 10 / 20 / 30 % more reward. It takes deliveries and
   acquisitions in its own name (your faction pays any deposit; the reward comes to your faction) and the rest in
   yours, for you to do. It takes an acquisition only when your docked vehicle or the broker already holds the items
   and the reward beats selling them, and only while the reward and deposit stay under 1,000,000 (bigger ones go in
   your name). An Arbitrageur with acquisitions authority sells your sell list as private deals at the station's
   price plus 30 %.

   **At home**, a broker posted at a store, ATM or contract block orders for its base while on duty, with the same
   buying authority and cap (aim at its grid and say `/hh broker ...` or `/hh want ...`, or use its crew screen). It
   orders what the base lacks: medkits, powerkits and bottles for the kits of the crew there, meals for the stock
   (raw meat when that lets the chef cook, else meal packs), seeds for empty plots, and its wish list up to each
   stock. It orders from the nearest station of a faction not hostile to yours that sells the item at or under its
   usual price. The station holds the stock at once; the goods arrive in the base's cargo after 1 minute plus a
   minute per 50 km, and your faction pays then, with a fee of 5 % plus 1 SC per km. On Ask, any faction leader
   answers with `/hh deal yes|no`. If your base is docked to a station, it trades there in person instead. With no
   broker on duty, a chef orders meals and raw meat, a quartermaster kit supplies and an Agronomist seeds, without
   haggling and at double the fee: turn it on with their crew screen's **Ordering** button.
10. **Death is permanent.** A crew member who is killed is gone, and their post is free again. Their name goes on
   the faction's memorial (the crew screen's **Memorial** button), and their crewmates miss them for a while.
11. **Wages.** Hiring costs half the offer's price; after that each crew member is paid 1 % of their tier's price a
   day (a Guard 150 SC, an Elite 1,000 SC) from your **faction's** account at the start of each day (the world's
   sun rotation, 2 hours by default). What the account can't pay is owed, and paid first at the next payday, as far
   as funds allow.
   - **Morale** rises with pay on time, a bed of their own, cooked meals, a drink on a break and won fights, and falls
     with missed pay, hunger and crewmates' deaths. Content crew work up to 10 % faster (cooking, growing, haggling)
     and joke on the radio; unhappy crew grumble, work slower and, after three bad days, give notice and leave the
     next day unless things improve.
   - **Their own money:** at their post, crew buy what their kit lacks when your stores have none, save up for the
     next tier's gear, and buy coffee or cola for their breaks, all delivered from the nearest friendly station.
   - **Promotion:** after 10 days on the job (40 for the third tier), and with the next tier's gear bought, they ask
     for promotion and its raise: click **Yes** or **No** on the prompt, or say `/hh deal yes|no`. Refused, they're
     less happy and ask again in 3 days.
   - **Ledger:** each morning a crew member radios what crew cost and earned yesterday; `/hh ledger` and the crew
     screen's **Ledger** button show today and yesterday. Turn all of this off with `Wages` in the settings.

Crew left far from every player on a planet may be put on standby by the game. They return by themselves when
any player, friend or foe, comes within range of their post, so they're there to meet raiders. They report
standing down and coming back on duty over the radio. Faction members hear it when they're within 200 m of the crew
member (or their post) or connected to its grid through antennas, the same reach the game's own NPC chat has.
Nobody outside the faction hears it.

## Quick controls

With Rich HUD Master loaded (a required Workshop mod), you don't need chat commands:
- **Command wheel:** hold **mouse button 5**, move the mouse towards an order (Follow, Hold, Attack, Regroup, Mine,
  Salvage, Explore, Forage, Disembark, Stand down) and let go. Attack and Mine use what you were aiming at.
- **Talk to a crew member:** look at one of your crew and press **F**. A small menu offers Follow me, Wait here and
  Stand down for your squad, Take into my squad for others, and the crew screen.
- **Deals:** when a broker (or a chef, quartermaster or Agronomist ordering) asks about a deal, it shows at the right
  of your screen. Press **Enter** to get the cursor and click **Yes** or **No**.
- **Wish and sell lists:** on a broker's crew screen, **Lists...** opens a window to search items and set how many
  to keep.

Change the keys in Rich HUD's settings (F2, or `/hh keys`).

## Server settings

Each world has its own `Settings.xml` in the save folder's `Storage` folder, inside the folder named after this
mod's compiled script. The file is written with every setting the first time the world loads, and again at every
load. Edit it while the world is not running.
- A value out of range goes back to its default, with a line in `SpaceEngineers.log`.
- A file that is not valid XML is left as it is, and the defaults are used until it is fixed.

| Element | Default | Meaning |
|---|---|---|
| PriceVariancePercent | 20 | Offers vary the tier's fee by up to this much |
| Wages / HireFeePercent | true / 50 | Crew are paid daily and have morale, their own money and promotions; with wages on, hiring costs this share of the offer's price (0–100) |
| OffersPerStation | 4 | Open hiring contracts per NPC station |
| OfferRefreshMinutes | 30 | How often stations are topped up with offers |
| MaxCrewPerFaction | 16 | Most crew a faction may employ |
| MaxAssignedPerGrid | 4 | Most crew on one grid |
| MaxSquadSize | 4 | Most crew in one player's squad |
| InjuredThresholdPercent | 50 | Crew below this share of health seek treatment (1–99) |
| MinerAreaMeters | 100 | How far around its post's grid a posted miner digs (20–500) |
| MealsPerCrew | 4 | Meals a chef keeps in the cargo for each crew member on its grid (0–100) |
| DeliveryFeePercent / DeliveryFeePerKm | 5 / 1 | A remote order's delivery fee: this share of the goods (0–100) plus these credits a km (0–10000); double for crew other than brokers |
| DeliveryBaseSeconds / DeliveryKmPerMinute | 60 / 50 | A remote order arrives after these seconds (0–86400) plus a minute per this many km (1–1000000) |
| Survival | EnergyPercent, OxygenPercent, HydrogenPercent 25; FoodPercent 30; RadiationPercent 40; AirPercent 60; ThirstPercent 30, DietPercent 30, RestPercent 25; ModNeeds true | Below these shares (above, for radiation) a crew member sees to the need; below half of them (radiation: at 74.5 %, where it starts to hurt; air: at the game's 50 %) the need is critical (1–99). AirPercent is the air a crew member without a helmet needs to appear, walk somewhere or stay put  ThirstPercent, DietPercent and RestPercent are iSurvival's water, lowest food group and fatigue; `ModNeeds` false keeps crew out of iSurvival's needs |
| Kit | Meals 2, Medkits 1, OxygenBottles 1, HydrogenBottles 1, Powerkits 1, RadiationKits 1, Extras 4 | What each crew member keeps (bottles and the radiation kit only where those needs exist); quartermasters keep `Extras` more of everything, medics of radiation kits (a medic's medkits follow its tier's `Carry`) |
| HireLeadersOnly / ManageLeadersOnly | false | Restrict hiring or managing to faction leaders |
| ChatMessageSet | (empty) | What the crew say; empty keeps the default |
| ChatGreetings / ChatBanter / ChatWorkReports | true | Which kinds of radio lines the crew send |
| RedeployRangeMeters | 250 | How close any player must come to bring back a crew member on standby (50–20000). It takes effect only up to 150 m inside the range at which the game removes bots far from players: 400 m, so 250 m, unless the server plugin's `BotRemovalRangeMeters` raises it |
| SkinModels | the player suits and the variety faces | Models besides the NPC suits that wear the tiers' skins (below) |
| Treats | (empty: Clang Cola, Cosmic Coffee, the fruit pastry) | `<Subtype>` items that count as treats for morale |
| KitchenBlocks | (empty) | `<Subtype>` names of modded blocks that count as kitchens; blocks named for a kitchen, and assemblers that make meals, count anyway |
| Roles | every role | One `<Role Name="...">` per role, below |
| ScenarioHooks | false | For the mod's automated tests only: leave it off |

**Roles.** Each `<Role>` has `Enabled`, `OfferWeight` (its share of offers), `MaxPerFaction`, `MaxPerGrid` and
`<Tiers>`. A role left out of the file gets its defaults; a role listed without tiers gets the default tiers.
Engineers, medics, quartermasters, mercenaries, miners, chefs and farmers need the server plugin and are offered only while it runs.

| Role | MaxPerGrid | Tiers (Price in SC) | The tiers differ in |
|---|---|---|---|
| Security | 4 | Guard 15k, Sergeant 30k, Warden 60k | MR-20 / MR-50A / MR-30E rifle; suit with 100 / 150 / 200 health |
| Mercenary | 0 (squads only) | Recruit 25k, Veteran 50k, Elite 100k | MR-50A / MR-30E / MR-30E with a rocket launcher; suit with 100 / 150 / 200 health |
| Engineer | 2 | Apprentice 20k, Technician 40k, Chief 80k | Welder, Enhanced, Elite |
| Medic | 2 | Orderly 20k, Nurse 40k, Doctor 80k | Medkits carried 2 / 4 / 8 |
| Quartermaster | 2 | Clerk 15k, Supply Officer 30k, Logistics Chief 60k | Jobs per supply trip 1 / 2 / 4 |
| Pilot | 1 | Cadet 25k, Navigator 50k, Ace 100k | Speed limit 30 / 60 / 100 m/s |
| Miner | 2 | Prospector 15k, Driller 30k, Foreman 60k | Hand drill, Proficient, Elite |
| Chef | 2 | Cook 15k, Chef 30k, Head Chef 60k | Cooks by hand at 1 / 1.5 / 2 times a Food Processor's speed; the Head Chef plans the menu |
| Farmer | 2 | Farmer 15k, Botanist 30k, Agronomist 60k | Pistol / MR-20 / MR-20; plots 4 / 8 / 16, growing 1.1 / 1.25 / 1.5 times as fast, +1 / +2 / +3 produce; foraging x2 / x3 / x4 within 100 / 150 / 200 m; the Agronomist plans crops and makes seeds |
| Broker | 2 | Middleman 20k, Broker 40k, Arbitrageur 80k | Pistol; haggling 5 / 10 / 15 %, contract rewards +10 / +20 / +30 %, comparing 0 / 3 / all visited stations; the Arbitrageur arranges private deals |

Each `<Tier>` has `Name`, `Price`, `Wage` (credits a day; -1: 1 % of the price), `ExperienceDays` (days on the job
before promotion into this tier; -1: 10 for the second tier, 40 for the third), `OfferWeight` (6 / 3 / 1 by default,
so offers come 60 / 30 / 10 %),
`BotSubtype` (the bot definition to spawn: `HH_Crew`, `HH_CrewArmored` or `HH_CrewHeavy`, which differ only in the
suit they wear by default), `WeaponsContainer` (the loadout: one of this mod's `HH_Sidearm`, `HH_GuardLight`,
`HH_GuardMedium`, `HH_GuardHeavy`, `HH_MercMedium`, `HH_MercHeavy`, `HH_MercElite`, any container type, or empty for
none), `Tool` (an engineer's welder, a miner's hand drill), `Carry` (a medic's medkits, a quartermaster's jobs per trip), `MaxSpeed`,
`CookSpeedPercent` and `Plans` (a chef's), `Plots`, `GrowthPercent`, `BonusYield`, `ForageMultiplier`, `ForageMeters`
and `Plans` (a farmer's), `HagglePercent`, `ContractBonusPercent`, `StationsCompared` (-1: all) and `Plans` (a
broker's), and
the health band `MinHealth`/`MaxHealth` (0 means no upper limit): a crew member can only wear character models whose
maximum health is in its tier's band, other mods' models included. `Models` lists the character models (by their
name, as the medical room shows it) a new crew member of the tier is dressed in, and `Skins` the vanilla skin sets
(`Policeman`, `Miner`, `Aviator`, ...; `None` for none); one of each is rolled at hire and kept. A tier without
these lists gets the defaults. Support roles carry a pistol (`HH_Sidearm`) and defend themselves; engineers and
medics get their welder or medkits when they spawn. At most 10 tiers per role.

**Looks.** By default Guards, Sergeants and Wardens wear the Policeman, Soldier and Assault skins; Mercenaries
Digital Camouflage or Scavenger, then Veteran or Ghillie, then Veteran Mark II; Engineers the Miner skin, Medics
Hazmat, Quartermasters Retro, Miners Miner or Frozen, Chefs Retro or Racing, Farmers Ghillie or Scavenger, Brokers Proper or Metallic, and Pilots Aviator or Racing. Skins are the game's own, the ones players unlock, and
crew wear them without anyone owning them. Hired Hands needs no other mod, but uses these when the world loads them:
- [Male character variety](https://steamcommunity.com/sharedfiles/filedetails/?id=2198705862) and
  [Female character variety](https://steamcommunity.com/sharedfiles/filedetails/?id=2189492499): their faces join
  every 100-health tier and wear the tier's skin (Hired Hands gives them the part that carries NPC skins).
- [More engineer characters](https://steamcommunity.com/sharedfiles/filedetails/?id=2028943594): the 200-health
  Combat and Next Gen engineers join Wardens and Elites, the Builder joins Engineers and Quartermasters, the Explorer
  Pilots. These suits keep their own look.

A model from another mod wears skins only if it is listed in `SkinModels`; others keep their own look.

The crew suits (`HH_Suit`, `HH_Armored`, `HH_Heavy` and their `_Female` versions) look like the game's NPC suit and
have 100, 150 and 200 health. Crew fight first, the way the game's own NPC guards do (cover from turrets, alerts, chasing
within 100 m of where they appeared), and work and live their routine when there's nothing to fight. Without the
server plugin, guards and pilots spawn as plain NPC guards (the `_Vanilla` definitions) in the same suits, with the
same needs: they eat and use kits where they stand and pack their kit from the cargo of the grid they appear on, but
can't walk to a refill block or a shelter.

**Survival.** With the server plugin, crew have a player's needs: health, suit energy, oxygen, hydrogen, food and
radiation, as far as the world's settings and their suit have them (no oxygen without `Oxygen`, no food when hunger
is off, no hydrogen without jetpacks, none of either for a droid that doesn't breathe or fly). A crew member sees to a
need only once it falls below its threshold (`<Survival>` below):
- It eats and uses kits it carries, choosing the meal that fills it best without overeating, and never raw meat
  unless it is starving.
- Out of a fight it spares medical supplies: breathable air heals for free, then a meal that heals, then a medical
  room or survival kit, and only then a medkit. Against radiation it takes shelter (an airtight room or a
  pressurized cockpit) before using a radiation kit.
- With health, suit energy, oxygen or food low, or radiation high, it fights defensively (no chasing). In a fight,
  once its kits are used up, it falls back to recover, firing back on the way (by jetpack when that's quicker).
  A squad member stays within 150 m. Low hydrogen alone changes nothing in a fight.
- Starving with nothing to eat, it lies down in a bed or cryopod, where hunger stops, until food turns up in its
  pack or the stores.
- Any seat recharges suit energy; only a cockpit or cryopod on the conveyors refills oxygen and hydrogen.
- It recharges and refills at medical rooms, survival kits and refill stations (gas must be on their conveyors), or
  in a seat on a powered grid. Oxygen and hydrogen bottles it carries refill its suit as they do a player's.
- Every crew member keeps a small kit (`<Kit>`) and tops it up from its grid's stores when idle on duty.
  Quartermasters bring crew what they run out of; medics treat radiation too.
- A squad member goes off alone only when a need is critical: it says so, recovers at the leader's vehicle or the
  nearest friendly grid within 1 km, and rejoins.
- **Without a helmet**, a crew member breathes the air around it, not a suit tank. It appears only where the air is
  breathable (its post is kept, and it waits on standby until there is air), never walks anywhere with too little,
  so it skips work in vacuum, and stays aboard when its squad stops on airless ground. Short of air, it goes to a
  pressurized room or cockpit, or a powered cryo chamber; with nowhere to go, it shuts the doors letting its room's
  air out. Without the server plugin it wears its tier's sealed suit instead.
- **Airlocks:** every crew member opens a door that button panels drive by pressing the button on its side, within
  6 m, and waits for the cycle (timers, vents) instead of opening the door straight into vacuum.
- Levels carry over through standby: a crew member comes back as it left. A settings file from an
earlier version that still names the old `Mercenary` bot or the game's `NpcCombatWeapons` loadouts as defaults is
moved to the new ones, with a line in the log.

Crew count against the world's bot limit (**Total bot limit** in the world's advanced settings). Other crew mods' bots count against it too; when
the game refuses a spawn for the limit, or because another faction's squad holds the grid, the owner is told why.

**Other mods.** With the server plugin, crew work with other mods' content as with the game's own:
- **Items, tools, ores and blocks** are known by what they do, not by name: a modded medkit, bottle, welder,
  kitchen fitting that makes meals, lying bed or water-making generator is used like the vanilla one.
- **Other crew mods** (Living Crews, Controllable Crew, AiEnabled and any other allied bot) are crewmates: medics
  treat them, quartermasters supply them, and crew greet them, knowing they won't answer. An AiEnabled bot waves
  back. A tier may name another mod's bot definition; the crew member still gets a look its band allows.
- **iSurvival:** crew live by its needs as players do (`Survival/ModNeeds`): they drink, eat for their lowest food
  group, and sleep in a bed or cryopod when tired.
- **Water Mod:** crew without a helmet keep their heads out of water, and nobody walks deeper than the water's
  pressure allows.
- **Daily Needs Survival Kit** isn't supported: it keeps one set of needs for every bot. Admins are told once.

## Radio lines, and adding your own

Crew talk on the radio in their own words: greetings when a faction player walks up, banter and short
conversations in their meal and free time (a few minutes apart, a few seconds between lines), and reports on their
work. Each kind has a switch in `Settings.xml` (`ChatGreetings`, `ChatBanter`, `ChatWorkReports`). Lines depend
on the crew member's role, the gender of the character model they wear, and, in greetings, the gender of the player
("sir" / "ma'am").

The lines are data, not code. The server reads `Data/HiredHands/RadioLines.xml` from **every loaded mod**, this one
included, and `RadioLines.xml` from the world's storage folder (next to `Settings.xml`). So:
- a character mod can ship lines for its own characters;
- a separate "patch" mod can add lines for another mod's characters, with nothing copied from that mod;
- a server admin can add lines for one world.

This mod's own [Data/HiredHands/RadioLines.xml](Data/HiredHands/RadioLines.xml) is a complete example. A file holds
sets; a set matches crew by `<Models>` (character definition names or subtypes), `<Genders>` (the character
definition's `Gender`: `Male`, `Female`, or whatever a mod sets) and `<Roles>`. An empty or missing list matches
everyone. Each `<Line>` has an `Event`, its `Text`, and optionally a `Listener` gender for greetings. In a text,
`{0}` is the detail (the player's name, the block, what was carried); a line with it is used only when there is one.

A set marked `Replace="true"` takes over the events it has lines for, for the crew it matches: no other set's lines
for those events are used. An event it has no lines for keeps the usual lines, and a line with an empty `Text` makes
the event silent. Sets without `Replace` just add lines. For example, B1 battle droids from a droid character mod:

```xml
<?xml version="1.0" encoding="utf-8"?>
<RadioLineFile>
  <Sets>
    <Set Name="B1 battle droids" Replace="true">
      <Models><Model>B1_Droid</Model></Models>
      <Lines>
        <Line Event="greeted" Text="Roger roger." />
        <Line Event="greeted" Listener="Female" Text="Roger roger, ma'am." />
        <Line Event="banter" Text="Uh, are we on patrol?" />
        <Line Event="target-down" Text="Target eliminated." />
        <Line Event="healed" Text="" />
      </Lines>
    </Set>
  </Sets>
</RadioLineFile>
```

Events:
- `greeted` (detail: the player's name) and `banter`;
- the work reports `repaired`, `placed`, `queued`, `fetched`, `deposited`, `out-of-parts`, `waiting-for-materials`,
  `not-researched`, `no-welder`, `weld-blocked`, `cannot-place`, `inventory-full`, `treated`, `out-of-medkits`,
  `supplied`, `out-of-supplies`, `healed` and `target-down`;
- squads: `squad-joined`, `squad-waiting`, `squad-resumed`, `squad-stood-down`, `order-follow`, `order-hold`,
  `order-attack`, `order-attack-support` and `order-regroup`;
- escorts: `escort-formed`, `escort-recruited`, `escort-split`, `escort-contact`, `escort-takeover` and
  `escort-leaderless`;
- pilots: `flight-start`, `flight-arrived`, `flight-stopped`, `flight-stuck`, `flight-aborted`, `vehicle-cover`,
  `vehicle-patrol` and `vehicle-rush`;
- field jobs: `order-mine`, `order-salvage` and `order-explore` (detail: the ore or the grid), `hauled`, `no-cargo`,
  `no-ore`, `salvaged`, `scout-ore`, `scout-wreck` (detail: what was found) and `scout-threat`;
- chefs: `cooked` (detail: the meal) and `no-ingredients` (detail: the meal, or "a meal"); queueing at a Food
  Processor sends `queued`;
- farmers: `harvested` and `hauled` (detail: the produce), `crops-died` and `thirsty-crops` (detail: the plot),
  `no-seeds`; hunting and gathering: `order-forage`, `hunted` (detail: the animal), `foraged` (detail: the produce)
  and `nothing-to-forage`; an Agronomist's seeds send `queued`;
- brokers: `deal-tip` and `deal-offer` (detail: the deal), `bought`, `sold`, `deal-arranged`, `contract-taken` and
  `contract-done` (detail: what and for how much), `no-funds` (detail: the item) and `deal-declined`; ordering for
  a base (brokers, chefs, quartermasters, Agronomists): `ordered` and `delivered` (detail: what, from where, for
  how much), `no-station` and `no-room` (detail: the item), with `deal-offer`, `no-funds` and `deal-declined`;
- survival: `hungry`, `low-oxygen`, `low-hydrogen`, `irradiated` and `low-power` (detail: the level), `recharged`
  and `refilled` (detail: the block), `sheltering`, `falling-back` and `starving` (detail: where), `recovered`,
  `nowhere-to-recover`, `resupplied`
  (detail: what was taken), and `ate` and `used` (detail: the item; no lines by default); without a helmet,
  `short-of-air` (detail: the level), `sealing` (detail: the door) and `staying-aboard` (detail: the seat or block
  it waits at);
- wages: `ledger-summary` (detail: yesterday's sums), `giving-notice`, `staying`, `quitting`, `raise-asked`,
  `promoted`, `raise-refused`, `bought-own` (detail: what it bought itself), `crew-lost` and `remember` (detail: a
  crewmate's first name; `remember` lines are said in free time for 5 days after a death).

A line can also have `Mood="content"` or `Mood="unhappy"`: it is used only by crew in that mood (morale 70 and up,
or under 30), and comes up twice as often as a plain line for them.

Roles: `Security`, `Mercenary`, `Engineer`, `Medic`, `Quartermaster`, `Pilot`, `Miner`, `Chef`, `Farmer`, `Broker`. Texts may be up to 200
characters; keep them short. Problems in a file (an unknown role, a line without an event, a second `{0}`) are skipped
and written to `SpaceEngineers.log` with the mod's name, starting `[Hired Hands] Radio lines,`.

**Conversations.** A file can also hold `<Conversations>`: talks between two to four crew members in free time. Each
`<Part>` matches crew like a set does (`<Models>`, `<Genders>`, `<Roles>`; empty matches anyone), and each part goes
to a different crew member on the same grid. Every `<Line>` names its `Part` (1 to 4) and is said in order. In a
conversation, `{0}` is the first name of whoever spoke the line before (in the first line, the one who answers).
Crew whose banter a `Replace` set takes over (the droids above) take only parts that name their model, so droids
stay out of everyone else's talk but can have their own:

```xml
  <Conversations>
    <Conversation Name="Droid patrol">
      <Parts>
        <Part><Models><Model>B1_Droid</Model></Models></Part>
        <Part><Models><Model>B1_Droid</Model></Models></Part>
      </Parts>
      <Lines>
        <Line Part="1" Text="Patrol complete. No contacts." />
        <Line Part="2" Text="Roger roger." />
      </Lines>
    </Conversation>
  </Conversations>
```
