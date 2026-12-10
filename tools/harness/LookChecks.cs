using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Serialization;
using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>Crew looks: the model and skin rolled from a tier, settings lists and their migration, the record's
    /// skin, the air rule, gender for models that leave it unset, and the default skins against the game's own.</summary>
    public static class LookChecks
    {
        private const string GameContent = @"C:\Program Files (x86)\Steam\steamapps\common\SpaceEngineers\Content\Data";

        public static void Run()
        {
            Rolls();
            SettingsLists();
            Records();
            GameSkins();
        }

        private static void Rolls()
        {
            Check.Section("looks: rolls");
            var tier = new TierSettings { Models = { "A", "Missing", "B", "B" }, Skins = { "Policeman", "Gone", "none" } };
            var rng = new Random(7);
            var models = new Dictionary<string, int>();
            var skins = new Dictionary<string, int>();
            for (int i = 0; i < 3000; i++)
            {
                string m = Looks.RollModel(tier, x => x != "Missing", rng);
                string s = Looks.RollSkin(tier, x => x == "Policeman", rng);
                models[m] = (models.ContainsKey(m) ? models[m] : 0) + 1;
                skins[s] = (skins.ContainsKey(s) ? skins[s] : 0) + 1;
            }

            Check.That(!models.ContainsKey("Missing") && models.Keys.All(k => k == "A" || k == "B"), "only usable models are rolled (" + string.Join(",", models.Keys) + ")");
            Check.That(models["B"] > models["A"] * 1.6, "a model listed twice is twice as likely (" + models["A"] + " vs " + models["B"] + ")");
            Check.That(!skins.ContainsKey("Gone") && skins.ContainsKey("Policeman") && skins.ContainsKey(Looks.NoSkin), "missing skins are skipped, None is kept (" + string.Join(",", skins.Keys) + ")");
            Check.Equal(string.Empty, Looks.RollModel(tier, x => false, rng), "no usable model: the bot definition's own");
            Check.Equal(Looks.NoSkin, Looks.RollSkin(new TierSettings(), x => true, rng), "no skins listed: none");
            Check.That(Looks.HasSkin("Miner") && !Looks.HasSkin("None") && !Looks.HasSkin("NONE") && !Looks.HasSkin(string.Empty), "None and empty wear nothing");

            Check.Equal("Female", Looks.GenderOf("Male", "Default_Astronaut_Female"), "a female-animated model left at the default gender is Female");
            Check.Equal("Female", Looks.GenderOf(string.Empty, "Default_Astronaut_Female"), "also with no gender at all");
            Check.Equal("Male", Looks.GenderOf("Male", "Default_Astronaut"), "a male model stays Male");
            Check.Equal("Droid", Looks.GenderOf("Droid", "Default_Astronaut_Female"), "a gender a mod sets is kept");
            Check.Equal("Female", Looks.GenderOf("Male", "ModRig", @"Models\Characters\ModFemale\Body.mwm", "Pilot", null), "a mod's woman on its own controller: the model file says female");
            Check.Equal("Female", Looks.GenderOf(string.Empty, "ModRig", "Body.mwm", "Female Pilot", null), "or the name does");
            Check.Equal("Female", Looks.GenderOf("Male", "ModRig", "Body.mwm", "Ranger", new[] { "Ranger" }), "Settings' FemaleModels names the rest");
            Check.Equal("Male", Looks.GenderOf("Male", "ModRig", "Body.mwm", "Ranger", new[] { "Scout" }), "a model not listed stays Male");
            Check.Equal("Droid", Looks.GenderOf("Droid", "ModRig", "Female.mwm", "Ranger", new[] { "Ranger" }), "a gender a mod sets is never overridden");

            var r = new CrewRecord { Name = "Ann" };
            string p = Rules.AirNote(r, "Astronaut_Nosuit", true, true);
            Check.That(p != null && p.Contains("no helmet") && p.Contains("Ann"), "a model without a helmet is allowed, with a note (" + p + ")");
            Check.That(Rules.AirNote(r, "NPC_Astronaut", false, true) == null && Rules.AirNote(r, string.Empty, true, true) == null, "sealed suits and the tier's own get none");
            Check.That(Rules.AirNote(r, "Astronaut_Nosuit", true, false) == null, "nor does any model in a world without oxygen");
        }

        private static void SettingsLists()
        {
            Check.Section("looks: settings");
            var d = Settings.Defaults();
            var tiers = d.Roles.SelectMany(r => r.Tiers).ToList();
            Check.That(tiers.All(t => t.Models.Count > 0 && t.Skins.Count > 0), "every default tier has models and skins");
            Check.That(tiers.All(t => t.Models.Contains("HH_Suit") || t.Models.Contains("HH_Armored") || t.Models.Contains("HH_Heavy")),
                "every tier can dress without other mods (an NPC or HH suit is listed)");
            Check.That(d.Tier(CrewRole.Security, 2).Models.Contains("Combat Engineer") && d.Tier(CrewRole.Engineer, 0).Models.Contains("Builder Astronaut") &&
                d.Tier(CrewRole.Pilot, 0).Models.Contains("Explorer Astronaut") && d.Tier(CrewRole.Medic, 0).Models.Contains("Female Astronaut 3"),
                "mod models fill in where they fit (Combat Engineer for Wardens, Builder, Explorer, the variety faces)");
            Check.That(!d.Tier(CrewRole.Security, 1).Models.Contains("Combat Engineer") && !d.Tier(CrewRole.Security, 0).Models.Contains("Combat Engineer"),
                "200-health suits only in the tier whose band takes them");
            Check.Equal("Policeman", d.Tier(CrewRole.Security, 0).Skins[0], "a Guard wears the Policeman skin");
            Check.That(d.SkinModels.Contains("Male Astronaut 1") && d.SkinModels.Contains("Default_Astronaut") && !d.SkinModels.Contains("Combat Engineer"),
                "the variety faces and player suits take vanilla skins; More engineer suits keep their own");

            var copy = d.Tier(CrewRole.Security, 0).Clone();
            copy.Models.Add("X");
            copy.Skins.Clear();
            Check.That(!d.Tier(CrewRole.Security, 0).Models.Contains("X") && d.Tier(CrewRole.Security, 0).Skins.Count > 0, "a cloned tier has its own lists");

            // The serializer appends to lists it finds filled, so a round trip must not double them.
            var back = FromXml(ToXml(d));
            var w = new List<string>();
            back.Validate(w);
            Check.Equal(d.Tier(CrewRole.Security, 0).Models.Count, back.Tier(CrewRole.Security, 0).Models.Count, "a saved file reads back with the same models");
            Check.Equal(d.SkinModels.Count, back.SkinModels.Count, "and the same skin models");
            Check.Equal(0, w.Count, "a default file reads back with no warnings (" + string.Join(" | ", w) + ")");

            // A Phase 6 file: tiers without lists get the defaults, each with a line.
            string old = Regex.Replace(ToXml(d), @"<(Models|Skins|SkinModels)>.*?</\1>", string.Empty, RegexOptions.Singleline);
            var o = FromXml(old);
            var ow = new List<string>();
            o.Validate(ow);
            Check.That(o.Roles.SelectMany(r => r.Tiers).All(t => t.Models.Count > 0 && t.Skins.Count > 0) && o.SkinModels.Count == d.SkinModels.Count, "an older file gets the default lists");
            Check.Equal(3 * CrewRoles.Count * 2, ow.Count(x => x.Contains("using the defaults")), "each filled list is logged");

            var trimmed = Settings.Defaults();
            trimmed.Tier(CrewRole.Medic, 0).Skins = new List<string> { "  Hazmat ", string.Empty, " " };
            trimmed.Validate(null);
            Check.That(trimmed.Tier(CrewRole.Medic, 0).Skins.SequenceEqual(new[] { "Hazmat" }), "names are trimmed and blanks dropped");
        }

        private static void Records()
        {
            Check.Section("looks: records");
            var r = new CrewRecord { Id = "a", Name = "Ann", Model = "Male Astronaut 2", Skin = "Policeman" };
            var back = RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { r })).FirstOrDefault();
            Check.That(back != null && back.Skin == "Policeman" && back.Model == "Male Astronaut 2", "the record keeps its skin");
            var line = RecordCodec.WriteAll(new[] { new CrewRecord { Id = "b", Name = "Bo" } });
            var row = line.TrimEnd('\n', '\r').Split('\t');
            var older = string.Join("\t", row.Take(31));
            var olderBack = RecordCodec.ReadAll(older).FirstOrDefault();
            Check.That(olderBack != null && olderBack.Skin == string.Empty, "a record saved before skins has none rolled yet");
        }

        private static void GameSkins()
        {
            Check.Section("looks: game skins");
            string file = Path.Combine(GameContent, "AssetModifiers", "AssetModifiers.sbc");
            if (!File.Exists(file))
            {
                Console.WriteLine("  skip the game's skins: " + file + " not found");
                return;
            }

            var ids = new HashSet<string>(Regex.Matches(File.ReadAllText(file), @"<SubtypeId>(\w+)</SubtypeId>").Cast<Match>().Select(m => m.Groups[1].Value));
            var sets = Settings.Defaults().Roles.SelectMany(r => r.Tiers).SelectMany(t => t.Skins).Where(Looks.HasSkin).Distinct().ToList();
            var incomplete = sets.Where(s => !Looks.SkinParts.All(p => ids.Contains(s + p))).ToList();
            Check.That(incomplete.Count == 0, "every default skin is a full vanilla set (" + string.Join(", ", sets) + (incomplete.Count > 0 ? "; incomplete: " + string.Join(", ", incomplete) : string.Empty) + ")");
        }

        private static string ToXml(Settings s)
        {
            var w = new StringWriter();
            new XmlSerializer(typeof(Settings)).Serialize(w, s);
            return w.ToString();
        }

        private static Settings FromXml(string xml)
        {
            return (Settings)new XmlSerializer(typeof(Settings)).Deserialize(new StringReader(xml));
        }
    }
}
