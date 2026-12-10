# RPG-style crew and players (research, 2026-12-10)

The question (user, 2026-12-10): how far Space Engineers allows character progression and customization for crew and
for players, and how much work a full RPG would be. Game code: decompiled 1.211.017 (`~/.se-dev/game-code`). Workshop
survey: 2026-12-10, from item details only (the MCP returns no comments, so "working today" rests on update dates and
subscriber counts). The idea in the plan: `.claude/docs/crew-roles-plan.md`, "RPG-style crew".

## What the game already has

- **Survival Buffs** (1.207; world option `EnableSurvivalBuffs`, on by default, off in creative). Five component
  types on the player's character container (`EntityContainers.sbc:106-111`, `129-134`), defined in
  `EntityComponents.sbc:3974-4070`:
  - MaxHealth 100 to 150, Welding and Grinding speed ×1.0 to ×1.5, Movement speed ×1.0 to ×1.2, Oxygen use ×1.0 to
    ×0.5;
  - one level per 2,700 s alive (`ProgressionTime`), checked every 100 frames on the server
    (`MySurvivalBuffsProgression.UpdateAfterSimulation100`); progress stops while the player is offline; death resets
    everything.
  - **The tables are data.** `MaxLevel` is the length of the definition's `StatValuePerLevel` minus one
    (`MySurvivalBuffBase.cs:59-68`), so a mod can define its own buff subtypes with longer tables and other ranges,
    and attach them to its own character containers.
  - **Levels can be set from a mod script.** `IMySurvivalBuff.Level` is settable (ModAPI, `Sandbox.Common`), and so is
    `ProgressionTime`. The level is a `Sync<int>` from the server, and `ApplyBuff` runs on every machine when it
    changes (`MySurvivalBuffBase.cs:42,102,171`), so movement speed set this way is safe in multiplayer.
  - **The MaxHealth buff writes an absolute maximum** (`MyMaxHealthBuff.ApplyBuff`): on our 150 and 200 health suits
    the vanilla table would overwrite their health. Our containers carry no buffs today; an RPG layer would need its
    own tables per suit.
  - Only these five types exist. A new kind of buff is new C# (a component class in a plugin).
- **Research** (`MySessionComponentResearch`): block unlocks per identity, synced. `UnlockResearchDirect`,
  `LockResearch` and `CanUse` exist, but the class is not on the mod whitelist: plugin only.
- **Food effects:** consumables carry timed stat changes in data (`PhysicalItems_Food.sbc`). Already used by Survival.
- **Wardrobe:** the medical room lets players pick any character definition marked `UsableByPlayer` and `Public`,
  with a colour. Mods add characters in data.
- **Skins:** asset modifiers per body part. Steam-inventory gated for players (`MyAssetModifierComponent`), ungated
  for NPCs (`MyNpcAssetModifierComponent`, already used for crew looks; `.claude/docs/crew-skins-research.md`).
- **Nothing else:** no experience, levels, perks, classes, equipment slots or armour items. Reputation is per player
  and faction (ModAPI), and achievements are Steam's.

## Levers, by who can pull them

| Want | Mechanism | Data | Mod script | Plugin |
|---|---|---|---|---|
| Max health | buff table, or `MyEntityStat.SetMaxValue` (synced) | yes | yes | yes |
| Move speed up | Movement buff level; `MyCharacter.MovementSpeedMultiplier` | table | via buff level | field, but client prediction must match |
| Move speed down | `IMyCharacter.SetCharacterSpeedDebuff` (−1..0, only with hunger on) | | yes | yes |
| Weld and grind speed | Welding and Grinding buff levels | table | via buff level | yes |
| Oxygen use | Oxygen buff level | table | via buff level | yes |
| Damage resistance | `IMyCharacter.CharacterGeneralDamageModifier` (saved); `RegisterBeforeDamageHandler` by damage type and attacker | | yes | yes |
| Carry capacity | `MyInventory.MaxVolume` setter (client UI refresh unchecked) | | yes | yes |
| New stats (morale, stamina, skill points) | `Stats.sbc` plus a `MyStatLogic` script named in the stat component; server-run, synced, HUD bar by `GuiDef` or `IMyHudStat` | yes | yes | yes |
| Jetpack thrust and fuel, tank sizes, sprint, jump, crouch | definition only | new suit | no | `ChangeModelAndColor` to another suit, or Harmony per character |
| Drill speed and yield | item definition plus a world multiplier | new item | no | Harmony |
| Bot aim | `MyHumanoidBotDefinition.AdditionalAimErrorAngle` per bot definition | per tier | no | per bot |
| Block unlocks | research per identity | groups | no | yes |
| Model or outfit change | `MyCharacter.ChangeModelAndColor` keeps identity, position and stat ratios, and re-inits inventory from the saved builder | | no (not ModAPI, `MyCharacter` not whitelisted) | yes, for bots too (unchecked: whether `EntityId` stays) |
| Screens | mission screen, notifications, chat, terminal controls, Rich HUD (ours) | | yes | full `MyGuiScreen` |

What our crew do through the plugin's own actions has no engine limit at all: cooking time, growth and yield,
forage, haggling, trips per run, medkits, healing and morale are our code. Most crew "skills" are numbers we already
own, and the tiers already set them.

## Workshop prior art (2026-12-10)

- **Nobody does XP, levels, skill trees, classes or attribute points**, for players or for bots. Searches for RPG,
  perks and levels found launchers and old test worlds. SkillTree (3795190769, 2 subscribers, no description) is
  unproven.
- **Closest:** Scientific Progress (3665099597, 1.5k, 2026-08): gathering science unlocks blocks, player buffs and
  credits, with a Text HUD progress screen.
- **Suits as classes:** Sektan's suits (Worker 647256866 and others, 2021-22) and More engineer characters
  (2028943594, 10k, 2025-09): static stats chosen at the medical room.
- **Suit items:** Suit Up! (3347558402, 2.4k, 2025-04, beta, not multiplayer, clashes with AiEnabled); Space Suit
  Powerbank (3365172783, 12k, 2026-04); Character Shield (3549360097, 2025-09); Custom Suits Mod (3105594016, 11k,
  cosmetic parts).
- **Block tech trees:** Block Progression (2260878270), AQD Vanilla Tech Tree (2307652535), Vanilla Research Tree
  Reworked (3587393284), Progression Overhaul (3791431073). Blocks only.
- **Crew mods** (AiEnabled, Controllable Crew, Living Crews, Crew Enabled, MyCrew): roles at most, no growth.
- **Plugins:** PluginHub and MagnetarHub have only cosmetic and comfort character plugins.

## Hardest limits

1. Jetpack, tanks, sprint and jump are per definition. Per character they need a suit swap (plugin) or Harmony
   patches. Players run their movement on their own client, so a speed change outside the buff system needs the
   client plugin on every player's machine, not only Magnetar on the server.
2. The buff system is the only multiplayer-safe speed and tool-speed lever, and it needs `EnableSurvivalBuffs` on.
   It has five fixed kinds. To drive it from experience, the RPG sets `ProgressionTime` out of reach and sets
   `Level` itself; that replaces Keen's time-alive buffs for whoever takes part.
3. No equipment slots. Gear is what a character carries (tools, kits) plus the suit it wears. Armour is a damage
   modifier, not an item.
4. A mod gets no screens of its own; Rich HUD carries any skills or character screen.
5. Research unlocks are plugin only.

## How much work

- **A. Crew RPG on the levers above** (the plan's idea): starting stats, skills and affinities per hire, experience
  spent on skills, gear and suits, models within a kind. Skills drive our own action numbers, damage modifier,
  carry, health and buff tables per suit; outfits change through `ChangeModelAndColor` in the plugin. Large but
  contained: a new `Core` model (stats, skills, growth caps, costs) replacing tiers inside each role, record and
  assignment fields, the hire offer and crew screen, plugin actions reading skills, and suit-swap scenarios. Wages,
  experience and promotion (Phase 15) are the start. Roughly the size of two or three earlier phases.
- **B. Players on the same model (lite):** players earn experience from what the server sees (kills, welds and
  grinds through damage and build events, deliveries, contracts, survival time) and spend it on the buff levels,
  damage resistance, carry and research unlocks, with a Rich HUD character screen. Mod plus server plugin; needs
  Survival Buffs on; replaces Keen's time buffs for players who opt in. Large: new sources of experience, balance,
  multiplayer saving per Steam id, and a UI. About as big as A.
- **C. A full RPG:** equipment slots, per-character jetpack and suit stats, perks that change mechanics, classes,
  quests and dialogue. Needs Harmony patches across movement, jetpack, oxygen and tools, with the client plugin on
  every player's machine for movement, plus new UI. Very large and fragile across game updates; much of it fights
  the engine rather than using it.

Unchecked, for a scenario before building: buff levels on a bot body (whether progression runs for a bot's player
id, and whether buffs apply with the world option off), `ChangeModelAndColor` on a crew bot (id, inventory, tools),
and whether a client sees a changed `MaxVolume`.
