# Crew skins and character mods (research, 2026-11-27)

Built the same day (DESIGN.md "Crew looks"). User decisions: a rolled skin set per tier, kept on the record; other
mods as soft dependencies (More engineer characters, Male/Female character variety), downloaded for the scenarios;
the variety faces get skins through an added component, other mods' suits keep their own look. Game code:
decompiled 1.211 (`~/.se-dev/game-code`).

## Vanilla skins on bots

- **Skins are asset modifiers**: `MyObjectBuilder_AssetModifierDefinition` in `Content/Data/AssetModifiers/AssetModifiers.sbc`,
  texture swaps on the standard astronaut's materials (Gear, Cloth, Arms, RightArm, Head, Spacesuit_hood, Backpack,
  Emissive). 50 character sets, each `<Set>_Suit/_Helmet/_Gloves/_Boots` (Robot and Shark: helmet only), plus tool
  skins `<Set>_AutomaticRifle/_Welder/_Grinder/_HandDrill`.
- **Players** wear them through `MyAssetModifierComponent`, which checks the Steam inventory (`checkData`,
  `MyGameService.CheckItemData`): that is the Unknown Signal / DLC unlock.
- **NPCs** use `MyNpcAssetModifierComponent` (in every NPC character container, ours included):
  `TryAddAssetModifier(subtypeId)` on the server, synced to all clients, saved with the character and re-applied on
  load. **No ownership check**: Keen's own NPC factions wear Veteran, Miner, Racing, Robot, Prisoner, Aviator and
  others (`FactionTypes.sbc` `<Skins>`, applied by `MyBotLoadout.ApplyFactionSkin` from `MyBotSpawner.ApplyPlan`).
- **Our crew get none today**: `SpawnBot` with the player's faction finds no `<Skins>` for a player faction and logs
  "NPC spawned for faction '…' with no <Skins> configured" once per tag.
- **Mods may call it**: `MySpaceGameDefaultIlChecker.cs:140` whitelists the whole `Sandbox.Game.EntityComponents`
  namespace (via `MyEntityStatComponent`), and `Sandbox.Definitions` for listing skins. No plugin needed.
- **Limits**: `TryAddAssetModifier` only adds (no remove), so pick once per body, at spawn; it needs the entity in
  scene. A skin only shows on models that use the astronaut's material names: our `HH_Armored`/`HH_Heavy` copies
  and all three mods' meshes do (names found in their .mwm files). Tool skins on a bot's gun: not researched.
- **Players' models lack the component**: player and mod character containers carry `AssetModifierComponent` (the
  Steam-checked one), not the NPC one. Added at runtime, a component is rebuilt at load and on clients only if a
  component definition exists for its saved subtype ("Default"), so the mod ships one.

## The three mods (downloaded 2026-11-27)
- Model names differ from SubtypeIds: "Male Astronaut 1".."6" (`Astronaut_Male1`), "Female Astronaut 1".."6",
  "Combat Engineer"/"Female Combat Engineer" (`Fighter_Astronaut`, 200 health), "Next Gen Engineer" (200),
  "Builder Astronaut" (`High_Capacity_Astronaut`), "Explorer Astronaut", each with a "Female ..." version.
- Female character variety sets no `Gender` (the game then says Male) and redefines vanilla `Default_Astronaut_Female`.
  Male character variety adds `Astronaut_Nosuit` with NeedsOxygen (helmet open): not for crew.

## Character mods (Workshop, checked 2026-11-27)

| Mod | Id | Subs | Updated | Fit |
|---|---|---|---|---|
| More engineer characters (Chipstix213) | 2028943594 | 10.3k | 2025-09 | Fighter and NextGen 200 health (Warden/Elite bands); Builder (Engineer), Explorer (Quartermaster/Pilot) 100 |
| GFA - Imperial Characters (Chipstix213) | 3237091788 | 1.7k | 2026-05 | TIE pilot, vanilla stats: Pilot |
| No Suits (Chipstix213) | 2269671355 | 11.3k | 2026-06 | no helmet or jetpack: helmetless models start with the helmet open, so bots would choke in vacuum; not usable |
| Female Armor "Tungsten" | 454075333 | 67k | 2025-09 | female only, custom skeleton, CC BY-ND |
| Star wars characters (Chipstix213) | 2059981473 | 6.8k | 2021-01 | B1 droid, clone trooper; fails "recent update"; author notes animation issues |
| Heavy Combat Suit (Hyperforce) | 3838057209 | 45 | 2026-11 | scripted damage reduction (max health stays 100); too new and unpopular |
| S - Battle/Worker/Pilot Suit (Sektan) | 688819658, 647256866, 685986346 | 25k/12.6k/10.3k | 2022-02 | themed per role; fail "recent update" |

- Recent comments could not be read (Steam returned 429); check them before choosing.
- Their models already appear in the crew screen when loaded (`ModelCatalog` reads every character definition).
- Chipstix213's pages ask not to re-upload; marking them as dependencies is fine.
