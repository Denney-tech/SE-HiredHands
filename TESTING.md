# Hired Hands: in-game test pass

A checklist for testing in game, drawn from DESIGN.md's "Untested in game" list. Sessions come in order of risk:
each covers what later features build on, so stop at the first session that goes badly wrong. Every check says what
to do and what should happen.

**Before you start**
- Deploy the current build first. The local copy dates from 2026-12-07 (wages) and lacks helmetless crew
  (2026-12-08) and mod compatibility (2026-12-10).
- Use a survival world with oxygen, hunger and economy stations on, Pulsar loaded with the Hired Hands plugin, and
  about 100,000 SC in the faction's balance. Add **Rich HUD Master** (Workshop 1965654081) to the world's mods: the
  local copy of Hired Hands doesn't pull it in the way the Workshop copy will.
- When something goes wrong, note the time and keep the newest `SpaceEngineers_*.log` from
  `%APPDATA%\SpaceEngineers`. Claude reads it.

## Session 1: the basics (everything rests on these)

- [ ] **The plugin under Pulsar.** The scenarios only ever ran it on a dedicated server.
  - Load the world.
  - Expected: the log has the plugin's handshake, and the plugin's two controls show in Pulsar's settings screen.
- [ ] **Hiring.**
  - Open the Contracts screen at an economy station.
  - Expected: "Crew for hire" offers titled with a name, tier and role.
  - Accept one. Expected: the hire joins your faction.
  - Accept a role your faction is at its cap for. Expected: it is refused, with a reason.
- [ ] **Crew screen.**
  - Open the Crew button on a block of a ship, then of a small grid.
  - Post a guard at a block. Expected: it appears at the nearest medical room or survival kit and walks to its post.
  - Expected: the block's info line shows "Crew: Name (post)".
- [ ] **Beds and redeploy.**
  - Give the guard a bed.
  - Fly more than 1 km away and come back. Expected: it reappears at its bed or its post, not at a medical room.
- [ ] **Save and reload.** Save with crew on duty and reload.
  - Expected: the same bodies, posts, models and suit colours.
- [ ] **The routine through one day.**
  - Expected: at meals the crew eat at the kitchen or couches, in free time they go to the lounge, and at night they
    sleep in their beds.
  - Expected: they greet you once when you walk up.
  - Expected: emotes look right.
- [ ] **ConsumablesAnimated.** Subscribe to it and watch a meal.
  - Expected: the eating animation plays and the food stat goes up.
  - This settles whether it becomes a Workshop dependency.
- [ ] **Radio.**
  - Expected: you hear role lines and banter within antenna range, and none out of range.
  - Expected: the pacing doesn't feel spammy, and the female lines come from female models.

- [ ] **Quick controls** (Rich HUD).
  - Hold mouse button 5. Expected: the wheel appears; moving the mouse highlights a slice; letting go gives that
    order to your squad.
  - Look at one of your crew within a few metres and press F. Expected: a small menu with its name; each entry
    works; Escape or walking away closes it.
  - Type `/hh keys`. Expected: Rich HUD's settings open on the Hired Hands keys, and a rebind sticks after a reload.
  - If you had a `Keys.txt`, expected: your keys carried over and the file is gone.

## Session 2: survival, meals and supplies (morale and wages will build on these)

- [ ] **Hunger.**
  - Leave a meal-pack stock in a cargo container on a base and wait about an in-game day.
  - Expected: crew eat a sensible pack when hungry, not the biggest.
- [ ] **Chef at a Food Processor.**
  - Post a Cook at a Food Processor conveyored to cargo that holds produce.
  - Expected: the processor actually cooks what the Cook queued.
- [ ] **Chef at a kitchen.**
  - Post a chef at the inset kitchen and at a small-grid kitchen block.
  - Expected: it cooks there, and its meals end up in the cargo.
- [ ] **Quartermaster supplying crew.**
  - Lower a guard's kit, for example by letting it use its medkit.
  - Expected: the quartermaster brings what's missing. Type `/hh supply` yourself and expect your kit topped up too.
- [ ] **Medic and medical room.**
  - Let a guard get hurt with a medical room on the base.
  - Expected: the medic treats it, or it walks to the medical room.
  - With no medic on duty, expected: a quartermaster with a medkit treats it.
- [ ] **Levels carry through standby.**
  - Note a crew member's food level, fly away to despawn it, and come back.
  - Expected: the same food level.
- [ ] **Refills.**
  - Expected: low-energy crew use a refill station, medical room or seat. In vacuum, crew top up O2 and H2 from the
    conveyors.
- [ ] **Shelter.** Take a squad member somewhere with solar radiation.
  - Expected: it says "sheltering", goes inside, and comes back after "recovered".
- [ ] **Crew without a helmet.** Give a guard the suitless astronaut in the crew screen and post it inside a
  pressurized room on a base in space.
  - Expected: the screen notes that it needs air; it appears in the room and stays out of vacuum.
  - Post it outside in vacuum. Expected: it takes the post but stays on standby, and you get a notice saying why.
  - Open the room to space. Expected: "short of air", and it walks to a pressurized cockpit or room, or shuts the
    doors letting the air out.
  - Take it into your squad and stop on airless ground. Expected: it stays aboard in a pressurized seat.
- [ ] **Airlocks.** Build an airlock whose doors open only through button panels and timers (with vents), and post a
  helmeted guard on the far side.
  - Expected: it presses the button on its side once, waits for the cycle, and walks through; the room behind it
    keeps its air.

## Session 3: money (the ledger and wages will build on these)

- [ ] **Broker at home, Ask.**
  - Post a broker at a store block on a base and turn its buying to Ask on the Trading button.
  - Give it a wish with `/hh want medkit 5` (with wages on, bases no longer order crew kits, so empty cargo alone
    proposes nothing).
  - Expected: it proposes an order on the radio. Answer `/hh deal yes`.
  - Expected: the faction pays only when the goods appear in cargo, and the amount matches the proposal.
- [ ] **Base ordering without a broker.**
  - Put a chef, quartermaster and Agronomist on duty with no broker, and turn Ordering on for each.
  - Expected: meals or raw meat, kit supplies and seeds arrive. The fee is double, with no haggling. (With wages on,
    nobody orders crew kits for the base: crew buy their own, below.)
- [ ] **Hostile stations.**
  - Set a station to hostile.
  - Expected: no orders go to it.
- [ ] **A docked base.**
  - Dock a base to a station with a posted broker.
  - Expected: it trades in person, not by delivery.
- [ ] **Broker contracts.**
  - Give a squad's broker contracts on Ask, at a station with contracts.
  - Expected: it proposes a contract. After a yes, check the game's contract screen for the raised reward.
  - Expected: a delivery is handed in at the other station.
- [ ] **Deal prompts and lists** (Rich HUD).
  - With buying on Ask, wait for a proposal. Expected: it shows at the right with Yes, No and the time left; Enter
    gives a cursor and a click answers it; the prompt goes when the deal closes or after 2 minutes.
  - On a broker's crew screen, click **Lists...**. Expected: the window opens; typing filters the items; Add, +, −
    and Remove change the list (check with `/hh want`).
- [ ] **Chat from a client.**
  - Type `/hh broker`, `/hh want steel plate 500`, `/hh sell gold keep 100` and `/hh deal no`, while aiming at a
    base and while in a squad.
  - Expected: each gets a sensible reply.
- [ ] **Wages and the ledger.**
  - Hire a crew member. Expected: the contract costs half the old price.
  - Wait for a new day (2 hours by default; a shorter sun rotation in the world's settings speeds this up).
    Expected: the faction's balance drops by the day's wages, and a crew member radios yesterday's ledger.
  - Open a crew screen. Expected: the detail line shows morale, pay, holdings and experience, and fits; **Ledger**
    and **Memorial** open windows. `/hh ledger` matches.
  - Empty the faction's account before a payday. Expected: the wage is owed (shown on the crew screen), morale drops,
    and the next payday with money pays the owed wage first.
- [ ] **Crew spending their own money.**
  - Post a crew member at a base with no medkits in its stores, near a friendly station that sells them.
    Expected: within a minute or two it buys itself a medkit ("Bought myself ..."), and its holdings drop.
  - Leave it on free time with money and nothing to save for. Expected: it buys coffee or cola and has one on a break.
- [ ] **Morale, notice and promotion.** (Long; spread over several sessions.)
  - Keep a crew member unpaid for several days. Expected: grumbling lines, then notice, then it quits the next day;
    paying in time takes the notice back.
  - Let an Apprentice engineer work 10 days with money. Expected: it buys the Enhanced welder and grinder, then asks
    for promotion with a prompt; Yes promotes it, No makes it ask again in 3 days.

## Session 4: squads and fights (deaths feed morale)

- [ ] **A death.** (Can be combined with the fights below.)
  - Let a squad member be killed. Expected: a squadmate says so on the radio; the **Memorial** lists them; for a few
    days crewmates mention them in free time.
- [ ] **A squad behind you.**
  - Take two Mercenaries into your squad.
  - Expected: they follow in formation through doors, stairs and ladders.
  - Try the order keys (see `/hh keys`) and the attack aim from first person, third person and a seat.
- [ ] **A real fight.**
  - Let pirates attack a base with posted guards and turrets.
  - Expected: the guards fight, the medic stays back, and hurt crew fall back.
- [ ] **A death.**
  - Let one crew member die.
  - Expected: it leaves the roster and faction, and its post is freed.
- [ ] **Boarding.**
  - Board your ship with the squad and fly.
  - Expected: they take passenger seats and beds, never the cockpit, and get out when you do.

## Session 5: pilots, field jobs, farming (lower risk)

- [ ] **Pilot.**
  - Use the pilot panel and `/hh fly` to a marker in a ship and a rover on a real planet.
  - Expected: it handles slopes and turns, and arrives.
- [ ] **Miner.**
  - Post a Prospector at a rover refinery on a real planet.
  - Expected: it digs, and hauls the ore into cargo.
- [ ] **Farmer.**
  - Use plots in an airtight room, with two farmers sharing plots.
  - Expected: a Food Processor makes the seeds they queued, and growth holds through a save and reload.
- [ ] **Wild bushes.**
  - Take a squad Farmer on an Earth-like planet and `/hh forage` near bushes.
  - Expected: it picks them.
- [ ] **Escort.**
  - Use **Lead my escort** on a Sergeant, on a real ship.
  - Expected: the perimeter and close guard look right while you walk and run.

## Session 6: other mods (one world per mod, after the sessions above)

- [ ] **iSurvival** (3362875472).
  - Play a few in-game days with posted crew and meals in the stores.
  - Expected: crew say "thirsty" and "tired", eat for their lowest food group, and sleep in a cryopod or a block
    named bed or cryo. Nobody eats into a full stomach.
  - With wages on, expected: crew buying their own kit pick food for their lowest group, not just the biggest pack.
- [ ] **Water Mod** (2200451495).
  - Post a helmetless crew member on a shore base.
  - Expected: it keeps its head out of the water, and nobody walks deeper than is safe. A helmetless crew member
    caught under water with no air near stands by and comes back on land.
- [ ] **AiEnabled** (2596208372).
  - Build an allied AiEnabled helper next to posted crew.
  - Expected: crew greet it, it waves back, and the medic treats it when it is hurt.
- [ ] **Living Crews** (3842780236) **and Controllable Crew** (3844192416).
  - Put their bots near your crew.
  - Expected: our crew greet them with one-sided lines, and the medic and quartermaster look after the allied ones.
- [ ] **Another mod's bot definition.** Set a tier's `BotSubtype` to another mod's bot definition in Settings.xml.
  - Expected: hires of that tier spawn the model the crew screen shows.
