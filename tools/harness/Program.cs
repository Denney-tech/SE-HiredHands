using System;
using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using HiredHands.Core.Ui;

namespace HiredHands.Harness
{
    public static class Program
    {
        public static int Main()
        {
            Codecs();
            SettingsChecks();
            Names();
            RosterQueries();
            RuleChecks();
            ReconcilerTable();
            Colours();
            ScreenLayout();
            ScreenFlow();
            RadioChecks.Run();
            PluginChecks.Run();
            WeldOrderChecks.Run();
            SupplyChecks.Run();
            CareChecks.Run();
            SquadChecks.Run();
            RoutineChecks.Run();
            RoleChecks.Run();
            RadioLineChecks.Run();
            PostChecks.Run();
            DataChecks.Run();
            LookChecks.Run();
            SquadModChecks.Run();
            EscortChecks.Run();
            PilotChecks.Run();
            FieldChecks.Run();
            SurvivalChecks.Run();
            ChefChecks.Run();
            FarmerChecks.Run();
            BrokerChecks.Run();
            ControlsChecks.Run();
            WagesChecks.Run();
            CompatChecks.Run();
            Console.WriteLine("{0} checks passed, {1} failed.", Check.Passes, Check.Failures);
            return Check.Failures;
        }

        private static CrewRecord Hand(string id, CrewState state = CrewState.Reserve, long faction = 10, long grid = 0)
        {
            return new CrewRecord
            {
                Id = id,
                Name = "Hand " + id,
                FactionId = faction,
                State = state,
                IdentityId = 100 + id.Length,
                GridId = grid,
                SpawnBlockId = grid == 0 ? 0 : grid + 1,
                GridName = grid == 0 ? string.Empty : "Grid " + grid,
                Price = 25000,
            };
        }

        private static void Codecs()
        {
            Check.Section("codec");
            string nasty = "a\tb\nc\\d\re \\t literal ünïcødé";
            Check.Equal(nasty, TextCodec.Unescape(TextCodec.Escape(nasty)), "escape round trip");
            Check.Equal(string.Empty, TextCodec.Escape(null), "escape null");
            Check.That(!TextCodec.Escape(nasty).Contains("\t") && !TextCodec.Escape(nasty).Contains("\n"), "escaped text has no raw tab or newline");

            var r = new CrewRecord
            {
                Id = "abc", Name = "Ada 'Anvil'\tBrandt", FactionId = 123456789012, State = CrewState.Standby, IdentityId = -5,
                CharacterId = 77, GridId = 88, SpawnBlockId = 99, GridName = "Big\nShip", Model = "Default_Astronaut_Female",
                HasColor = true, Hue = 0.123456f, Saturation = 1f, Value = 0f, Price = 31400, HiredFrom = "Fortune Mining", HiredAtSeconds = 3600,
                Role = CrewRole.Quartermaster, Tier = 2, Watch = 1, PostId = 501, BedId = 502, LeaderIdentityId = 42, Order = SquadOrder.Attack,
                ResumeOrder = SquadOrder.Hold, HoldX = 1234567.875, HoldY = -0.1, HoldZ = 1e-9, TargetEntityId = 77,
            };
            var back = RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { r })).Single();
            foreach (var f in typeof(CrewRecord).GetFields())
                Check.Equal(f.GetValue(r), f.GetValue(back), "record field " + f.Name + " round trips");

            Check.That(RecordCodec.Read(new[] { "M", "" }) == null, "record without id is rejected");
            Check.That(RecordCodec.Read(new[] { "O", "1" }) == null, "offer line is not a record");
            Check.Equal(CrewState.Reserve, RecordCodec.Read(new[] { "M", "x", "n", "1", "9" }).State, "out-of-range state falls back to Reserve");
            Check.Equal(0L, RecordCodec.Read(new[] { "M", "x" }).GridId, "missing fields default");

            var offers = new List<Offer> { new Offer { ContractId = 5, StationId = 6, StationName = "Station\tX", Name = "N", Price = 7 } };
            string state = RecordCodec.WriteAll(new[] { r }) + Offer.WriteAll(offers);
            Check.Equal(1, RecordCodec.ReadAll(state).Count, "state file: records ignore offer lines");
            var o = Offer.ReadAll(state).Single();
            Check.That(o.ContractId == 5 && o.StationId == 6 && o.StationName == "Station\tX" && o.Name == "N" && o.Price == 7, "state file: offer round trips");
            Check.That(offers[0].Description().Contains("7 SC"), "offer description states the fee");

            var q = new Request { Kind = RequestKind.SetAppearance, CrewId = "m1", BlockId = 42, Model = "M", HasColor = true, Hue = 0.25f, Saturation = 2f, Value = -1f };
            var q2 = MessageCodec.Decode(MessageCodec.EncodeRequest(q)) as Request;
            Check.That(q2 != null && q2.Kind == q.Kind && q2.CrewId == "m1" && q2.BlockId == 42 && q2.Model == "M" && q2.HasColor, "request round trips");
            Check.Near(0.25f, q2.Hue, 1e-6f, "hue survives");
            Check.Near(1f, q2.Saturation, 0f, "saturation is clamped to 1");
            Check.Near(0f, q2.Value, 0f, "value is clamped to 0");
            Check.That(MessageCodec.Decode("Q\t99") == null, "unknown request kind is dropped");
            Check.That(MessageCodec.Decode("Q\tNaN") == null, "non-numeric request kind is dropped");
            Check.That(MessageCodec.Decode("garbage") == null && MessageCodec.Decode(string.Empty) == null, "garbage is dropped");
            Check.Equal("hello\tthere", MessageCodec.Decode(MessageCodec.EncodeNotice("hello\tthere")) as string, "notice round trips");

            var view = new RosterView { FactionId = 1, FactionTag = "ABC", BlockId = 2, GridId = 3, GridName = "G", BlockProblem = "p", FactionCap = 8, GridCap = 4, CanManage = true };
            view.Records.Add(r);
            view.Records.Add(Hand("z"));
            var v2 = MessageCodec.Decode(MessageCodec.EncodeView(view)) as RosterView;
            Check.That(v2 != null && v2.FactionTag == "ABC" && v2.GridName == "G" && v2.BlockProblem == "p" && v2.CanManage && v2.FactionCap == 8 && v2.GridCap == 4, "view header round trips");
            Check.Equal(2, v2.Records.Count, "view carries every record");
            Check.Equal("Big\nShip", v2.Records[0].GridName, "view record text survives");
        }

        private static void SettingsChecks()
        {
            // XmlSerializer is what MyAPIGateway.Utilities.SerializeToXML/SerializeFromXML use.
            Check.Section("settings");
            var d = Settings.Defaults();
            var warnings = new List<string>();
            string xml = ToXml(d);
            Check.That(xml.Contains("<Settings") && xml.Contains("<RedeployRangeMeters>250</RedeployRangeMeters>"), "file root is <Settings>, one element per setting");
            Check.That(xml.Contains("<Role Name=\"Security\">") && xml.Contains("<Tier>") && xml.Contains("<Name>Warden</Name>"), "roles are <Role Name=...> with <Tier> entries");
            var same = FromXml(xml);
            same.Validate(warnings);
            Check.Equal(0, warnings.Count, "default file validates without warnings");
            Check.Equal(xml, ToXml(same), "the default file round trips");
            Check.That(d.Roles.Select(r => r.Name).SequenceEqual(Enumerable.Range(0, CrewRoles.Count).Select(i => ((CrewRole)i).ToString())), "one entry per role, in role order");

            var empty = FromXml("<?xml version=\"1.0\"?><Settings />");
            empty.Validate(warnings);
            Check.Equal(0, warnings.Count, "an empty file warns about nothing");
            Check.Equal(xml, ToXml(empty), "and gets every default, roles and tiers included");

            Check.That(d.OffersPerStation == 4 && d.MaxCrewPerFaction == 16 && d.MaxSquadSize == 4 && d.InjuredThresholdPercent == 50, "global defaults (user, 2026-11-26)");
            Check.That(d.ChatGreetings && d.ChatBanter && d.ChatWorkReports, "radio lines on by default");
            Check.That(d.Roles.All(r => r.Enabled && r.Tiers.Count == 3 && r.Tiers.Select(t => t.OfferWeight).SequenceEqual(new[] { 6, 3, 1 })), "every role has three tiers weighted 6 / 3 / 1");
            Check.That(d.Role(CrewRole.Security).Tiers.Select(t => t.Price).SequenceEqual(new[] { 15000, 30000, 60000 }), "Security prices");
            Check.That(d.Role(CrewRole.Security).MaxPerGrid == 4 && d.Role(CrewRole.Mercenary).MaxPerGrid == 0 && d.Role(CrewRole.Pilot).MaxPerGrid == 1 && d.Role(CrewRole.Engineer).MaxPerGrid == 2,
                "grid limits: 4 guards, no mercenaries (squads), 1 pilot, 2 of the rest");
            Check.That(d.Role(CrewRole.Engineer).Tiers.Select(t => t.Tool).SequenceEqual(new[] { "WelderItem", "Welder2Item", "Welder4Item" }), "engineers' welders");
            Check.That(d.Role(CrewRole.Medic).Tiers.Select(t => t.Carry).SequenceEqual(new[] { 2, 4, 8 }), "medics' medkits");
            Check.That(d.Role(CrewRole.Quartermaster).Tiers.Select(t => t.Carry).SequenceEqual(new[] { 1, 2, 4 }), "quartermasters' jobs per trip");
            Check.That(d.Role(CrewRole.Pilot).Tiers.Select(t => t.MaxSpeed).SequenceEqual(new[] { 30, 60, 100 }), "pilots' speed limits");
            var sec = d.Role(CrewRole.Security).Tiers;
            Check.That(sec[0].MaxHealth == 100 && sec[1].MinHealth == 101 && sec[1].MaxHealth == 150 && sec[2].MinHealth == 151 && sec[2].MaxHealth == 0, "combat health bands to 100 / 101-150 / 151+");
            Check.That(sec.Select(t => t.BotSubtype).SequenceEqual(new[] { BotSubtypes.Crew, BotSubtypes.Armored, BotSubtypes.Heavy }) &&
                d.Role(CrewRole.Mercenary).Tiers.Select(t => t.BotSubtype).SequenceEqual(new[] { BotSubtypes.Crew, BotSubtypes.Armored, BotSubtypes.Heavy }),
                "combat tiers spawn the crew bot in the suit their health band allows");
            Check.That(new[] { CrewRole.Engineer, CrewRole.Medic, CrewRole.Quartermaster, CrewRole.Pilot }.All(r => d.Role(r).Tiers.All(t => t.BotSubtype == BotSubtypes.Crew && t.WeaponsContainer == Loadouts.Sidearm)),
                "support roles wear the vanilla suit and carry a sidearm");
            Check.That(sec.Select(t => t.WeaponsContainer).SequenceEqual(new[] { Loadouts.GuardLight, Loadouts.GuardMedium, Loadouts.GuardHeavy }) &&
                d.Role(CrewRole.Mercenary).Tiers.Select(t => t.WeaponsContainer).SequenceEqual(new[] { Loadouts.MercMedium, Loadouts.MercHeavy, Loadouts.MercElite }),
                "combat tiers carry the mod's own loadouts");
            Check.Equal("Guard", d.Tier(CrewRole.Security, -1).Name, "a tier below the list is the first");
            Check.Equal("Warden", d.Tier(CrewRole.Security, 99).Name, "a tier past the list is the last");

            warnings.Clear();
            var c = FromXml("<?xml version=\"1.0\"?><Settings><HirePrice>1000</HirePrice><HireLeadersOnly>true</HireLeadersOnly><BotSubtype>X</BotSubtype>" +
                "<RedeployRangeMeters>50000</RedeployRangeMeters><UnknownKey>1</UnknownKey><PriceVariancePercent>0</PriceVariancePercent>" +
                "<OffersPerStation>-1</OffersPerStation><InjuredThresholdPercent>0</InjuredThresholdPercent><MaxSquadSize>21</MaxSquadSize></Settings>");
            c.Validate(warnings);
            Check.Equal(16, c.MaxCrewPerFaction, "missing element keeps its default");
            Check.That(c.HireLeadersOnly, "bool read");
            Check.Equal(250, c.RedeployRangeMeters, "out-of-range value goes back to the default");
            Check.That(c.OffersPerStation == 4 && c.InjuredThresholdPercent == 50 && c.MaxSquadSize == 4, "and so do the other counts");
            Check.Equal(4, warnings.Count, "each reset warns; old and unknown elements (HirePrice, BotSubtype) are ignored");

            warnings.Clear();
            var roles = FromXml("<?xml version=\"1.0\"?><Settings><Roles><Role Name=\"medic\"><Enabled>false</Enabled></Role><Role Name=\"Bogus\" />" +
                "<Role Name=\"Medic\"><OfferWeight>9</OfferWeight></Role>" +
                "<Role Name=\"Security\"><MaxPerGrid>500</MaxPerGrid><Tiers><Tier><Name> </Name><Price>-5</Price><BotSubtype></BotSubtype>" +
                "<MinHealth>150</MinHealth><MaxHealth>100</MaxHealth></Tier></Tiers></Role></Roles></Settings>");
            roles.Validate(warnings);
            var medic = roles.Role(CrewRole.Medic);
            Check.That(!medic.Enabled && medic.OfferWeight == 1 && medic.Name == "Medic" && medic.Tiers.Count == 3, "a role found by any case keeps its first entry and gets default tiers");
            Check.Equal(CrewRoles.Count, roles.Roles.Count, "missing roles are added, unknown ones dropped");
            var one = roles.Role(CrewRole.Security);
            Check.That(one.MaxPerGrid == 4 && one.Tiers.Count == 1, "a role's own tiers replace the defaults; its out-of-range limit is reset");
            var t0 = one.Tiers[0];
            Check.That(t0.Name == "Guard" && t0.Price == 15000 && t0.BotSubtype == BotSubtypes.Crew && t0.MaxHealth == 0 && t0.MinHealth == 150 && t0.OfferWeight == 1,
                "a tier's blank name, bad price, empty subtype and inverted health band are repaired");
            Check.Equal("Guard", roles.Tier(CrewRole.Security, 2).Name, "a tier index past a shorter list is its last tier");
            // 4 missing roles, Bogus, Medic twice, MaxPerGrid, then the tier's Price, MaxHealth, BotSubtype, Models and Skins.
            Check.Equal(16, warnings.Count, "each repair warns (" + string.Join(" | ", warnings) + ")");

            var many = Settings.Defaults();
            for (int i = 0; i < 9; i++)
                many.Role(CrewRole.Engineer).Tiers.Add(many.Role(CrewRole.Engineer).Tiers[0].Clone());
            warnings.Clear();
            many.Validate(warnings);
            Check.That(many.Role(CrewRole.Engineer).Tiers.Count == Settings.MaxTiers && warnings.Count == 1, "more than " + Settings.MaxTiers + " tiers are cut, with a warning");

            var nulls = new Settings { ChatMessageSet = null, Roles = null };
            nulls.Validate(null);
            Check.That(nulls.ChatMessageSet == string.Empty && nulls.Roles.Count == CrewRoles.Count, "null strings and a null role list are repaired");
            var nt = Settings.Defaults();
            nt.Role(CrewRole.Pilot).Tiers[0].Tool = null;
            nt.Role(CrewRole.Pilot).Tiers[0].WeaponsContainer = null;
            nt.Role(CrewRole.Pilot).Tiers[0].BotSubtype = null;
            nt.Role(CrewRole.Pilot).Tiers.Add(null);
            nt.Validate(null);
            var pt = nt.Role(CrewRole.Pilot).Tiers;
            Check.That(pt.Count == 3 && pt[0].Tool == string.Empty && pt[0].WeaponsContainer == string.Empty && pt[0].BotSubtype == BotSubtypes.Crew, "null tier fields and null tiers are repaired");

            var rng = new Random(1);
            Check.Equal(1000, c.RollPrice(1000, rng), "zero variance gives the tier's fee");
            var v = new Settings { PriceVariancePercent = 20 };
            for (int i = 0; i < 500; i++)
            {
                int p = v.RollPrice(25000, rng);
                if (p < 20000 || p > 30000 || p % 100 != 0)
                {
                    Check.That(false, "rolled price " + p + " is within 20% and a multiple of 100");
                    break;
                }
            }

            Check.Equal(0, v.RollPrice(0, rng), "free hires are allowed");
            Check.That(v.RollPrice(int.MaxValue, new Random(3)) >= 0, "a huge fee doesn't overflow");
        }

        private static string ToXml(Settings s)
        {
            var w = new System.IO.StringWriter();
            new System.Xml.Serialization.XmlSerializer(typeof(Settings)).Serialize(w, s);
            return w.ToString();
        }

        private static Settings FromXml(string xml)
        {
            return (Settings)new System.Xml.Serialization.XmlSerializer(typeof(Settings)).Deserialize(new System.IO.StringReader(xml));
        }

        private static void Names()
        {
            Check.Section("names");
            var rng = new Random(7);
            var seen = new HashSet<string>();
            for (int i = 0; i < 50; i++)
            {
                string n = NameGenerator.NextUnique(rng, seen.Contains);
                Check.That(!seen.Contains(n), "unique name " + n);
                seen.Add(n);
            }

            string fallback = NameGenerator.NextUnique(rng, s => !char.IsDigit(s[s.Length - 1]));
            Check.That(char.IsDigit(fallback[fallback.Length - 1]), "numbered fallback when every plain name is taken");
        }

        private static void RosterQueries()
        {
            Check.Section("roster");
            var roster = new Roster();
            roster.Add(Hand("b", CrewState.Deployed, 10, 500));
            roster.Add(Hand("a", CrewState.Standby, 10, 500));
            roster.Add(Hand("cc", CrewState.Reserve, 10));
            roster.Add(Hand("d", CrewState.Deployed, 11, 600));
            Check.Equal(3, roster.CountForFaction(10), "faction count");
            Check.Equal(2, roster.CountAssignedToGrid(500), "assigned to grid counts deployed and standby");
            Check.Equal("a", roster.ForFaction(10)[0].Id, "faction list sorted by name");
            Check.That(roster.NameTaken(10, "HAND A") && !roster.NameTaken(11, "Hand a"), "name check is per faction and case-insensitive");
            Check.Equal("cc", roster.FindByIdentity(102).Id, "find by identity");
            Check.That(roster.FindByIdentity(0) == null && roster.FindByCharacter(0) == null, "zero ids find nothing");
            Check.That(roster.Remove("cc") && roster.Get("cc") == null && roster.Get(null) == null, "remove and get");
        }

        private static void RuleChecks()
        {
            Check.Section("rules");
            Check.That(Rules.HireProblem(false, false, false, 0, 8) != null, "no faction, no hire");
            Check.That(Rules.HireProblem(true, false, true, 0, 8) != null, "leaders-only blocks members");
            Check.That(Rules.HireProblem(true, true, true, 0, 8) == null, "leaders-only lets leaders hire");
            Check.That(Rules.HireProblem(true, false, false, 8, 8) != null, "cap reached");
            Check.That(Rules.HireProblem(true, false, false, 7, 8) == null, "under cap");

            var reserve = Hand("r");
            Check.That(Rules.AssignProblem(null, 10, true, null, 500, 0, 4, 0, 4) != null, "assign unknown");
            Check.That(Rules.AssignProblem(reserve, 11, true, null, 500, 0, 4, 0, 4) != null, "assign other faction's");
            Check.That(Rules.AssignProblem(reserve, 10, false, null, 500, 0, 4, 0, 4) != null, "assign without rights");
            Check.Equal("blocked", Rules.AssignProblem(reserve, 10, true, "blocked", 500, 0, 4, 0, 4), "block problem is shown");
            Check.That(Rules.AssignProblem(reserve, 10, true, "", 500, 4, 4, 0, 4) != null, "grid cap");
            Check.That(Rules.AssignProblem(reserve, 10, true, "", 500, 3, 4, 0, 4) == null, "assign reserve");
            Check.That(Rules.AssignProblem(Hand("d", CrewState.Deployed, 10, 600), 10, true, null, 500, 0, 4, 0, 4).Contains("Recall"), "deployed elsewhere must be recalled");
            Check.That(Rules.AssignProblem(Hand("d", CrewState.Deployed, 10, 500), 10, true, null, 500, 0, 4, 0, 4).Contains("already deployed"), "deployed here");
            Check.That(Rules.AssignProblem(Hand("s", CrewState.Standby, 10, 500), 10, true, null, 500, 1, 4, 0, 4) != null, "standby here");
            Check.That(Rules.AssignProblem(Hand("s", CrewState.Standby, 10, 600), 10, true, null, 500, 0, 4, 0, 4) == null, "standby elsewhere can move");

            Check.That(Rules.RecallProblem(reserve, 10, true) != null, "recall reserve");
            Check.That(Rules.RecallProblem(Hand("s", CrewState.Standby, 10, 600), 10, true) == null, "recall standby");
            Check.That(Rules.DismissProblem(Hand("d", CrewState.Deployed, 10, 600), 10, true) != null, "dismiss deployed refused");
            Check.That(Rules.DismissProblem(reserve, 10, true) == null, "dismiss reserve");
        }

        private static Observation Fine()
        {
            return new Observation { FactionExists = true, IdentityExists = true, IdentityIsMember = true, BodyAlive = true, GridExists = true, PostUsable = true };
        }

        private static void ReconcilerTable()
        {
            Check.Section("reconciler");
            var reserve = Hand("r");
            var deployed = Hand("d", CrewState.Deployed, 10, 500);
            var standby = Hand("s", CrewState.Standby, 10, 500);
            var o = Fine();

            Check.Equal(Decision.Keep, Reconciler.Decide(reserve, o), "healthy reserve");
            Check.Equal(Decision.Keep, Reconciler.Decide(deployed, o), "healthy deployed");
            Check.Equal(Decision.Keep, Reconciler.Decide(standby, o), "standby, nobody near");

            o = Fine(); o.FactionExists = false;
            Check.Equal(Decision.FactionGone, Reconciler.Decide(deployed, o), "faction gone wins");

            o = Fine(); o.BodyDied = true; o.BodyAlive = false;
            Check.Equal(Decision.Died, Reconciler.Decide(deployed, o), "death");
            o.BodyAlive = true;
            Check.Equal(Decision.Died, Reconciler.Decide(deployed, o), "death seen while the corpse still exists");

            o = Fine(); o.BodyAlive = false;
            Check.Equal(Decision.BodyLostToStandby, Reconciler.Decide(deployed, o), "despawned body keeps assignment");
            o.PostUsable = false;
            Check.Equal(Decision.BodyLostToReserve, Reconciler.Decide(deployed, o), "despawned body, post gone");
            o = Fine(); o.BodyAlive = false; o.GridExists = false;
            Check.Equal(Decision.BodyLostToReserve, Reconciler.Decide(deployed, o), "despawned body, grid gone");

            o = Fine(); o.IdentityIsMember = false;
            Check.Equal(Decision.KickedByFaction, Reconciler.Decide(deployed, o), "deployed bot kicked through faction screen");
            o.InGrace = true;
            Check.Equal(Decision.Keep, Reconciler.Decide(deployed, o), "grace hides a membership still on its way");

            o = Fine(); o.RecallRequested = true;
            Check.Equal(Decision.RecallBody, Reconciler.Decide(deployed, o), "recall");
            o = Fine(); o.GridExists = false;
            Check.Equal(Decision.PostGone, Reconciler.Decide(deployed, o), "grid gone with body alive: back to reserve");
            o = Fine(); o.PostUsable = false;
            Check.Equal(Decision.PostGone, Reconciler.Decide(deployed, o), "post removed with body alive: back to reserve");
            o.RecallRequested = true;
            Check.Equal(Decision.RecallBody, Reconciler.Decide(deployed, o), "a recall asked for comes first");
            o = Fine(); o.BedGone = true;
            Check.Equal(Decision.BedGone, Reconciler.Decide(deployed, o), "a removed bed is forgotten, the crew member stays");
            o = Fine(); o.BedGone = true;
            Check.Equal(Decision.BedGone, Reconciler.Decide(standby, o), "on standby too");
            o.PlayerNear = true;
            Check.Equal(Decision.BedGone, Reconciler.Decide(standby, o), "before redeploying");
            o = Fine(); o.BedGone = true;
            Check.Equal(Decision.Keep, Reconciler.Decide(reserve, o), "reserve crew have no bed to lose");

            o = Fine(); o.IdentityIsMember = false;
            Check.Equal(Decision.KickedByFaction, Reconciler.Decide(reserve, o), "placeholder kicked");
            o.InGrace = true;
            Check.Equal(Decision.Keep, Reconciler.Decide(reserve, o), "placeholder in grace");
            o = Fine(); o.IdentityExists = false; o.IdentityIsMember = false;
            Check.Equal(Decision.CreatePlaceholder, Reconciler.Decide(reserve, o), "missing placeholder is created");
            var fresh = Hand("f"); fresh.IdentityId = 0;
            o = Fine(); o.IdentityExists = false; o.IdentityIsMember = false;
            Check.Equal(Decision.CreatePlaceholder, Reconciler.Decide(fresh, o), "new hire gets a placeholder");

            o = Fine(); o.PostUsable = false;
            Check.Equal(Decision.PostGone, Reconciler.Decide(standby, o), "standby post gone");
            o = Fine(); o.PlayerNear = true;
            Check.Equal(Decision.Redeploy, Reconciler.Decide(standby, o), "standby redeploys when any player is near");
            o = Fine(); o.IdentityIsMember = false;
            Check.Equal(Decision.KickedByFaction, Reconciler.Decide(standby, o), "standby placeholder kicked");
            o = Fine(); o.IdentityExists = false; o.IdentityIsMember = false; o.PlayerNear = true;
            Check.Equal(Decision.CreatePlaceholder, Reconciler.Decide(standby, o), "standby without placeholder gets one before redeploying");

            // Every decision is reachable.
            var reached = new HashSet<Decision>();
            var states = new[] { CrewState.Reserve, CrewState.Deployed, CrewState.Standby };
            for (int bits = 0; bits < 1 << 16; bits++)
            {
                var obs = new Observation
                {
                    FactionExists = (bits & 1) != 0, IdentityExists = (bits & 2) != 0, IdentityIsMember = (bits & 4) != 0,
                    BodyAlive = (bits & 8) != 0, BodyDied = (bits & 16) != 0, RecallRequested = (bits & 32) != 0,
                    GridExists = (bits & 64) != 0, PostUsable = (bits & 128) != 0, PlayerNear = (bits & 256) != 0, InGrace = (bits & 512) != 0,
                    BedGone = (bits & 1024) != 0, LeaderInFaction = (bits & 2048) != 0, LeaderPresent = (bits & 4096) != 0,
                    SpawnNearLeader = (bits & 8192) != 0,
                };
                foreach (var s in states)
                {
                    var rec = Hand("x", s, 10, s == CrewState.Reserve ? 0 : 500);
                    if ((bits & 16384) != 0)
                        SquadRules.Join(rec, 99);
                    rec.Waiting = (bits & 32768) != 0;
                    var dec = Reconciler.Decide(rec, obs);
                    reached.Add(dec);
                    if (s == CrewState.Reserve && dec != Decision.Keep && dec != Decision.CreatePlaceholder && dec != Decision.KickedByFaction && dec != Decision.FactionGone)
                        Check.That(false, "reserve never gets " + dec);
                    if (s != CrewState.Deployed && (dec == Decision.Died || dec == Decision.RecallBody || dec == Decision.BodyLostToStandby))
                        Check.That(false, s + " never gets body decision " + dec);
                }
            }

            foreach (Decision d in Enum.GetValues(typeof(Decision)))
                Check.That(reached.Contains(d), "decision " + d + " is reachable");
        }

        private static void Colours()
        {
            Check.Section("colour");
            var red = Rgba.FromHsv(0f, 1f, 1f);
            Check.That(red.R == 255 && red.G == 0 && red.B == 0, "red");
            var green = Rgba.FromHsv(1f / 3f, 1f, 1f);
            Check.That(green.G == 255 && green.R == 0 && green.B == 0, "green");
            var blue = Rgba.FromHsv(2f / 3f, 1f, 1f);
            Check.That(blue.B == 255 && blue.R == 0 && blue.G == 0, "blue");
            var white = Rgba.FromHsv(0.5f, 0f, 1f);
            Check.That(white.R == 255 && white.G == 255 && white.B == 255, "white");
            var black = Rgba.FromHsv(0.5f, 1f, 0f);
            Check.That(black.R == 0 && black.G == 0 && black.B == 0, "black");
            var wrap = Rgba.FromHsv(1f, 1f, 1f);
            Check.That(wrap.R == 255 && wrap.G == 0, "hue 1 wraps to red");
        }

        private static readonly Rect Panel = new Rect(0.1f, 0.08f, 0.8f, 0.84f);

        private static bool Overlap(Rect a, Rect b)
        {
            return a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;
        }

        private static void ScreenLayout()
        {
            Check.Section("layout");
            var m = new CrewScreenModel(Panel, new[] { "Default_Astronaut" });
            var controls = new Dictionary<string, Rect>
            {
                { "assign", m.AssignButton }, { "recall", m.RecallButton }, { "dismiss", m.DismissButton },
                { "watch", m.WatchButton }, { "clear bed", m.ClearBedButton }, { "squad", m.SquadButton }, { "escort", m.EscortButton },
                { "prev", m.ModelPrevButton }, { "next", m.ModelNextButton }, { "colour", m.FactionColorButton },
                { "hue", m.SliderRect(0) }, { "sat", m.SliderRect(1) }, { "val", m.SliderRect(2) },
                { "apply", m.ApplyButton }, { "refresh", m.RefreshButton }, { "close", m.CloseButton }, { "list", m.ListRect },
            };
            foreach (var kv in controls)
            {
                var r = kv.Value;
                Check.That(r.W > 0 && r.H > 0, kv.Key + " has size");
                Check.That(r.X >= Panel.X && r.Right <= Panel.Right + 1e-5f && r.Y >= Panel.Y && r.Bottom <= Panel.Bottom + 1e-5f, kv.Key + " lies inside the panel");
            }

            var keys = controls.Keys.ToList();
            for (int i = 0; i < keys.Count; i++)
            {
                for (int j = i + 1; j < keys.Count; j++)
                    Check.That(!Overlap(controls[keys[i]], controls[keys[j]]), keys[i] + " does not overlap " + keys[j]);
            }
        }

        private static RosterView View(params CrewRecord[] records)
        {
            var v = new RosterView { FactionId = 10, FactionTag = "ABC", BlockId = 501, GridId = 500, GridName = "Home", FactionCap = 8, GridCap = 4, CanManage = true, BlockKind = PostKind.Medical };
            v.Records.AddRange(records);
            return v;
        }

        private static Request Click(CrewScreenModel m, Rect r, float now)
        {
            m.HandleInput(r.CenterX, r.CenterY, true, false, false, 0, now);
            return m.HandleInput(r.CenterX, r.CenterY, true, true, true, 0, now);
        }

        private static bool DrawsText(CrewScreenModel m, string text, float now)
        {
            return m.BuildDrawList(now).Any(d => d.Kind == DrawKind.Text && d.Text != null && d.Text.Contains(text));
        }

        private static void ScreenFlow()
        {
            Check.Section("screen");
            float t = 100f;
            var m = new CrewScreenModel(Panel, new[] { "Default_Astronaut", "Default_Astronaut_Female" });
            Check.That(m.AssignProblem() != null && Click(m, m.AssignButton, t) == null, "nothing works before the roster arrives");

            var a = Hand("a");
            var b = Hand("bb", CrewState.Deployed, 10, 700);
            b.Model = "Some_Mod_Character";
            var c = Hand("c", CrewState.Deployed, 10, 500);
            m.SetView(View(a, b, c), t);
            Check.Equal("a", m.SelectedId, "first crew member selected");
            Check.That(m.Message.Length == 0, "loading message cleared");

            var q = Click(m, m.AssignButton, t);
            Check.That(q != null && q.Kind == RequestKind.Assign && q.CrewId == "a" && q.BlockId == 501, "assign sends the selected crew member and the block");
            Check.That(m.IsPending && Click(m, m.AssignButton, t) == null, "no double send while waiting");
            Check.That(DrawsText(m, "Waiting for the server", t) || m.Message.Contains("Waiting"), "waiting is visible");
            m.HandleInput(0, 0, true, false, false, 0, t + CrewScreenModel.PendingTimeout + 1f);
            Check.That(!m.IsPending && m.Message.Contains("did not answer"), "waiting times out");
            m.SetView(View(a, b, c), t);

            Check.That(Click(m, m.RowRect(1), t) == null && m.SelectedId == "bb", "clicking a row selects it");
            Check.That(m.AssignProblem().Contains("Recall"), "deployed elsewhere cannot be assigned");
            m.HandleInput(m.AssignButton.CenterX, m.AssignButton.CenterY, true, false, false, 0, t);
            Check.That(DrawsText(m, "Recall " + b.Name, t), "hovering a disabled button shows why");
            Check.Equal(3, m.ModelIndex, "a model from another mod joins the list");

            var dq = Click(m, m.DismissButton, t);
            Check.That(dq == null, "dismiss is refused for a deployed crew member");
            var rq = Click(m, m.RecallButton, t);
            Check.That(rq != null && rq.Kind == RequestKind.Recall && rq.CrewId == "bb", "recall");
            m.OnNotice("Done");
            Check.That(!m.IsPending && m.Message == "Done", "a notice ends waiting");

            Click(m, m.RowRect(0), t);
            Check.That(Click(m, m.DismissButton, t) == null && m.Message.Contains("again"), "first dismiss click asks to confirm");
            Check.That(DrawsText(m, "Confirm dismiss", t), "button reads Confirm dismiss");
            var dis = Click(m, m.DismissButton, t + 1f);
            Check.That(dis != null && dis.Kind == RequestKind.Dismiss && dis.CrewId == "a", "second click dismisses");
            m.SetView(View(a, b, c), t);
            Click(m, m.DismissButton, t);
            Check.That(Click(m, m.DismissButton, t + CrewScreenModel.ConfirmWindow + 1f) == null, "confirmation expires");

            m.SetView(View(a, b, c), t);
            Click(m, m.RowRect(0), t);
            Check.That(m.AppearanceProblem() != null && Click(m, m.ApplyButton, t) == null, "apply needs a change");
            Click(m, m.ModelNextButton, t);
            Check.Equal(1, m.ModelIndex, "next model");
            Click(m, m.ModelPrevButton, t);
            Click(m, m.ModelPrevButton, t);
            Check.Equal(3, m.ModelIndex, "previous wraps around");
            Check.That(!m.EditHasColor, "faction colour by default");
            var s = m.SliderRect(0);
            m.HandleInput(s.X + (s.W * 0.25f), s.CenterY, true, true, true, 0, t);
            Check.That(m.EditHasColor, "touching a slider switches to a custom colour");
            Check.Near(0.25f, m.EditHue, 0.01f, "hue follows the click");
            m.HandleInput(s.X + (s.W * 0.75f), s.CenterY + 0.2f, true, false, true, 0, t);
            Check.Near(0.75f, m.EditHue, 0.01f, "hue follows a drag even off the slider");
            m.HandleInput(s.X - 1f, s.CenterY, true, false, true, 0, t);
            Check.Near(0f, m.EditHue, 0f, "drag clamps at 0");
            m.HandleInput(s.X + (s.W * 0.5f), s.CenterY, true, false, false, 0, t);
            Check.Near(0f, m.EditHue, 0f, "release ends the drag");
            var ap = Click(m, m.ApplyButton, t);
            Check.That(ap != null && ap.Kind == RequestKind.SetAppearance && ap.CrewId == "a" && ap.Model == "Some_Mod_Character" && ap.HasColor, "apply sends model and colour");
            m.SetView(View(a, b, c), t);
            Click(m, m.FactionColorButton, t);
            Check.That(m.EditHasColor, "toggle on");
            Click(m, m.FactionColorButton, t);
            Check.That(!m.EditHasColor, "toggle off");

            var restricted = View(a, b, c);
            restricted.CanManage = false;
            m.SetView(restricted, t);
            Check.That(m.AssignProblem().Contains("leaders"), "members without rights see why");
            var blocked = View(a);
            blocked.BlockProblem = "The block is unpowered or switched off.";
            m.SetView(blocked, t);
            Check.Equal(blocked.BlockProblem, m.AssignProblem(), "block problem disables assign");
            Check.That(DrawsText(m, "unpowered", t), "block problem is in the status line");

            var many = new List<CrewRecord>();
            for (int i = 0; i < 40; i++)
                many.Add(Hand("m" + i.ToString("D2")));
            m.SetView(View(many.ToArray()), t);
            var list = m.ListRect;
            float before = m.RowRect(0).Y;
            m.HandleInput(list.CenterX, list.CenterY, true, false, false, -100, t);
            float maxScroll = (40 * CrewScreenModel.RowHeight) - list.H;
            Check.Near(before - maxScroll, m.RowRect(0).Y, 1e-4f, "scrolling clamps at the end of the list");
            m.HandleInput(list.CenterX, list.CenterY, true, false, false, 100, t);
            Check.Near(before, m.RowRect(0).Y, 1e-4f, "scrolling clamps at the top");
            m.HandleInput(list.CenterX, list.CenterY, true, false, false, -1, t);
            Click(m, new Rect(list.X, list.Y, list.W, CrewScreenModel.RowHeight * 0.5f), t);
            Check.Equal("m03", m.SelectedId, "clicks account for scrolling");
            var items = m.BuildDrawList(t);
            Check.That(items.Where(d => d.Kind == DrawKind.Text && d.Clip.W > 0).All(d => d.Clip.X == list.X), "list rows are clipped to the list");
            Check.That(items.All(d => d.Rect.X >= Panel.X - 1e-5f && d.Rect.Right <= Panel.Right + 1e-5f), "everything is drawn inside the panel horizontally");

            m.SetView(View(), t);
            Check.That(m.Selected == null && m.AssignProblem() == "Select a crew member.", "empty roster");
            Check.That(Click(m, m.CloseButton, t) == null && m.CloseRequested, "close");
        }
    }
}
