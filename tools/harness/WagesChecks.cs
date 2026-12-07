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
            Prompts();
            Settling();
            Rebasing();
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
            Check.That(Payroll.FeePercent(true, 50) == 50 && Payroll.FeePercent(false, 50) == 100 && Payroll.FeePercent(true, 150) == 100, "the fee rule an offer is posted under");
            var offer = new Offer { ContractId = 5, StationId = 6, StationName = "S", Name = "N", Price = 15000, Role = CrewRole.Security, TierName = "Guard", FeePercent = 50 };
            string row = Offer.WriteAll(new[] { offer });
            Check.Equal(50, Offer.ReadAll(row).Single().FeePercent, "an offer keeps its fee rule");
            string oldRow = string.Join("\t", row.TrimEnd('\n').Split('\t').Take(9)) + "\n";
            var oldOffer = Offer.ReadAll(oldRow);
            Check.That(oldOffer.Count == 1 && oldOffer[0].FeePercent == 100 && oldOffer[0].Price == 15000, "an offer saved before wages was posted at the whole price");
        }

        private static void Feelings()
        {
            Check.Equal(60, Morale.Start, "crew start at 60");
            Check.Equal(66, Morale.Daily(60, 0, true, true), "paid with a bed: 60 + 4 + 2");
            Check.Equal(56, Morale.Daily(60, 1, true, true), "a day owed: 60 - 6 + 2");
            Check.Equal(38, Morale.Daily(60, 9, true, false), "many days owed cost at most 20, no bed 2 more");
            Check.Equal(64, Morale.Daily(60, 0, false, false), "reserve crew have no bed to miss");
            Check.Equal(40, Morale.Daily(60, int.MaxValue, false, false), "a huge debt still costs at most 20");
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
            long faction;
            Check.That(Ledger.TryParse(Ledger.EventDetail(LedgerCategory.Contracts, -500, 42), out c, out amount, out faction) && c == LedgerCategory.Contracts && amount == -500 && faction == 42,
                "the plugin's ledger event reads back, with its faction");
            Check.That(Ledger.TryParse("Sold|300", out c, out amount, out faction) && amount == 300 && faction == 0, "an event without a faction still reads");
            Check.That(!Ledger.TryParse("Bogus|5", out c, out amount, out faction) && !Ledger.TryParse("Wages|x", out c, out amount, out faction)
                && !Ledger.TryParse("Wages|5|x", out c, out amount, out faction), "a bad one doesn't");
            var longer = new Ledger();
            longer.Roll(10);
            longer.Add(7, LedgerCategory.Wages, -150);
            longer.Rebase(6);
            Check.That(longer.Day == 6 && longer.Sum(7, LedgerCategory.Wages, false) == -150, "a longer day moves the ledger back and keeps today's sums");
            longer.Rebase(8);
            Check.Equal(6L, longer.Day, "but never forward");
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

            var talk = new RadioConversation { Name = "Moan" };
            talk.Parts.Add(new RadioConversationPart());
            talk.Parts.Add(new RadioConversationPart());
            talk.Lines.Add(new RadioLineEntry { Part = 1, Mood = Morale.Unhappy, Text = "Still no pay." });
            talk.Lines.Add(new RadioLineEntry { Part = 2, Text = "Hang in there." });
            var talks = new RadioCatalog();
            var tfile = new RadioLineFile();
            tfile.Conversations.Add(talk);
            talks.Add(tfile, "test", new List<string>());
            happy.Name = "Hap";
            sad.Name = "Sad";
            var script = talks.Converse(new List<RadioSpeaker> { happy, sad }, 0, 0);
            Check.That(script != null && script[0].Speaker == 1, "a part with an unhappy line goes to the unhappy speaker");
            Check.That(talks.Converse(new List<RadioSpeaker> { happy, new RadioSpeaker { Name = "Hap2", Role = CrewRole.Engineer, Mood = Morale.Content } }, 0, 0) == null,
                "with nobody unhappy, it isn't held");

            var reply = new RadioConversation { Name = "Reply" };
            reply.Parts.Add(new RadioConversationPart());
            reply.Parts.Add(new RadioConversationPart());
            reply.Lines.Add(new RadioLineEntry { Part = 1, Text = "How's the pay?" });
            reply.Lines.Add(new RadioLineEntry { Part = 2, Mood = Morale.Unhappy, Text = "What pay?" });
            var replies = new RadioCatalog();
            var rfile = new RadioLineFile();
            rfile.Conversations.Add(reply);
            replies.Add(rfile, "test", new List<string>());
            var cast = replies.Converse(new List<RadioSpeaker> { sad, happy }, 0, 0);
            Check.That(cast != null && cast[0].Speaker == 1 && cast[1].Speaker == 0, "an earlier part gives way when a later mood part needs its speaker");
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
            var page = new TextPage { Title = "Crew ledger: HH" };
            page.Lines.AddRange(new[] { "wages: today -150, yesterday 0", "Net: today -150, yesterday 0" });
            var gotPage = MessageCodec.Decode(MessageCodec.EncodePage(page)) as TextPage;
            Check.That(gotPage != null && gotPage.Title == page.Title && gotPage.Lines.SequenceEqual(page.Lines), "the ledger's answer is a page of lines for the window or chat");
        }

        private static void Settling()
        {
            var r = new Receipts();
            long first = r.Add("c", 800);
            Check.Equal(200L, r.Available("c", 1000, 0), "a charge the mod hasn't taken off is held back");
            for (int i = 0; i < 100; i++)
                r.Available("c", 1000, 0);
            Check.Equal(200L, r.Available("c", 1000, 0), "and stays held, however long, until it is acknowledged");
            Check.Equal(1000L, r.Available("c", 1000, first), "once acknowledged it isn't, even when a payday put the balance back where it was");
            long second = r.Add("c", 300);
            long third = r.Add("c", 100);
            Check.That(second > first && third > second, "receipts are numbered upward");
            Check.Equal(500L, r.Available("c", 600, second), "only the receipts after the acknowledged one are held");
            Check.Equal(0L, r.Available("d", -5, 0), "never below nothing");
            var a = new Assignment { IdentityId = 9, CrewId = "c", Wages = true, Balance = 1000, Settled = 3 };
            Check.Equal(3L, PluginProtocol.Parse(PluginProtocol.Assign(a)).Assignment.Settled, "the assignment carries the acknowledged receipt");
        }

        private static void Rebasing()
        {
            Check.Equal(13L, Promotion.RebaseRetry(103, 100, 10), "a refused raise keeps its wait on the new count (day 100 + 3 to day 10 + 3)");
            Check.Equal(10L + Promotion.RetryDays, Promotion.RebaseRetry(500, 100, 10), "at most the retry wait");
            Check.Equal(10L, Promotion.RebaseRetry(90, 100, 10), "a wait already over stays over");
            Check.Equal(0L, Promotion.RebaseRetry(0, 100, 10), "and none stays none");
            var m = new Memorial();
            m.Add(new Fallen { FactionId = 1, Name = "Ada", Day = 98 });
            m.Rebase(90);
            Check.That(m.Of(1)[0].Day == 8 && Memorial.Line(m.Of(1)[0], 10).EndsWith("2 days ago"), "the dead keep their age when the day count moves back");
        }

        private static void Prompts()
        {
            var prompts = new DealPrompts();
            prompts.Add("b", "Bea", "Buy 5 medkits?", 0);
            prompts.Add("b", "Bea", "Promotion?", 1, DealPrompts.RaiseKind);
            Check.Equal(2, prompts.Open.Count, "a deal and a raise from one crew member stand side by side");
            prompts.Add("b", "Bea", "Buy 6 medkits?", 2);
            Check.That(prompts.Open.Count == 2 && prompts.Open.Any(p => p.Kind.Length == 0 && p.Text == "Buy 6 medkits?"), "a new deal replaces only the old deal");
            var raise = prompts.Open.Single(p => p.Kind == DealPrompts.RaiseKind);
            var answer = DealPrompts.Answer(raise, true);
            Check.That(answer.CrewId == "b" && answer.Name == DealPrompts.RaiseKind && answer.Flag, "a raise's answer says it is for the raise");
            Check.Equal(string.Empty, DealPrompts.Answer(prompts.Open.Single(p => p.Kind.Length == 0), false).Name, "a deal's answer names no kind");
            Check.That(prompts.Close("b") && prompts.Open.Count == 1 && prompts.Open[0].Kind == DealPrompts.RaiseKind, "closing the deal leaves the raise");
            Check.That(prompts.Close("b", DealPrompts.RaiseKind) && prompts.Open.Count == 0, "and the raise closes by its kind");
            var sent = (DealPrompt)MessageCodec.Decode(MessageCodec.EncodeDeal("b", "Bea", "Promotion?", DealPrompts.RaiseKind));
            var closed = (DealClosed)MessageCodec.Decode(MessageCodec.EncodeDealClosed("b", DealPrompts.RaiseKind));
            Check.That(sent.Kind == DealPrompts.RaiseKind && sent.Text == "Promotion?" && closed.Kind == DealPrompts.RaiseKind && closed.CrewId == "b", "the kind travels to the client");
            var plain = (DealPrompt)MessageCodec.Decode(MessageCodec.EncodeDeal("b", "Bea", "Buy?"));
            Check.Equal(string.Empty, plain.Kind, "a deal travels without one");

            long number;
            string text;
            Brokerage.ReadProposal(Brokerage.ProposalDetail(17, "Buy 5 at 3|4 SC?"), out number, out text);
            Check.That(number == 17 && text == "Buy 5 at 3|4 SC?", "a proposal's number and text read back");
            Brokerage.ReadProposal("Buy 5?", out number, out text);
            Check.That(number == 0 && text == "Buy 5?", "a detail without a number is all text");
            var numbered = new DealPrompts();
            numbered.Add("b", "Bea", "Buy?", 0, string.Empty, 17);
            var click = DealPrompts.Answer(numbered.Open[0], true);
            Check.Equal(17L, click.Proposal, "a click names the proposal");
            var travelled = (Request)MessageCodec.Decode(MessageCodec.EncodeRequest(click));
            Check.That(travelled.Proposal == 17 && travelled.Kind == RequestKind.DealAnswer, "and so does the request");
            Check.Equal(17L, ((DealPrompt)MessageCodec.Decode(MessageCodec.EncodeDeal("b", "Bea", "Buy?", string.Empty, 17))).Proposal, "the prompt carries the number");
            numbered.Add("b", "Bea", "Buy more?", 1, string.Empty, 18);
            Check.That(!numbered.Close("b", string.Empty, 17) && numbered.Open.Count == 1 && numbered.Open[0].Proposal == 18, "a late close for an earlier proposal leaves the newer prompt");
            var lateClose = (DealClosed)MessageCodec.Decode(MessageCodec.EncodeDealClosed("b", string.Empty, 17));
            Check.Equal(17L, lateClose.Proposal, "the close names its proposal");
            Check.That(numbered.Close("b", string.Empty, 18) && numbered.Open.Count == 0, "and the right close takes it");
            var toPlugin = PluginProtocol.Parse(PluginProtocol.DealAnswer(42, true, 17));
            Check.That(toPlugin.Kind == PluginMessageKind.DealAnswer && toPlugin.Proposal == 17 && toPlugin.Ordered, "the plugin is told which proposal was answered");
            Check.Equal(0L, PluginProtocol.Parse(PluginProtocol.DealAnswer(42, true)).Proposal, "a typed answer names none");
        }
    }
}
