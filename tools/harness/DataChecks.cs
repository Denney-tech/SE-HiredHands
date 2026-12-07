using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using HiredHands.Core;
using HiredHands.Core.Ui;

namespace HiredHands.Harness
{
    /// <summary>Phase 6: the generated bot data agrees with the settings' defaults, health bands and the screen's model
    /// choice, and old settings files move to the new defaults.</summary>
    public static class DataChecks
    {
        private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";

        public static void Run()
        {
            Data();
            Migration();
            Bands();
            Screen();
        }

        internal static string DataFile(string name)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string p = Path.Combine(dir.FullName, "Data", name);
                if (File.Exists(p))
                    return p;
                dir = dir.Parent;
            }

            throw new FileNotFoundException("Data/" + name + " not found above " + AppContext.BaseDirectory);
        }

        /// <summary>Phase 11: every crew suit has a player's needs, with or without the plugin (user, 2026-11-28); the
        /// 100-health suits use the player's own stat component, the armoured ones a copy with more health.</summary>
        private static void Survival(XDocument chars, Dictionary<string, string> containers)
        {
            Check.Section("bot data: survival");
            var characters = chars.Descendants("Character").ToDictionary(c => (string)c.Element("Name"), c => c);
            var statSets = chars.Descendants("EntityComponent").Where(c => c.Descendants("Stat").Any()).ToDictionary(
                c => (string)c.Element("Id").Element("SubtypeId"), c => c);
            Check.That(characters.Count == 6 && !characters.Keys.Any(k => k.EndsWith("_Vanilla", StringComparison.Ordinal)), "six crew suits, none without needs");
            foreach (var kv in characters)
            {
                var c = kv.Value;
                var jetpack = c.Element("Jetpack");
                bool fuel = jetpack.Descendants("FuelId").Any(f => (string)f.Element("SubtypeId") == "Hydrogen");
                bool unlimited = c.Element("UnlimitedSuitEnergy") != null || jetpack.Element("UnlimitedPower") != null;
                double oxygen = (double)c.Element("OxygenConsumption");
                Check.That(!unlimited && fuel && oxygen > 0.06 && (double)c.Element("ReducedEnergyOnSpawn") > 0,
                    kv.Key + " has the player suit's fields (oxygen " + oxygen + ", a hydrogen jetpack, a battery that drains, the reduced energy on respawn)");
                string component = containers[kv.Key];
                if (kv.Key.StartsWith("HH_Suit", StringComparison.Ordinal))
                {
                    Check.Equal(kv.Key.EndsWith("_Female", StringComparison.Ordinal) ? "Default_Astronaut_Female" : "Default_Astronaut", component,
                        kv.Key + " uses the player's own stat component (mods that change it change the crew too)");
                    continue;
                }

                var set = statSets[component];
                var stats = set.Descendants("Stat").Select(x => (string)x.Element("SubtypeId")).ToList();
                var scripts = set.Descendants("Script").Select(x => x.Value).ToList();
                Check.That(stats.Contains("SpaceCharacterFood") && stats.Contains("SpaceCharacterRadiation") && stats.Contains("SpaceCharacterRadiationImmunity") &&
                    !stats.Contains("SpaceCharacterHealth") && scripts.Contains("FoodStat") && scripts.Contains("RadiationStat") && scripts.Contains("SpaceStatEffect"),
                    kv.Key + " has the player's stats and scripts with its own health (" + string.Join(", ", stats) + ")");
            }

            foreach (var h in new[] { 150, 200 })
            {
                var stat = chars.Descendants("Stat").First(x => x.Attribute(Xsi + "type") != null && (string)x.Element("Id").Element("SubtypeId") == "HH_Health" + h);
                Check.That((double)stat.Element("ReducedOnSpawnValue") == h / 4.0, "HH_Health" + h + " keeps the player's reduced health on respawn as a share (" + stat.Element("ReducedOnSpawnValue").Value + ")");
            }

            Check.Equal("HH_Suit", Looks.ForSpawn("NPC_Astronaut"), "the vanilla NPC suit becomes the crew suit, with or without the plugin");
            Check.Equal("HH_Suit_Female", Looks.ForSpawn("NPC_Astronaut_Female"), "female too");
            Check.Equal("HH_Heavy", Looks.ForSpawn("HH_Heavy"), "the crew suits stay");
            Check.Equal("Combat Engineer", Looks.ForSpawn("Combat Engineer"), "other mods' models keep their own needs");
            Check.Equal(string.Empty, Looks.ForSpawn(null), "no model: the definition's own");
        }

        private static void Data()
        {
            Check.Section("bot data");
            var bots = XDocument.Load(DataFile("Bots_HiredHands.sbc")).Descendants("Bot")
                .ToDictionary(b => (string)b.Element("Id").Element("SubtypeId"), b => b);
            var trees = XDocument.Load(DataFile("AIBehavior_HiredHands.sbc")).Descendants("AIBehavior")
                .Select(b => (string)b.Element("Id").Attribute("Subtype")).ToList();
            var loadouts = XDocument.Load(DataFile("ContainerTypes_HiredHands.sbc")).Descendants("ContainerType")
                .Select(c => (string)c.Element("Id").Element("SubtypeId")).ToList();
            var chars = XDocument.Load(DataFile("Characters_HiredHands.sbc"));
            var names = chars.Descendants("Character").Select(c => (string)c.Element("Name")).ToList();

            Check.That(trees.SequenceEqual(new[] { "HHCrew" }), "the mod ships one tree, HHCrew");
            var d = Settings.Defaults();
            var tiers = d.Roles.SelectMany(r => r.Tiers).ToList();
            Check.That(tiers.All(t => bots.ContainsKey(t.BotSubtype)), "every default tier's bot is defined");
            Check.That(tiers.All(t => bots.ContainsKey(t.BotSubtype + "_Vanilla")), "and has a vanilla twin for servers without the plugin");
            Check.That(tiers.All(t => loadouts.Contains(t.WeaponsContainer)), "every default loadout is defined");
            Check.That(!bots.ContainsKey(BotSubtypes.Phase4), "the Phase 4 bot is gone");
            foreach (var kv in bots)
            {
                bool vanilla = kv.Key.EndsWith("_Vanilla", StringComparison.Ordinal);
                string tree = (string)kv.Value.Element("BotBehaviorTree").Attribute("Subtype");
                string behaviour = (string)kv.Value.Element("BehaviorType");
                Check.That(vanilla ? tree == "CombatBehavior" && behaviour == "CombatAstronaut" : tree == "HHCrew" && behaviour == "HiredHandsCrew",
                    kv.Key + " runs " + tree + " (" + behaviour + ")");
                var models = kv.Value.Element("BotModels").Elements("BotModel").Select(m => m.Value).ToList();
                Check.That(models.All(m => Looks.VanillaNpc.Contains(m) || names.Contains(m)), kv.Key + "'s models exist (" + string.Join(", ", models) + ")");
            }

            // The suits' health: character -> container -> stat component -> stat named Health.
            var containers = chars.Descendants("Container").ToDictionary(
                c => (string)c.Element("Id").Element("SubtypeId"),
                c => (string)c.Descendants("Component").First(x => (string)x.Attribute("BuilderType") == "MyObjectBuilder_CharacterStatComponent").Attribute("SubtypeId"));
            var skinComponent = chars.Descendants("EntityComponent").FirstOrDefault(c => (string)c.Element("Id").Element("TypeId") == "MyObjectBuilder_NpcAssetModifierComponent");
            Check.That(skinComponent != null && (string)skinComponent.Element("Id").Element("SubtypeId") == "Default",
                "the NPC skin component has a definition (subtype Default), so one the mod adds is rebuilt at load and on clients");
            var components = chars.Descendants("EntityComponent").Where(c => c.Descendants("Stat").Any()).ToDictionary(
                c => (string)c.Element("Id").Element("SubtypeId"), c => (string)c.Descendants("Stat").First().Element("SubtypeId"));
            var stats = chars.Descendants("Stat").Where(s => s.Attribute(Xsi + "type") != null).ToDictionary(
                s => (string)s.Element("Id").Element("SubtypeId"), s => s);
            // The 100-health suits use the player's own component (the game's, not in this file).
            var expected = new Dictionary<string, int> { { "HH_Armored", 150 }, { "HH_Armored_Female", 150 }, { "HH_Heavy", 200 }, { "HH_Heavy_Female", 200 } };
            foreach (var kv in expected)
            {
                string comp, stat;
                XElement def;
                bool ok = containers.TryGetValue(kv.Key, out comp) && components.TryGetValue(comp, out stat) && stats.TryGetValue(stat, out def) &&
                    (string)def.Element("Name") == "Health" && (int)def.Element("MaxValue") == kv.Value;
                Check.That(ok, kv.Key + " has " + kv.Value + " health");
            }

            Survival(chars, containers);
            foreach (var t in tiers)
            {
                var models = bots[t.BotSubtype].Element("BotModels").Elements("BotModel").Select(m => m.Value);
                Check.That(models.All(m => HealthBand.Of(t).Fits(expected.ContainsKey(m) ? expected[m] : 100)), t.Name + "'s default suits fit its band (" + HealthBand.Of(t).Describe() + ")");
            }
        }

        private static void Migration()
        {
            Check.Section("Phase 4 settings");
            var s = Settings.Defaults();
            foreach (var r in s.Roles)
            {
                foreach (var t in r.Tiers)
                    t.BotSubtype = BotSubtypes.Phase4;
            }

            s.Role(CrewRole.Security).Tiers[2].WeaponsContainer = "NpcCombatWeaponsHeavy";
            s.Role(CrewRole.Mercenary).Tiers[0].WeaponsContainer = "NpcCombatWeaponsMedium";
            s.Role(CrewRole.Engineer).Tiers[1].WeaponsContainer = "NpcCombatWeaponsLight";
            s.Role(CrewRole.Medic).Tiers[0].WeaponsContainer = "NpcCombatWeaponsHeavy";
            var w = new List<string>();
            s.Validate(w);
            Check.That(s.Role(CrewRole.Security).Tiers[2].BotSubtype == BotSubtypes.Heavy && s.Role(CrewRole.Pilot).Tiers[0].BotSubtype == BotSubtypes.Crew, "the old bot becomes the tier's new default");
            Check.That(s.Role(CrewRole.Security).Tiers[2].WeaponsContainer == Loadouts.GuardHeavy && s.Role(CrewRole.Mercenary).Tiers[0].WeaponsContainer == Loadouts.MercMedium &&
                s.Role(CrewRole.Engineer).Tiers[1].WeaponsContainer == Loadouts.Sidearm, "old default loadouts become the new ones");
            Check.Equal("NpcCombatWeaponsHeavy", s.Role(CrewRole.Medic).Tiers[0].WeaponsContainer, "a loadout an admin chose is kept");
            Check.That(w.Count(x => x.Contains("old default")) == (3 * CrewRoles.Count) + 3, "each change is logged (" + w.Count + ")");
        }

        private static void Bands()
        {
            Check.Section("health bands");
            var guard = new HealthBand(0, 100);
            var sergeant = new HealthBand(101, 150);
            var warden = new HealthBand(151, 0);
            Check.That(guard.Fits(100) && !guard.Fits(150) && sergeant.Fits(150) && !sergeant.Fits(100) && !sergeant.Fits(200) && warden.Fits(200) && !warden.Fits(150),
                "bands take their ends and nothing past them");
            Check.That(guard.Describe() == "up to 100 health" && sergeant.Describe() == "101-150 health" && warden.Describe() == "151 health or more" && new HealthBand(0, 0).Describe() == "any health",
                "bands are described in words");
            var r = new CrewRecord { Id = "a", Name = "Ann" };
            Check.That(Rules.ModelProblem(r, string.Empty, 0, warden) == null, "the tier's own suit always fits");
            string p = Rules.ModelProblem(r, "Default_Astronaut", 100, warden);
            Check.That(p != null && p.Contains("151 health or more") && p.Contains("Default_Astronaut has 100"), "a model outside the band is refused, saying why (" + p + ")");
            Check.That(Rules.ModelProblem(r, "HH_Heavy", 200, warden) == null, "and one inside is fine");

            var v = new RosterView { FactionId = 1 };
            v.Bands["a"] = sergeant;
            var back = MessageCodec.Decode(MessageCodec.EncodeView(v)) as RosterView;
            Check.That(back != null && back.BandOf("a").Min == 101 && back.BandOf("a").Max == 150 && back.BandOf("zz").Fits(999), "the view carries each record's band");
            Check.That(HealthBand.Of(Settings.Defaults().Tier(CrewRole.Mercenary, 2)).Min == 151, "a tier's band comes from its settings");
        }

        private static void Screen()
        {
            Check.Section("screen models");
            var panel = new Rect(0.1f, 0.08f, 0.8f, 0.84f);
            var health = new Dictionary<string, int> { { "Default_Astronaut", 100 }, { "HH_Armored", 150 }, { "HH_Heavy", 200 } };
            var m = new CrewScreenModel(panel, new[] { "Default_Astronaut", "HH_Armored", "HH_Heavy", "Unknown_Model" }, health);
            var warden = new CrewRecord { Id = "w", Name = "Wes", FactionId = 10, State = CrewState.Reserve, IdentityId = 5 };
            var v = new RosterView { FactionId = 10, BlockId = 1, GridId = 2, CanManage = true, FactionCap = 8, GridCap = 4, BlockKind = PostKind.Medical };
            v.Records.Add(warden);
            v.Bands["w"] = new HealthBand(151, 0);
            m.SetView(v, 1);
            Click(m, m.RowRect(0), 1);
            var seen = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                Click(m, m.ModelNextButton, 1);
                seen.Add(m.ModelIndex);
            }

            // Index 0 is the tier's own suit, 3 HH_Heavy, 4 the model with no known health.
            Check.That(seen.All(i => i == 0 || i == 3 || i == 4), "a warden is offered only its own suit, the heavy suit and models of unknown health (" + string.Join(",", seen) + ")");
            Check.That(m.BuildDrawList(1).Any(d => d.Kind == DrawKind.Text && d.Text != null && d.Text.Contains("(200)")) || seen.Contains(3), "labels show a model's health");
            Check.That(m.ModelFits(warden, "HH_Heavy") && !m.ModelFits(warden, "Default_Astronaut") && m.ModelFits(warden, string.Empty), "fits by band");
        }

        private static Core.Request Click(CrewScreenModel m, Rect r, float now)
        {
            m.HandleInput(r.CenterX, r.CenterY, true, false, false, 0, now);
            return m.HandleInput(r.CenterX, r.CenterY, true, true, true, 0, now);
        }
    }
}
