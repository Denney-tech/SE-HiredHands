using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>The radio line sets: the mod's own RadioLines.xml, matching by role, gender and model, Replace sets,
    /// listener lines, and what a bad file from another mod gets.</summary>
    public static class RadioLineChecks
    {
        private static readonly string[] WorkEvents =
        {
            "healed", "fetched", "queued", "deposited", "inventory-full", "target-down", "repaired", "placed", "out-of-parts",
            "waiting-for-materials", "not-researched", "no-welder", "weld-blocked", "cannot-place", "treated", "out-of-medkits", "supplied", "out-of-supplies",
            "squad-joined", "order-follow", "order-hold", "order-attack", "order-attack-support", "order-regroup", "squad-waiting", "squad-resumed", "squad-stood-down",
            "escort-formed", "escort-recruited", "escort-split", "escort-takeover", "escort-leaderless", "escort-contact",
            "flight-start", "flight-arrived", "flight-stopped", "flight-stuck", "flight-aborted", "vehicle-rush", "vehicle-patrol", "vehicle-cover",
            "order-mine", "order-salvage", "order-explore", "order-forage", "hauled", "no-cargo", "no-ore", "low-power", "salvaged", "scout-ore", "scout-wreck", "scout-threat",
            "hungry", "thirsty", "tired", "low-oxygen", "short-of-air", "staying-aboard", "sealing", "no-air-standby", "back-with-air", "othercrew-lc", "othercrew-cc", "othercrew-ae", "othercrew-bot", "low-hydrogen", "irradiated", "sheltering", "recovered", "nowhere-to-recover", "resupplied", "falling-back", "starving",
            "recharged", "refilled", "cooked", "no-ingredients", "harvested", "crops-died", "thirsty-crops", "no-seeds", "foraged", "hunted", "nothing-to-forage",
            "deal-tip", "deal-offer", "bought", "sold", "contract-taken", "contract-done", "deal-arranged", "no-funds", "deal-declined",
            "ordered", "delivered", "no-station", "no-room",
            "ledger-summary", "giving-notice", "staying", "quitting", "raise-asked", "promoted", "raise-refused", "remember", "crew-lost", "bought-own",
        };

        public static void Run()
        {
            Check.Section("radio lines");
            var warnings = new List<string>();
            var file = Load(File.ReadAllText(OwnFile()));
            var own = new RadioCatalog();
            int sets = own.Add(file, "Hired Hands", warnings);
            Check.That(sets == file.Sets.Count + file.Conversations.Count && warnings.Count == 0, "the mod's own RadioLines.xml loads without warnings (" + string.Join(" | ", warnings) + ")");
            Check.That(own.ConversationCount >= 20, "it has free-time conversations (" + own.ConversationCount + ")");
            var talkLines = file.Conversations.SelectMany(c => c.Lines).ToList();
            Check.That(talkLines.All(l => l.Text.Length > 0 && l.Text.Length <= 70), "every conversation line is 1-70 characters");
            var anyone = new List<RadioSpeaker> { new RadioSpeaker { Name = "Ada", Role = CrewRole.Security, Gender = "Female" }, new RadioSpeaker { Name = "Ben", Role = CrewRole.Security, Gender = "Male" } };
            var talk = own.Converse(anyone, 0, 0);
            Check.That(talk != null && talk.All(l => !l.Text.Contains("{0}")), "two guards can hold a conversation, every name filled in");
            Check.That(own.LineCount >= 250, "it has the built-in lines (" + own.LineCount + ")");
            var all = file.Sets.SelectMany(x => x.Lines).ToList();
            Check.That(all.All(l => l.Text.Length > 0 && l.Text.Length <= 70), "every built-in line is 1-70 characters");
            Check.That(all.All(l => l.Event == RadioLines.Greeted || l.Event == RadioLines.Banter || WorkEvents.Contains(l.Event)), "every built-in line answers an event the plugin sends");
            Check.That(all.Where(l => l.Event == RadioLines.Banter).All(l => !l.Text.Contains("{0}")), "banter has no detail");

            Kinds(own);
            Roles(own);
            Genders(own);
            Mods(own);
            BadFiles();

            var e = PluginProtocol.Parse(PluginProtocol.Event(-5, "greeted", "Ada", "Female"));
            Check.That(e.Kind == PluginMessageKind.Event && e.Detail == "Ada" && e.Listener == "Female", "a greeting event carries the player's gender");
            var old = PluginProtocol.Parse(PluginProtocol.Event(-5, "repaired", "Door"));
            Check.That(old.Detail == "Door" && old.Listener == string.Empty, "other events carry none");
        }

        private static void Kinds(RadioCatalog own)
        {
            Check.Equal(RadioKind.Greeting, own.KindOf("greeted"), "a greeting falls under ChatGreetings");
            Check.Equal(RadioKind.Banter, own.KindOf("banter"), "banter under ChatBanter");
            Check.That(WorkEvents.All(n => own.KindOf(n) == RadioKind.WorkReport), "job reports under ChatWorkReports");
            Check.That(new[] { "emoted", "teleported", "at-post", "lying-down", "no-pose", string.Empty, null }.All(n => own.KindOf(n) == RadioKind.None), "moves, poses and internal reports aren't said");
            var s = Settings.Defaults();
            Check.That(RadioLines.IsOn(s, RadioKind.Greeting) && RadioLines.IsOn(s, RadioKind.Banter) && RadioLines.IsOn(s, RadioKind.WorkReport) && !RadioLines.IsOn(s, RadioKind.None),
                "every kind is on by default");
            s.ChatWorkReports = false;
            Check.That(!RadioLines.IsOn(s, RadioKind.WorkReport) && RadioLines.IsOn(s, RadioKind.Greeting), "each kind has its own switch");
        }

        private static void Roles(RadioCatalog own)
        {
            bool clean = true;
            for (int i = 0; i < CrewRoles.Count; i++)
            {
                var role = (CrewRole)i;
                foreach (string gender in new[] { "Male", "Female", "Droid", string.Empty })
                {
                    var who = Speaker(role, gender, "Default_Astronaut");
                    string g = own.Line(who, "greeted", "Ada Brandt", "Female", 0);
                    Check.That(g != null, role + " (" + (gender.Length == 0 ? "no gender" : gender) + ") has a greeting");
                    var banter = Sweep(own, who, "banter", null, null);
                    Check.That(banter.Count >= 8, role + " (" + gender + ") has its own banter (" + banter.Count + ")");
                    foreach (string e in WorkEvents.Concat(new[] { "greeted" }))
                    {
                        foreach (string line in Sweep(own, who, e, "2 Steel Plate from Cargo", "Male").Concat(Sweep(own, who, e, string.Empty, string.Empty)))
                        {
                            if (line.Contains("{") || line.Contains("}") || line.Length == 0)
                                clean = false;
                        }
                    }
                }
            }

            Check.That(clean, "no line is left with a placeholder, with or without a detail");
            var engineer = Speaker(CrewRole.Engineer, "Male", "Default_Astronaut");
            Check.That(Sweep(own, engineer, "repaired", " Steel Door ", null).Contains("Fixed the Steel Door."), "the detail fills the line, trimmed");
            Check.Equal(null, own.Line(Speaker(CrewRole.Security, "Male", "x"), "repaired", "Steel Door", null, 0), "a role says nothing about another role's job");
            var pilotFetch = Sweep(own, Speaker(CrewRole.Pilot, "Male", "x"), "fetched", "2 Medkit from Cargo", null);
            Check.That(pilotFetch.Contains("Picked up 2 Medkit from Cargo.") && !pilotFetch.Any(l => l.StartsWith("Restocked")), "shared reports use the general lines");
            var medicFetch = Sweep(own, Speaker(CrewRole.Medic, "Female", "x"), "fetched", "2 Medkit from Cargo", null);
            Check.That(medicFetch.Contains("Restocked: 2 Medkit from Cargo.") && medicFetch.Contains("Picked up 2 Medkit from Cargo."), "a role's own words join the general ones");
            var noDetail = Sweep(own, Speaker(CrewRole.Medic, "Male", "x"), "out-of-medkits", string.Empty, null);
            Check.That(noDetail.Count > 0 && noDetail.All(l => !l.Contains("{")), "without a detail only lines without one are used");
            var withDetail = Sweep(own, engineer, "fetched", "a Welder from Cargo", null);
            Check.That(withDetail.Contains("Got what I needed from the stores."), "with a detail, lines without one may still be used");
        }

        private static void Genders(RadioCatalog own)
        {
            var man = Speaker(CrewRole.Mercenary, "Male", "Default_Astronaut");
            var woman = Speaker(CrewRole.Mercenary, "Female", "Default_Astronaut_Female");
            var manBanter = Sweep(own, man, "banter", null, null);
            var womanBanter = Sweep(own, woman, "banter", null, null);
            Check.That(manBanter.Contains("Paid well, fight well. That's this man's motto.") && !manBanter.Any(l => l.Contains("woman")), "a man says the men's lines, never the women's");
            Check.That(womanBanter.Contains("Paid well, fight well. That's this woman's motto.") && !womanBanter.Any(l => l.Contains(" man's")), "a woman says the women's lines");
            var droid = Sweep(own, Speaker(CrewRole.Mercenary, "Droid", "B1_Droid"), "banter", null, null);
            Check.That(!droid.Any(l => l.Contains("man")) && droid.Count > 0, "a model of another gender says only the shared lines");

            var toWoman = Sweep(own, man, "greeted", "Ada", "Female");
            var toMan = Sweep(own, man, "greeted", "Bo", "Male");
            Check.That(toWoman.Any(l => l.Contains("ma'am")) && !toWoman.Any(l => l.Contains("sir")), "a female player is greeted as ma'am, never sir");
            Check.That(toMan.Any(l => l.Contains("sir")) && !toMan.Any(l => l.Contains("ma'am")), "a male player as sir");
            var unknown = Sweep(own, man, "greeted", "Cy", string.Empty);
            Check.That(!unknown.Any(l => l.Contains("sir") || l.Contains("ma'am")) && unknown.Count > 0, "a player of unknown gender gets neither");
            Check.That(toWoman.Any(l => l.Contains("Ada")), "greetings by name still come");
        }

        private static void Mods(RadioCatalog own)
        {
            // A droid patch mod: replaces greetings and banter for its model, adds a work line, silences "healed".
            var catalog = new RadioCatalog();
            catalog.Add(Load(File.ReadAllText(OwnFile())), "Hired Hands", null);
            var warnings = new List<string>();
            catalog.Add(Load(
                "<RadioLineFile><Sets>" +
                "<Set Name=\"B1 droids\" Replace=\"true\"><Models><Model>b1_droid</Model></Models><Lines>" +
                "<Line Event=\"greeted\" Text=\"Roger roger.\" /><Line Event=\"banter\" Text=\"Uh, sir? We're on patrol.\" />" +
                "<Line Event=\"healed\" Text=\"\" /></Lines></Set>" +
                "<Set Name=\"B1 work\"><Models><Model>B1_Droid</Model></Models><Lines><Line Event=\"repaired\" Text=\"Repairs complete, {0} is operational.\" /></Lines></Set>" +
                "<Set Name=\"Security extra\"><Roles><Role>security</Role></Roles><Lines><Line Event=\"banter\" Text=\"Extra guard line.\" /></Lines></Set>" +
                "</Sets></RadioLineFile>"), "mod Droids", warnings);
            Check.Equal(0, warnings.Count, "a well-formed mod file loads without warnings");
            var b1 = Speaker(CrewRole.Engineer, "Male", "B1_Droid");
            Check.That(Sweep(catalog, b1, "greeted", "Ada", "Female").SequenceEqual(new[] { "Roger roger." }), "a Replace set's model says only its own greeting");
            Check.That(Sweep(catalog, b1, "banter", null, null).SequenceEqual(new[] { "Uh, sir? We're on patrol." }), "and only its own banter, gendered built-ins too");
            Check.Equal(null, catalog.Line(b1, "healed", "Medical Room", null, 0), "an empty Replace line silences the event");
            var repairs = Sweep(catalog, b1, "repaired", "Door", null);
            Check.That(repairs.Contains("Repairs complete, Door is operational.") && repairs.Contains("Fixed the Door."), "a set without Replace adds to the role's lines");
            Check.That(Sweep(catalog, b1, "out-of-parts", string.Empty, null).Count > 0, "events a Replace set doesn't cover keep the built-in lines");
            var human = Speaker(CrewRole.Engineer, "Male", "Default_Astronaut");
            Check.That(!Sweep(catalog, human, "greeted", "Ada", null).Contains("Roger roger."), "other models never say the droid's lines");
            var guard = Sweep(catalog, Speaker(CrewRole.Security, "Female", "x"), "banter", null, null);
            Check.That(guard.Contains("Extra guard line.") && guard.Contains("Quiet shift so far."), "a role set from a mod joins that role's banter");
            Check.Equal(RadioKind.WorkReport, catalog.KindOf("repaired"), "kinds still come from the events");
        }

        private static void BadFiles()
        {
            var warnings = new List<string>();
            var c = new RadioCatalog();
            Check.Equal(0, c.Add(null, "mod A", warnings), "an unreadable file adds nothing");
            Check.Equal(0, c.Add(new RadioLineFile(), "mod B", warnings), "nor does an empty one");
            int added = c.Add(Load(
                "<RadioLineFile><Sets>" +
                "<Set Name=\"Bad roles\"><Roles><Role>Cook</Role></Roles><Lines><Line Event=\"banter\" Text=\"x\" /></Lines></Set>" +
                "<Set Name=\"Some good\"><Roles><Role>Medic</Role><Role>Janitor</Role></Roles><Lines>" +
                "<Line Text=\"no event\" /><Line Event=\"banter\" Text=\"{0} and {0}\" /><Line Event=\"banter\" Text=\"{1} braces\" />" +
                "<Line Event=\" banter \" Listener=\" Female \" Text=\"  Keep me.  \" /></Lines></Set>" +
                "<Set Name=\"Empty\"><Lines /></Set>" +
                "</Sets></RadioLineFile>"), "mod C", warnings);
            Check.Equal(1, added, "only the set with something usable is added");
            // A, B, Cook, the set with no real role, Janitor, the line without an event, two bad placeholders, the empty set.
            Check.Equal(9, warnings.Count, "each problem warns (" + string.Join(" | ", warnings) + ")");
            Check.That(warnings.All(w => w.StartsWith("Radio lines, mod ")), "warnings name the mod");
            var medic = Speaker(CrewRole.Medic, "Male", "x");
            Check.Equal("Keep me.", c.Line(medic, "banter", null, "female", 0), "names, events and texts are trimmed and matched in any case");
            Check.Equal(null, c.Line(medic, "banter", null, "Male", 0), "a listener line is only for that listener");
            Check.Equal(null, c.Line(Speaker(CrewRole.Pilot, "Male", "x"), "banter", null, "Female", 0), "a set keeps only its known roles");
            var longText = new string('a', 300);
            var cut = new RadioCatalog();
            cut.Add(new RadioLineFile { Sets = { new RadioLineSet { Lines = { new RadioLineEntry { Event = "banter", Text = longText } } } } }, "mod D", warnings);
            Check.Equal(RadioCatalog.MaxTextLength, cut.Line(medic, "banter", null, null, 0).Length, "an overlong line is cut");
        }

        private static RadioSpeaker Speaker(CrewRole role, string gender, string model)
        {
            var s = new RadioSpeaker { Role = role, Gender = gender };
            s.Models.Add(model);
            return s;
        }

        /// <summary>Every line a speaker may say for an event, by sweeping the roll.</summary>
        private static List<string> Sweep(RadioCatalog c, RadioSpeaker who, string eventName, string detail, string listener)
        {
            var lines = new List<string>();
            for (int i = 0; i < 400; i++)
            {
                string l = c.Line(who, eventName, detail, listener, i / 400.0);
                if (l != null && !lines.Contains(l))
                    lines.Add(l);
            }

            return lines;
        }

        private static RadioLineFile Load(string xml)
        {
            return (RadioLineFile)new System.Xml.Serialization.XmlSerializer(typeof(RadioLineFile)).Deserialize(new StringReader(xml));
        }

        /// <summary>Data/HiredHands/RadioLines.xml, found by walking up from the harness's folder.</summary>
        private static string OwnFile()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string p = Path.Combine(dir.FullName, "Data", "HiredHands", "RadioLines.xml");
                if (File.Exists(p))
                    return p;
                dir = dir.Parent;
            }

            throw new FileNotFoundException("Data/HiredHands/RadioLines.xml not found above " + AppContext.BaseDirectory);
        }
    }
}
