using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>Phase 10, the Miner role and crew field jobs: jobs by role, the areas, ore names, salvage standing, the
    /// order rules, chat words and keys, posts, settings, the pilot's scouting goal and the wire formats (user decisions
    /// 2026-11-28).</summary>
    public static class FieldChecks
    {
        public static void Run()
        {
            Jobs();
            Areas();
            Ores();
            Reports();
            Salvage();
            Orders();
            Words();
            Posts();
            Tiers();
            Wire();
            Screen();
        }

        private static CrewRecord Member(string id, CrewRole role, SquadOrder order)
        {
            var r = new CrewRecord { Id = id, Name = id, FactionId = 1, Role = role, Tier = 1, State = CrewState.Deployed, IdentityId = 900, GridId = 77, PostId = 78 };
            SquadRules.Join(r, 50);
            SquadRules.Give(r, order, order == SquadOrder.Salvage ? 444 : 0, 10, 20, 30);
            return r;
        }

        private static void Jobs()
        {
            Check.Section("field jobs");
            Check.Equal(FieldJob.Mine, FieldRules.Job(CrewRole.Miner, SquadOrder.Mine), "miners mine");
            Check.Equal(FieldJob.Collect, FieldRules.Job(CrewRole.Quartermaster, SquadOrder.Mine), "quartermasters pick up and haul on Mine");
            Check.Equal(FieldJob.Guard, FieldRules.Job(CrewRole.Engineer, SquadOrder.Mine), "engineers guard on Mine");
            Check.Equal(FieldJob.Salvage, FieldRules.Job(CrewRole.Engineer, SquadOrder.Salvage), "engineers salvage");
            Check.Equal(FieldJob.Collect, FieldRules.Job(CrewRole.Quartermaster, SquadOrder.Salvage), "quartermasters pick up and haul on Salvage");
            Check.Equal(FieldJob.Guard, FieldRules.Job(CrewRole.Miner, SquadOrder.Salvage), "miners guard on Salvage");
            Check.That(Enumerable.Range(0, CrewRoles.Count).All(i => FieldRules.Job((CrewRole)i, SquadOrder.Explore) == FieldJob.Scout), "everyone scouts on Explore");
            Check.That(new[] { SquadOrder.None, SquadOrder.Follow, SquadOrder.Hold, SquadOrder.Attack, SquadOrder.Regroup }.All(o => FieldRules.Job(CrewRole.Miner, o) == FieldJob.None), "other orders are no field job");
            Check.Equal(ScoutFocus.Wrecks, FieldRules.Focus(CrewRole.Engineer), "engineers look for wrecks");
            Check.That(FieldRules.Focus(CrewRole.Miner) == ScoutFocus.Ore && FieldRules.Focus(CrewRole.Quartermaster) == ScoutFocus.Ore, "miners and quartermasters look for ore");
            Check.That(new[] { CrewRole.Security, CrewRole.Mercenary, CrewRole.Medic, CrewRole.Pilot }.All(r => FieldRules.Focus(r) == ScoutFocus.Threats), "fighters, medics and pilots look for threats");

            Check.Equal(SquadOrder.Hold, SquadRules.Effective(SquadOrder.Mine, SquadOrder.None, false, CrewRole.Security), "a guard holds at the mine");
            Check.Equal(SquadOrder.Mine, SquadRules.Effective(SquadOrder.Mine, SquadOrder.None, false, CrewRole.Medic), "a medic keeps the order, treating the squad at the mine");
            Check.Equal(FieldJob.Guard, FieldRules.Job(CrewRole.Medic, SquadOrder.Mine), "as its guard job");
            Check.Equal(SquadOrder.Mine, SquadRules.Effective(SquadOrder.Mine, SquadOrder.None, false, CrewRole.Miner), "a miner mines");
            Check.Equal(SquadOrder.Mine, SquadRules.Effective(SquadOrder.Mine, SquadOrder.None, false, CrewRole.Quartermaster), "a quartermaster works the mine");
            Check.Equal(SquadOrder.Salvage, SquadRules.Effective(SquadOrder.Salvage, SquadOrder.None, false, CrewRole.Engineer), "an engineer salvages");
            Check.Equal(SquadOrder.Explore, SquadRules.Effective(SquadOrder.Explore, SquadOrder.None, false, CrewRole.Medic), "a medic scouts");

            var m = Member("m", CrewRole.Miner, SquadOrder.Mine);
            Check.That(m.Order == SquadOrder.Mine && m.HoldX == 10 && m.HoldZ == 30 && m.TargetEntityId == 0, "Mine works around the aimed point");
            var e = Member("e", CrewRole.Engineer, SquadOrder.Salvage);
            Check.That(e.Order == SquadOrder.Salvage && e.TargetEntityId == 444 && e.ResumeOrder == SquadOrder.None && e.HoldY == 20, "Salvage targets the wreck and works around it");
            SquadRules.Give(e, SquadOrder.Follow, 0, 0, 0, 0);
            Check.That(e.TargetEntityId == 0, "a new order drops the wreck");
            Check.That(!SquadRules.Wait(m, 1, 2, 3) && !m.Waiting && m.Order == SquadOrder.Mine && m.HoldX == 10, "a miner keeps mining when its leader leaves");

            var pilot = new HelmSituation { InSquad = true, Order = SquadOrder.Explore };
            Check.Equal(VehicleGoal.Scout, HelmRules.Goal(pilot), "a squad pilot scouts on Explore");
            pilot.Order = SquadOrder.Mine;
            Check.Equal(VehicleGoal.Stop, HelmRules.Goal(pilot), "and stays put at a mine, its cargo taking the haul");
            pilot.Order = SquadOrder.Salvage;
            Check.Equal(VehicleGoal.Stop, HelmRules.Goal(pilot), "and at a salvage");
        }

        private static void Areas()
        {
            Check.Section("field areas");
            Check.Equal(150, FieldRules.AreaMeters(FieldJob.Scout, CrewRole.Security, 100), "fighters sweep wide");
            Check.Equal(40, FieldRules.AreaMeters(FieldJob.Scout, CrewRole.Medic, 100), "medics stay close");
            Check.Equal(300, FieldRules.AreaMeters(FieldJob.Scout, CrewRole.Pilot, 100), "pilots drive the widest ring");
            Check.That(FieldRules.ScoutMeters(CrewRole.Pilot) > FieldRules.ScoutMeters(CrewRole.Security) && FieldRules.ScoutMeters(CrewRole.Security) > FieldRules.ScoutMeters(CrewRole.Miner) && FieldRules.ScoutMeters(CrewRole.Miner) > FieldRules.ScoutMeters(CrewRole.Medic), "pilots > fighters > others > medics");
            Check.Equal(30, FieldRules.AreaMeters(FieldJob.Mine, CrewRole.Miner, 100), "a squad mines within 30 m");
            Check.Equal(250, FieldRules.AreaMeters(FieldJob.PostedMine, CrewRole.Miner, 250), "a posted miner works its set area");
            Check.Equal(0, FieldRules.AreaMeters(FieldJob.None, CrewRole.Miner, 250), "no job, no area");
            Check.Equal(6, FieldRules.RingPoints(10), "a small ring still has 6 points");
            Check.Equal(32, FieldRules.RingPoints(150), "a 150 m ring stops about every 30 m");
            Check.That(System.Math.Abs(FieldRules.RingAngle(1, 2, 0, 8) - System.Math.PI) < 1e-9, "two scouts start opposite each other");
            Check.That(System.Math.Abs(FieldRules.RingAngle(0, 2, 2, 8) - (System.Math.PI / 2)) < 1e-9, "and walk the ring in steps");
            Check.That(FieldRules.HaulDue(0.9, 0) && FieldRules.HaulDue(0.1, 0.95) && !FieldRules.HaulDue(0.5, 0.5), "a 90% full pack is hauled, by volume or mass");
            Check.That(FieldRules.PowerLow(0.19) && !FieldRules.PowerLow(0.2), "below 20% suit power goes to recharge");
        }

        private static void Ores()
        {
            Check.Section("ores");
            var known = FieldRules.Ores.Concat(new[] { "Thorium" }).ToList();
            Check.Equal("Iron", FieldRules.ParseOre("iron", known), "ore names in any case");
            Check.Equal("Iron", FieldRules.ParseOre("  Iron Ore ", known), "with \"ore\" after them");
            Check.Equal("Thorium", FieldRules.ParseOre("thorium", known), "mods' ores too");
            Check.Equal(string.Empty, FieldRules.ParseOre("", known), "nothing means what is aimed at");
            Check.Equal(string.Empty, FieldRules.ParseOre("ore", known), "\"ore\" alone means it too");
            Check.That(FieldRules.ParseOre("cheese", known) == null && FieldRules.ParseOre(null, known) == null, "anything else is no ore");
            Check.Equal("Iron", FieldRules.NextOre("", FieldRules.Ores), "the picker starts at the first ore");
            Check.Equal("Nickel", FieldRules.NextOre("iron", FieldRules.Ores), "and steps through them");
            Check.Equal(string.Empty, FieldRules.NextOre("Stone", FieldRules.Ores), "after the last comes not set");
            Check.Equal(string.Empty, FieldRules.NextOre("Iron", new List<string>()), "no ores, nothing to pick");

            Check.Section("/hh mine aimed at a post's grid");
            var posted = new CrewRecord { Id = "a", FactionId = 1, Role = CrewRole.Miner, State = CrewState.Deployed, GridId = 10 };
            var standby = new CrewRecord { Id = "b", FactionId = 1, Role = CrewRole.Miner, State = CrewState.Standby, GridId = 11 };
            var squad = new CrewRecord { Id = "c", FactionId = 1, Role = CrewRole.Miner, State = CrewState.Deployed, GridId = 10, LeaderIdentityId = 5 };
            var engineer = new CrewRecord { Id = "d", FactionId = 1, Role = CrewRole.Engineer, State = CrewState.Deployed, GridId = 10 };
            var theirs = new CrewRecord { Id = "e", FactionId = 2, Role = CrewRole.Miner, State = CrewState.Deployed, GridId = 10 };
            var reserve = new CrewRecord { Id = "f", FactionId = 1, Role = CrewRole.Miner, State = CrewState.Reserve };
            var all = new[] { posted, standby, squad, engineer, theirs, reserve };
            var group = new HashSet<long> { 10, 11 };
            var picked = FieldRules.PostedMiners(all, 1, group, "iron");
            Check.That(picked.Count == 2 && picked.Contains(posted) && picked.Contains(standby), "the faction's miners posted on the aimed grid group, standby too");
            Check.That(!picked.Contains(squad) && !picked.Contains(engineer) && !picked.Contains(theirs), "not squad members, other roles or other factions");
            Check.Equal(1, FieldRules.PostedMiners(all, 1, new HashSet<long> { 10 }, "ore").Count, "\"ore\" alone resets them to the nearest");
            Check.Equal(0, FieldRules.PostedMiners(all, 1, group, " ").Count, "no ore named (the key): the squad's order");
            Check.Equal(0, FieldRules.PostedMiners(all, 1, new HashSet<long> { 12 }, "iron").Count, "nobody posted there: the squad's order");
        }

        private static void Reports()
        {
            Check.Section("scout reports");
            string name;
            double x, y, z;
            Check.That(FieldRules.TryReadReport(FieldRules.Report("Iron", 1234567.25, -2.5, 1e-3), out name, out x, out y, out z) && name == "Iron" && x == 1234567.25 && y == -2.5 && z == 1e-3, "a report carries what and where");
            Check.That(FieldRules.TryReadReport(FieldRules.Report("Wreck|7", 1, 2, 3), out name, out x, out y, out z) && name == "Wreck|7" && z == 3, "names may hold the separator");
            Check.That(!FieldRules.TryReadReport("Raider", out name, out x, out y, out z) && name == "Raider", "a threat is just a name");
            Check.That(FieldRules.IsMarked("scout-ore") && FieldRules.IsMarked("scout-wreck") && !FieldRules.IsMarked("scout-threat"), "ore and wrecks get markers, threats a call");
            Check.Equal(FieldRules.MarkerKey(5, "Iron", 101, 0, 0), FieldRules.MarkerKey(5, "Iron", 104, 3, -2), "a find is marked once");
            Check.That(FieldRules.MarkerKey(5, "Iron", 100, 0, 0) != FieldRules.MarkerKey(5, "Iron", 160, 0, 0) && FieldRules.MarkerKey(5, "Iron", 0, 0, 0) != FieldRules.MarkerKey(6, "Iron", 0, 0, 0), "but another place or leader gets its own");
        }

        private static void Screen()
        {
            Check.Section("miner screen");
            var miner = new CrewRecord { Id = "m", Name = "M", FactionId = 1, Role = CrewRole.Miner, Tier = 0, State = CrewState.Deployed, Ore = "Iron" };
            var v = new RosterView { FactionId = 1, BlockId = 501, CanManage = true, FactionCap = 8, GridCap = 4, ViewerIdentityId = 50, MaxSquad = 4 };
            v.Records.Add(miner);
            var m = new HiredHands.Core.Ui.CrewScreenModel(new HiredHands.Core.Ui.Rect(0.1f, 0.08f, 0.8f, 0.84f), new[] { "Default_Astronaut" });
            m.SetView(v, 10);
            m.HandleInput(m.RowRect(0).CenterX, m.RowRect(0).CenterY, true, false, false, 0, 10);
            m.HandleInput(m.RowRect(0).CenterX, m.RowRect(0).CenterY, true, true, true, 0, 10);
            Check.That(m.SelectedIsMiner(), "a miner shows the ore picker");
            Check.Equal("No ores are loaded.", m.OreProblem(), "it needs the loaded ores");
            m.Ores.AddRange(FieldRules.Ores);
            Check.Equal("Nickel", m.NextOre(), "the picker steps to the next ore");
            m.HandleInput(m.OreButton.CenterX, m.OreButton.CenterY, true, false, false, 0, 11);
            var q = m.HandleInput(m.OreButton.CenterX, m.OreButton.CenterY, true, true, true, 0, 11);
            Check.That(q != null && q.Kind == RequestKind.SetOre && q.CrewId == "m" && q.Name == "Nickel", "a click sets the next ore");
            Check.That(Rules.OreProblem(miner, 1, true, string.Empty, FieldRules.Ores) == null, "the nearest ore may be set");
            Check.That(Rules.OreProblem(miner, 1, true, "cheese", FieldRules.Ores).StartsWith("That isn't an ore"), "nothing else");
            Check.Equal("Only miners dig for ore.", Rules.OreProblem(new CrewRecord { FactionId = 1, Role = CrewRole.Engineer }, 1, true, "Iron", FieldRules.Ores), "only miners have an ore");
            Check.Equal("Only faction leaders may manage crew.", Rules.OreProblem(miner, 1, false, "Iron", FieldRules.Ores), "only those who manage crew set it");
        }

        private static void Salvage()
        {
            Check.Section("salvage");
            Check.That(FieldRules.SalvageProblem(GridStanding.Unowned, "W") == null, "unowned wrecks may be salvaged");
            Check.That(FieldRules.SalvageProblem(GridStanding.AtWar, "W") == null, "and grids of factions at war with yours");
            foreach (var s in new[] { GridStanding.Own, GridStanding.Friendly, GridStanding.Neutral })
                Check.That(FieldRules.SalvageProblem(s, "W") != null && FieldRules.SalvageProblem(s, "W").StartsWith("W "), s + " grids are refused, by name");
            Check.Equal("Aim at a wreck to salvage, then give the order.", FieldRules.SalvageProblem(GridStanding.None, "W"), "salvage needs a grid aimed at");
        }

        private static void Orders()
        {
            Check.Section("field orders");
            Check.That(FieldRules.OrderProblem(SquadOrder.Follow, false, false, null) == null, "other orders aren't field orders");
            Check.That(FieldRules.OrderProblem(SquadOrder.Explore, false, true, null).StartsWith("Field jobs work on planets"), "field jobs need a planet or moon");
            Check.That(FieldRules.OrderProblem(SquadOrder.Mine, true, true, null).StartsWith("That isn't an ore"), "Mine needs an ore it knows");
            Check.That(FieldRules.OrderProblem(SquadOrder.Mine, true, false, "Iron").Contains("Miner"), "Mine needs a miner");
            Check.That(FieldRules.OrderProblem(SquadOrder.Salvage, true, false, null).Contains("Engineer"), "Salvage needs an engineer");
            Check.That(FieldRules.OrderProblem(SquadOrder.Explore, true, false, null) == null, "anyone can scout");
            Check.That(FieldRules.OrderProblem(SquadOrder.Mine, true, true, string.Empty) == null && FieldRules.OrderProblem(SquadOrder.Mine, true, true, "Gold") == null, "Mine with an ore or with none");
            Check.Equal("mining gold here", FieldRules.OrderText(SquadOrder.Mine, "Gold", null), "the reply names the ore");
            Check.Equal("mining where you aim", FieldRules.OrderText(SquadOrder.Mine, string.Empty, null), "or the aimed spot");
            Check.Equal("salvaging Wreck 7", FieldRules.OrderText(SquadOrder.Salvage, null, "Wreck 7"), "the reply names the wreck");
            Check.Equal("scouting around you", FieldRules.OrderText(SquadOrder.Explore, null, null), "and the scouting");
            Check.That(Rules.OrderProblem(2, SquadOrder.Explore, null) == null && Rules.OrderProblem(2, SquadOrder.Mine, null) == null, "the server takes field orders");
        }

        private static void Words()
        {
            Check.Section("field words and keys");
            string ore;
            Check.That(ChatCommands.TryParseMine("mine", out ore) && ore == string.Empty, "/hh mine");
            Check.That(ChatCommands.TryParseMine("mine iron ore", out ore) && ore == "iron ore", "/hh mine iron ore");
            Check.That(!ChatCommands.TryParseMine("miner", out ore) && !ChatCommands.TryParseMine("follow", out ore), "other words aren't mine");
            Check.Equal(SquadOrder.Salvage, ChatCommands.OrderOf("salvage"), "/hh salvage");
            Check.Equal(SquadOrder.Explore, ChatCommands.OrderOf("explore"), "/hh explore");
            var keys = KeyBindings.Parse(string.Empty, new List<string>());
            foreach (var o in new[] { SquadOrder.Mine, SquadOrder.Salvage, SquadOrder.Explore })
                Check.That(KeyBindings.Orders.Contains(o), o + " has a key");
            Check.That(keys != null, "the default keys parse");
            Check.Equal(SquadOrder.Forage, SquadRules.ReadOrder((int)SquadOrder.Forage), "orders read up to Forage");
            Check.Equal(SquadOrder.None, SquadRules.ReadOrder((int)SquadOrder.Forage + 1), "and no further");
        }

        private static void Posts()
        {
            Check.Section("miner posts");
            Check.That(PostRules.MayPost(CrewRole.Miner, PostKind.Refinery) && PostRules.MayPost(CrewRole.Miner, PostKind.OreDetector) && PostRules.MayPost(CrewRole.Miner, PostKind.Cargo), "miners are posted at a refinery, ore detector or cargo");
            Check.That(!PostRules.MayPost(CrewRole.Miner, PostKind.Helm) && !PostRules.MayPost(CrewRole.Miner, PostKind.Power) && !PostRules.MayPost(CrewRole.Miner, PostKind.Bed), "but nowhere else");
            Check.That(PostRules.MayPost(CrewRole.Engineer, PostKind.Refinery) && !PostRules.MayPost(CrewRole.Engineer, PostKind.OreDetector), "engineers still work at refineries");
            Check.That(PostRules.MayPost(CrewRole.Security, PostKind.OreDetector) && PostRules.MayPost(CrewRole.Security, PostKind.Refinery), "security may stand at either");
            Check.Equal("ore detector", PostRules.KindName(PostKind.OreDetector), "the ore detector's name");
            Check.Equal("refinery", PostRules.KindName(PostKind.Refinery), "the refinery's name");
            var v = new RosterView { BlockKind = PostKind.Refinery };
            var back = MessageCodec.Decode(MessageCodec.EncodeView(v)) as RosterView;
            Check.That(back != null && back.BlockKind == PostKind.Refinery, "the view carries the refinery kind");
        }

        private static void Tiers()
        {
            Check.Section("miner tiers");
            var s = Settings.Defaults();
            var miner = s.Role(CrewRole.Miner);
            Check.That(miner != null && miner.Tiers.Count == 3, "miners have three tiers");
            Check.That(miner.Tiers.Select(t => t.Name).SequenceEqual(new[] { "Prospector", "Driller", "Foreman" }), "Prospector, Driller, Foreman");
            Check.That(miner.Tiers.Select(t => t.Price).SequenceEqual(new[] { 15000, 30000, 60000 }), "for 15k, 30k and 60k");
            Check.That(miner.Tiers.Select(t => t.Tool).SequenceEqual(new[] { "HandDrillItem", "HandDrill3Item", "HandDrill4Item" }), "with their own hand drills");
            var engineer = s.Role(CrewRole.Engineer);
            Check.That(engineer.Tiers.Select(t => t.FieldTool).SequenceEqual(new[] { "AngleGrinderItem", "AngleGrinder2Item", "AngleGrinder4Item" }), "engineers carry a grinder of their welder's level");
            Check.That(s.Role(CrewRole.Security).Tiers.All(t => t.FieldTool.Length == 0), "fighters carry no field tool");
            Check.Equal(100, s.MinerAreaMeters, "a posted miner works 100 m around its base");

            var w = new List<string>();
            var bad = Settings.Defaults();
            bad.MinerAreaMeters = 5;
            bad.Role(CrewRole.Engineer).Tiers[0].FieldTool = " ";
            bad.Validate(w);
            Check.That(bad.MinerAreaMeters == 100 && w.Any(x => x.Contains("MinerAreaMeters")), "a too small area falls back, with a warning");
            Check.That(bad.Role(CrewRole.Engineer).Tiers[0].FieldTool == "AngleGrinderItem" && w.Any(x => x.Contains("has no FieldTool")), "an engineer without a grinder gets the default, with a warning");
        }

        private static void Wire()
        {
            Check.Section("field wire");
            var r = Member("w", CrewRole.Miner, SquadOrder.Mine);
            r.Ore = "Platinum";
            r.FieldOre = "Gold";
            var back = RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { r })).Single();
            Check.That(back.Ore == "Platinum" && back.FieldOre == "Gold", "the record keeps the miner's ore and the squad's");
            var old = RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { new CrewRecord { Id = "o", Name = "O", FactionId = 1 } })).Single();
            Check.That(old.Ore == string.Empty && old.FieldOre == string.Empty, "a record without one has none");

            var s = Settings.Defaults();
            var a = PluginProtocol.Parse(PluginProtocol.Assign(CrewAssignment.From(r, s, Routine.Duty, 33, 55))).Assignment;
            Check.That(a != null && a.Ore == "Gold" && a.WorkRadius == 30 && a.HaulGridId == 55 && a.FieldTool == string.Empty && a.Order == SquadOrder.Mine, "a squad miner is told the ore, the area and the vehicle to haul to");
            SquadRules.Leave(r);
            a = PluginProtocol.Parse(PluginProtocol.Assign(CrewAssignment.From(r, s, Routine.Duty, 33, 55))).Assignment;
            Check.That(a.WorkRadius == 100 && a.HaulGridId == 77 && a.Ore == "Platinum", "a posted miner mines 100 m around its base and hauls to its own grid");
            var e = Member("e", CrewRole.Engineer, SquadOrder.Salvage);
            a = PluginProtocol.Parse(PluginProtocol.Assign(CrewAssignment.From(e, s, Routine.Duty, 33, 55))).Assignment;
            Check.That(a.FieldTool == "AngleGrinder2Item" && a.TargetEntityId == 444 && a.Ore == string.Empty && a.WorkRadius == 30, "a salvaging engineer is told its grinder and the wreck");
            var g = Member("g", CrewRole.Security, SquadOrder.Explore);
            a = PluginProtocol.Parse(PluginProtocol.Assign(CrewAssignment.From(g, s, Routine.Duty, 33, 0))).Assignment;
            Check.That(a.WorkRadius == 150 && a.HaulGridId == 0, "a scouting guard is told its ring");
            var posted = new CrewRecord { Id = "p", Name = "P", FactionId = 1, Role = CrewRole.Security, Tier = 1, GridId = 77, IdentityId = 901 };
            a = PluginProtocol.Parse(PluginProtocol.Assign(CrewAssignment.From(posted, s, Routine.Duty, 0, 0))).Assignment;
            Check.That(a.WorkRadius == 0 && a.HaulGridId == 0, "posted crew other than miners have no field job");

            var q = new Request { Kind = RequestKind.SetOre, CrewId = "w", Name = "Gold" };
            var qb = MessageCodec.Decode(MessageCodec.EncodeRequest(q)) as Request;
            Check.That(qb != null && qb.Kind == RequestKind.SetOre && qb.Name == "Gold", "a set-ore request round trips");
            var order = new Request { Kind = RequestKind.SquadOrder, Order = SquadOrder.Mine, X = 1, Y = 2, Z = 3, Name = "Iron" };
            qb = MessageCodec.Decode(MessageCodec.EncodeRequest(order)) as Request;
            Check.That(qb != null && qb.Order == SquadOrder.Mine && qb.Name == "Iron" && qb.Z == 3, "a mine order round trips with its point and ore");
        }
    }
}
