using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>Phase 15 (user, 2026-12-06 and 2026-12-07): wages, morale, experience and promotion, the faction
    /// ledger, the memorial, mood lines and the settings and record fields behind them.</summary>
    public static class WagesChecks
    {
        public static void Run()
        {
            Check.Section("wages");
            Pay();
            Feelings();
            Quitting();
            Rising();
            Books();
            Fallen();
            Moods();
            Stored();
            Screen();
        }

        private static void Screen()
        {
            var r = new CrewRecord { Id = "s", Name = "S", Morale = 72, Balance = 1200, Experience = 35 };
            Check.Equal("Morale 72 (content)   Pay 150 SC a day   Holds 1,200 SC   Experience 3.5 of 10 days", HiredHands.Core.Ui.CrewScreenModel.WageLine(r, 150, 10),
                "the crew screen's wage line");
            r.Owed = 300;
            r.Notice = true;
            r.Morale = 20;
            Check.Equal("Morale 20 (unhappy)   Pay 150 SC a day   Holds 1,200 SC   Owed 300 SC   Has given notice", HiredHands.Core.Ui.CrewScreenModel.WageLine(r, 150, 10),
                "what is owed and a notice show");
            var v = new RosterView { FactionId = 1, FactionTag = "T", Wages = true };
            v.Records.Add(new CrewRecord { Id = "a", Name = "A", FactionId = 1 });
            v.Pay["a"] = 150;
            v.NextTierDays["a"] = 10;
            v.LedgerLines.Add("wages: today -150, yesterday 0");
            v.MemorialLines.Add("Ada, Guard, today");
            var back = (RosterView)MessageCodec.Decode(MessageCodec.EncodeView(v));
            Check.That(back.Wages && back.Pay["a"] == 150 && back.NextTierDays["a"] == 10 && back.Records.Count == 1, "the roster view carries pay and experience targets");
            Check.That(back.LedgerLines.SequenceEqual(v.LedgerLines) && back.MemorialLines.SequenceEqual(v.MemorialLines), "and the ledger and memorial pages");
        }

        private static void Pay()
        {
            var s = Settings.Defaults();
            Check.That(s.Wages && s.HireFeePercent == 50, "wages are on and hiring costs half (user, 2026-12-07)");
            Check.Equal(150, s.WageOf(CrewRole.Security, 0), "a Guard earns 1% of 15,000 a day");
            Check.Equal(1000, s.WageOf(CrewRole.Mercenary, 2), "an Elite 1% of 100,000");
            Check.Equal(7500, Payroll.HireFee(15000, true, 50), "half the price to hire with wages");
            Check.Equal(15000, Payroll.HireFee(15000, false, 50), "the whole price without");
            Check.Equal(7600, Payroll.HireFee(15123, true, 50), "fees round to 100 credits");
            Check.Equal(0, Payroll.DayIndex(7199, 120), "the first two hours are day 0");
            Check.Equal(1, Payroll.DayIndex(7200, 120), "then day 1");
            Check.Equal(0, Payroll.DayIndex(5000, 0), "no day length, no days");

            var old = new CrewRecord { Id = "old", HiredAtSeconds = 10, Owed = 100 };
            var mid = new CrewRecord { Id = "mid", HiredAtSeconds = 20 };
            var young = new CrewRecord { Id = "young", HiredAtSeconds = 30, Owed = 50 };
            var crew = new List<CrewRecord> { young, mid, old };
            var paid = Payroll.Pay(crew, r => 100, 320);
            Check.Equal(320L, paid.Paid, "the payday spends what the account holds");
            Check.That(old.Balance >= 100 && young.Balance == 50, "owed wages are paid first, all of them");
            Check.That(old.Balance == 200 && old.Owed == 0, "then the longest-serving gets the day's wage");
            Check.That(mid.Balance == 70 && mid.Owed == 30, "the next gets what is left and is owed the rest");
            Check.That(young.Balance == 50 && young.Owed == 100, "the newest is owed the whole day");
            Check.That(paid.PaidInFull.SetEquals(new[] { "old" }), "only one was paid in full");
            Check.Equal(2, Payroll.OwedDays(101, 100), "owed days round up");
            Check.Equal(0, Payroll.OwedDays(0, 100), "nothing owed, no days");

            var rich = Payroll.Pay(new List<CrewRecord> { new CrewRecord { Id = "a" } }, r => 150, 100000);
            Check.Equal(150L, rich.Paid, "a full account pays just the wage");
            var custom = Settings.Defaults();
            custom.Role(CrewRole.Pilot).Tiers[1].Wage = 333;
            Check.Equal(333, custom.WageOf(CrewRole.Pilot, 1), "a tier's own wage wins");
            custom.HireFeePercent = 101;
            custom.Validate(new List<string>());
            Check.Equal(50, custom.HireFeePercent, "a hire fee over 100% is put back");
        }

        private static void Feelings()
        {
            Check.Equal(60, Morale.Start, "crew start at 60");
            Check.Equal(66, Morale.Daily(60, 0, true, true), "paid with a bed: 60 + 4 + 2");
            Check.Equal(56, Morale.Daily(60, 1, true, true), "a day owed: 60 - 6 + 2");
            Check.Equal(38, Morale.Daily(60, 9, true, false), "many days owed cost at most 20, no bed 2 more");
            Check.Equal(64, Morale.Daily(60, 0, false, false), "reserve crew have no bed to miss");
            Check.Equal(89, Morale.Daily(90, 0, true, false), "high morale drifts back a little: 90 - 3 + 4 - 2");
            Check.Equal(100, Morale.Change(98, 10), "morale stops at 100");
            Check.Equal(0, Morale.Change(3, -10), "and at 0");
            Check.Equal(Morale.Content, Morale.MoodOf(70), "70 is content");
            Check.Equal(string.Empty, Morale.MoodOf(50), "50 is plain");
            Check.Equal(Morale.Unhappy, Morale.MoodOf(29), "29 is unhappy");
            Check.Equal(100, Morale.WorkPercent(60), "work runs at normal speed where crew start");
            Check.Equal(110, Morale.WorkPercent(100), "up to 10% faster (user, 2026-12-07)");
            Check.Equal(90, Morale.WorkPercent(0), "and 10% slower");
            Check.Equal(165, Morale.Scaled(150, 100), "a chef's 150% cooks at 165% when content");
            Check.That(Morale.MealDelta(false, true) > Morale.MealDelta(false, false), "a cooked meal cheers more than a ration");
            Check.That(Morale.MealDelta(true, false) > 0 && Morale.IsTreat("CosmicCoffee") && Morale.IsTreat("ClangCola") && !Morale.IsTreat("MealPack_SteakDinner"),
                "coffee and cola are treats for breaks");
            Check.That(Morale.DeathNear < Morale.DeathFaction && Morale.DeathFaction < 0, "a death nearby hurts most");
        }

        private static void Quitting()
        {
            var d1 = Morale.Quitting(20, 0, false);
            var d2 = Morale.Quitting(20, d1.LowDays, d1.Notice);
            var d3 = Morale.Quitting(20, d2.LowDays, d2.Notice);
            Check.That(!d1.Notice && !d2.Notice && d3.GivesNotice && d3.Notice && !d3.Quits, "three unhappy days, then notice (user, 2026-12-07)");
            var d4 = Morale.Quitting(20, d3.LowDays, d3.Notice);
            Check.That(d4.Quits, "still unhappy the next day: it leaves");
            var better = Morale.Quitting(40, d3.LowDays, d3.Notice);
            Check.That(better.Withdrawn && !better.Notice && better.LowDays == 0 && !better.Quits, "a better day takes the notice back");
            Check.That(!Morale.Quitting(25, 5, false).GivesNotice, "25 is not low enough");
        }

        private static void Rising()
        {
            var s = Settings.Defaults();
            Check.Equal(10, s.ExperienceFor(CrewRole.Engineer, 1), "10 days to the second tier (user, 2026-12-07)");
            Check.Equal(40, s.ExperienceFor(CrewRole.Engineer, 2), "30 more to the third");
            Check.Equal(0, s.ExperienceFor(CrewRole.Engineer, 0), "the first tier needs none");
            var eng = s.Role(CrewRole.Engineer).Tiers;
            Check.That(Promotion.NextGear(eng[0], eng[1]).SequenceEqual(new[] { "MyObjectBuilder_PhysicalGunObject/Welder2Item", "MyObjectBuilder_PhysicalGunObject/AngleGrinder2Item" }),
                "an Apprentice saves for the better welder and grinder");
            var merc = s.Role(CrewRole.Mercenary).Tiers;
            Check.That(Promotion.NextGear(merc[1], merc[2]).SequenceEqual(new[] { "MyObjectBuilder_PhysicalGunObject/BasicHandHeldLauncherItem" }),
                "a Veteran saves for the launcher, already having the rifle");
            var medic = s.Role(CrewRole.Medic).Tiers;
            Check.Equal(0, Promotion.NextGear(medic[0], medic[1]).Count, "a medic has no gear to buy");
            var need = Promotion.NextGear(eng[0], eng[1]);
            string bought = Promotion.AddTo(string.Empty, need[0]);
            Check.That(Promotion.Missing(need, bought).SequenceEqual(new[] { need[1] }), "bought gear is ticked off");
            Check.Equal(bought, Promotion.AddTo(bought, need[0]), "and only once");
            Check.That(!Promotion.SavesForGear(49, 10) && Promotion.SavesForGear(50, 10), "saving starts halfway");
            Check.That(Promotion.Ready(100, 10, 0, 5, 5) && !Promotion.Ready(99, 10, 0, 5, 5), "ready at the experience");
            Check.That(!Promotion.Ready(100, 10, 1, 5, 5), "not without the gear");
            Check.That(!Promotion.Ready(100, 10, 0, 4, 5), "not before a refused raise may be asked again");
            Check.That(Promotion.Bonus(0) == 1 && Promotion.Bonus(4) == 1 && Promotion.Bonus(5) == 0, "notable work adds a tenth, half a day at most");
            Check.That(Promotion.IsNotable("target-down") && Promotion.IsNotable("cooked") && !Promotion.IsNotable("greeted"), "fights and work count, greetings don't");

            var loadouts = XDocument.Load(DataChecks.DataFile("ContainerTypes_HiredHands.sbc")).Descendants("ContainerType").ToList();
            foreach (var c in loadouts)
            {
                string name = (string)c.Element("Id")?.Element("SubtypeId") ?? (string)c.Attribute("SubtypeId") ?? string.Empty;
                var guns = c.Descendants("Item").Where(i => (string)i.Element("Id")?.Element("TypeId") == "PhysicalGunObject")
                    .Select(i => Loadouts.Gun((string)i.Element("Id").Element("SubtypeId"))).ToList();
                Check.That(Loadouts.Weapons(name).SequenceEqual(guns), "Core knows the weapons of " + name);
            }
        }

        private static void Books()
        {
            var l = new Ledger();
            l.Roll(3);
            l.Add(7, LedgerCategory.Wages, -1200);
            l.Add(7, LedgerCategory.Sold, 2000);
            l.Add(7, LedgerCategory.Orders, -300);
            l.Add(8, LedgerCategory.Hiring, -7500);
            Check.Equal(-1200L, l.Sum(7, LedgerCategory.Wages, false), "today's wages");
            Check.That(l.Summary(7) == null, "no summary before a day has passed");
            l.Roll(4);
            Check.Equal("Yesterday: wages -1,200, orders -300, sold +2,000; net +500.", l.Summary(7), "the morning summary");
            Check.Equal(0L, l.Sum(7, LedgerCategory.Wages, false), "today starts empty");
            var back = new Ledger();
            back.Load(l.WriteAll());
            Check.That(back.Day == 4 && back.Summary(7) == l.Summary(7) && back.Sum(8, LedgerCategory.Hiring, true) == -7500, "the ledger is saved and read back");
            l.Roll(9);
            Check.That(l.Summary(7) == null, "after a gap, yesterday is empty");
            LedgerCategory c;
            long amount;
            Check.That(Ledger.TryParse(Ledger.EventDetail(LedgerCategory.Contracts, -500), out c, out amount) && c == LedgerCategory.Contracts && amount == -500,
                "the plugin's ledger event reads back");
            Check.That(!Ledger.TryParse("Bogus|5", out c, out amount) && !Ledger.TryParse("Wages|x", out c, out amount), "a bad one doesn't");
            Check.That(l.Lines(7).Count == 7 && l.Lines(7).Last().StartsWith("Net:"), "/hh ledger lists every category and the net");
            Check.Equal("+2,000", Ledger.Credits(2000), "credits with a sign");
        }

        private static void Fallen()
        {
            var m = new Memorial();
            m.Add(new Fallen { FactionId = 1, Name = "Ada Stone", Title = "Veteran Mercenary", Day = 10, Place = "Outpost" });
            m.Add(new Fallen { FactionId = 2, Name = "Other", Day = 10 });
            Check.That(m.Of(1).Count == 1 && m.Of(1)[0].Name == "Ada Stone", "the memorial is per faction");
            Check.That(m.Mentioned(1, 14).Count == 1 && m.Mentioned(1, 15).Count == 0, "crewmates mention the dead for five days");
            Check.Equal("Ada Stone, Veteran Mercenary, at Outpost, 2 days ago", Memorial.Line(m.Of(1)[0], 12), "one line of the list");
            var back = new Memorial();
            back.Load(m.WriteAll());
            Check.That(back.Count == 2 && back.Of(1)[0].Title == "Veteran Mercenary" && back.Of(1)[0].Day == 10, "the memorial is saved");
            for (int i = 0; i < 60; i++)
                m.Add(new Fallen { FactionId = 1, Name = "N" + i, Day = 11 });
            Check.That(m.Of(1).Count == Memorial.MaxPerFaction && m.Of(1)[0].Name == "N59" && m.Of(2).Count == 1, "it keeps the newest 50 a faction");
        }

        private static void Moods()
        {
            var catalog = new RadioCatalog();
            var file = new RadioLineFile();
            var set = new RadioLineSet { Name = "t" };
            set.Lines.Add(new RadioLineEntry { Event = "banter", Text = "Plain." });
            set.Lines.Add(new RadioLineEntry { Event = "banter", Mood = Morale.Unhappy, Text = "Grumble." });
            file.Sets.Add(set);
            catalog.Add(file, "test", new List<string>());
            var happy = new RadioSpeaker { Role = CrewRole.Engineer, Mood = Morale.Content };
            var sad = new RadioSpeaker { Role = CrewRole.Engineer, Mood = Morale.Unhappy };
            var said = new HashSet<string>();
            for (double roll = 0; roll < 1; roll += 0.05)
                said.Add(catalog.Line(happy, "banter", string.Empty, string.Empty, roll));
            Check.That(said.SetEquals(new[] { "Plain." }), "a content speaker never grumbles");
            int grumbles = 0;
            for (double roll = 0; roll < 1; roll += 0.01)
            {
                if (catalog.Line(sad, "banter", string.Empty, string.Empty, roll) == "Grumble.")
                    grumbles++;
            }

            Check.That(grumbles > 60 && grumbles < 75, "an unhappy one grumbles two times in three");
        }

        private static void Stored()
        {
            var r = new CrewRecord { Id = "w", Name = "W", FactionId = 1, Balance = 1234, Owed = 56, Morale = 22, LowDays = 2, Notice = true, Experience = 105, Gear = "a;b", RaiseAfterDay = 9 };
            var back = RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { r })).Single();
            Check.That(back.Balance == 1234 && back.Owed == 56 && back.Morale == 22 && back.LowDays == 2 && back.Notice && back.Experience == 105 && back.Gear == "a;b" && back.RaiseAfterDay == 9,
                "the record keeps pay, morale and experience");
            var line = RecordCodec.WriteAll(new[] { new CrewRecord { Id = "o", Name = "O", FactionId = 1 } });
            var fields = line.TrimEnd('\n').Split('\t');
            var older = RecordCodec.Read(fields.Take(53).ToArray());
            Check.That(older.Morale == Morale.Start && older.Balance == 0 && older.Experience == 0, "crew saved before wages start at 60");
            var s = Settings.Defaults();
            var eng = new CrewRecord { Id = "e", Name = "E", FactionId = 1, Role = CrewRole.Engineer, Tier = 0, Balance = 900, Experience = 50, Gear = "MyObjectBuilder_PhysicalGunObject/Welder2Item", Morale = 100 };
            var a = CrewAssignment.From(eng, s, Routine.Duty);
            Check.That(a.Wages && a.Balance == 900, "the plugin is told wages are on and what the crew member holds");
            Check.Equal("MyObjectBuilder_PhysicalGunObject/AngleGrinder2Item", a.Upgrade, "halfway to promotion it shops for the gear it lacks");
            Check.Equal(string.Empty, CrewAssignment.From(new CrewRecord { Id = "n", Role = CrewRole.Engineer, Experience = 49 }, s, Routine.Duty).Upgrade, "not before");
            var chef = CrewAssignment.From(new CrewRecord { Id = "c", Role = CrewRole.Chef, Tier = 1, Morale = 0 }, s, Routine.Duty);
            Check.Equal(135, chef.CookSpeedPercent, "an unhappy Chef cooks 10% slower (150% to 135%)");
            a.IdentityId = 9;
            var back2 = PluginProtocol.Parse(PluginProtocol.Assign(a)).Assignment;
            Check.That(back2.Wages && back2.Balance == 900 && back2.Upgrade == a.Upgrade, "and the protocol carries it");
            s.Wages = false;
            var off = CrewAssignment.From(eng, s, Routine.Duty);
            Check.That(!off.Wages && off.Balance == 0 && off.Upgrade.Length == 0 && off.CookSpeedPercent == 100, "wages off: no pay, no shopping, no speed change");
            Check.Equal(29, (int)RequestKind.Ledger, "/hh ledger is request 29");
            Check.That(MessageCodec.Decode(MessageCodec.EncodeRequest(new Request { Kind = RequestKind.Ledger })) is Request q && q.Kind == RequestKind.Ledger, "and it travels");
        }
    }
}
