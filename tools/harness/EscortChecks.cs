using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using HiredHands.Core.Ui;

namespace HiredHands.Harness
{
    /// <summary>Phase 7b, escorts: who leads, the size, the leader's patrol split, recruiting order, the takeover when the
    /// leader is gone, the reconciler with a VIP, the wire formats and the crew screen (user decisions 2026-11-27).</summary>
    public static class EscortChecks
    {
        private static readonly Rect Panel = new Rect(0.1f, 0.08f, 0.8f, 0.84f);

        public static void Run()
        {
            Leading();
            Splitting();
            Recruiting();
            Takeover();
            Reconcile();
            Wire();
            Screen();
        }

        private static CrewRecord Crew(string id, CrewRole role, int tier, CrewState state = CrewState.Deployed)
        {
            return new CrewRecord { Id = id, Name = id.ToUpperInvariant(), FactionId = 1, Role = role, Tier = tier, State = state };
        }

        private static void Leading()
        {
            Check.Section("escort leaders");
            var s = Settings.Defaults();
            Check.That(!EscortRules.CanLead(CrewRole.Security, 0) && EscortRules.CanLead(CrewRole.Security, 1) && EscortRules.CanLead(CrewRole.Mercenary, 2),
                "Sergeants, Wardens, Veterans and Elites lead; Guards don't");
            Check.That(!EscortRules.CanLead(CrewRole.Medic, 2) && !EscortRules.CanLead(CrewRole.Engineer, 2), "support roles don't lead");
            Check.Equal(s.MaxSquadSize, EscortRules.MaxMembers(s, CrewRole.Security, 1), "a Sergeant leads MaxSquadSize");
            Check.Equal(s.MaxSquadSize + 2, EscortRules.MaxMembers(s, CrewRole.Mercenary, 2), "an Elite two more");
            Check.Equal(0, EscortRules.MaxMembers(s, CrewRole.Security, 0), "a Guard none");

            var r = Crew("a", CrewRole.Security, 1);
            Check.Equal(null, Rules.EscortProblem(r, 1, true, 50, "Sergeant Security", null, null, 4), "a free Sergeant may lead");
            Check.That(Rules.EscortProblem(Crew("g", CrewRole.Security, 0), 1, true, 50, "Guard Security", null, null, 4).Contains("is a Guard Security"), "a Guard may not");
            Check.Equal("You already have an escort, led by ZED.", Rules.EscortProblem(r, 1, true, 50, "Sergeant Security", null, "ZED", 4), "one escort per player");
            SquadRules.Join(r, 60);
            Check.Equal("A is in Dee's squad.", Rules.EscortProblem(r, 1, true, 50, "Sergeant Security", "Dee", null, 4), "not someone's squad member");
            EscortRules.Start(r, 50);
            Check.That(!r.InSquad && r.InEscort && r.InGroup && r.GroupLeaderIdentityId == 50 && r.EscortRank == EscortRank.Leader, "leading takes it out of the squad");
            Check.Equal("A already leads your escort.", Rules.EscortProblem(r, 1, true, 50, "Sergeant Security", null, null, 4), "already leading");
            Check.Equal("A is escorting Bo.", Rules.JoinSquadProblem(r, 1, true, 70, "Bo", 0, 4), "an escort can't be taken into a squad");
            Check.That(Rules.StandDownProblem(r, 1, 50) == null && Rules.StandDownProblem(r, 1, 70) != null, "the VIP stands it down");
        }

        private static void Splitting()
        {
            Check.Section("escort patrols");
            var leader = Crew("l", CrewRole.Mercenary, 2);
            EscortRules.Start(leader, 50);
            var none = new List<CrewRecord>();
            Check.That(EscortRules.Split(leader, none) && leader.Patrol == EscortPatrol.Close, "alone, the leader guards close");
            var guard = Crew("g", CrewRole.Security, 0);
            var merc = Crew("m", CrewRole.Mercenary, 1);
            EscortRules.Enlist(guard, leader);
            EscortRules.Enlist(merc, leader);
            var members = new List<CrewRecord> { guard, merc };
            Check.That(EscortRules.Split(leader, members), "the split changes as members arrive");
            Check.That(guard.Patrol == EscortPatrol.Close && leader.Patrol == EscortPatrol.Perimeter && merc.Patrol == EscortPatrol.Perimeter,
                "of three, the guard stays close and the Mercenaries walk the perimeter");
            Check.That(leader.PatrolCount == 2 && merc.PatrolCount == 2 && leader.PatrolIndex != merc.PatrolIndex, "spaced around the perimeter");
            Check.That(!EscortRules.Split(leader, members), "the same members, the same split");
            var second = Crew("s", CrewRole.Mercenary, 0);
            EscortRules.Enlist(second, leader);
            members.Add(second);
            EscortRules.Split(leader, members);
            Check.Equal(2, new[] { leader, guard, merc, second }.Count(r => r.Patrol == EscortPatrol.Close), "of four, two guard close");
            Check.That(guard.Patrol == EscortPatrol.Close && leader.Patrol == EscortPatrol.Close, "the guard and, of the Mercenaries, the leader");
            second.State = CrewState.Standby;
            EscortRules.Split(leader, members);
            Check.That(second.Patrol == EscortPatrol.None && new[] { leader, guard, merc }.Count(r => r.Patrol == EscortPatrol.Close) == 1, "a member on standby is left out until back");
        }

        private static void Recruiting()
        {
            Check.Section("escort recruits");
            var leader = Crew("l", CrewRole.Security, 1);
            EscortRules.Start(leader, 50);
            var reserveLow = Crew("r1", CrewRole.Mercenary, 0, CrewState.Reserve);
            var reserveHigh = Crew("r2", CrewRole.Security, 2, CrewState.Reserve);
            var posted = Crew("p", CrewRole.Security, 2, CrewState.Deployed);
            var medic = Crew("x", CrewRole.Medic, 2, CrewState.Reserve);
            var squad = Crew("q", CrewRole.Mercenary, 2, CrewState.Deployed);
            SquadRules.Join(squad, 50);
            var leftOver = Crew("o", CrewRole.Mercenary, 0);
            leftOver.VipIdentityId = 50;
            leftOver.EscortRank = EscortRank.Leaderless;
            var otherFaction = Crew("f", CrewRole.Security, 2, CrewState.Reserve);
            otherFaction.FactionId = 2;
            var c = EscortRules.Candidates(new[] { leader, reserveLow, reserveHigh, posted, medic, squad, leftOver, otherFaction }, 1, leader);
            Check.Equal("o r2 r1 p", string.Join(" ", c.Select(r => r.Id)), "leaderless first, then reserve fighters by tier, then posted Security");
        }

        private static void Takeover()
        {
            Check.Section("escort takeover");
            var s = Settings.Defaults();
            s.MaxSquadSize = 1;
            var old = Crew("old", CrewRole.Mercenary, 2);
            EscortRules.Start(old, 50);
            var vet = Crew("v", CrewRole.Mercenary, 1);
            var guard = Crew("g", CrewRole.Security, 0);
            var recruit = Crew("r", CrewRole.Mercenary, 0);
            foreach (var m in new[] { vet, guard, recruit })
                EscortRules.Enlist(m, old);
            var gone = new List<CrewRecord>();
            Check.Equal(null, EscortRules.Repair(new List<CrewRecord> { old, vet, guard, recruit }, r => EscortRules.MaxMembers(s, r.Role, r.Tier), gone),
                "with its leader, nothing changes");
            var escort = new List<CrewRecord> { vet, guard, recruit };
            var next = EscortRules.Repair(escort, r => EscortRules.MaxMembers(s, r.Role, r.Tier), gone);
            Check.That(next == vet && vet.EscortRank == EscortRank.Leader && gone.Count == 0, "the Veteran takes over");
            Check.Equal(1, escort.Count(r => r.EscortRank == EscortRank.Member && r.EscortLeaderId == "v"), "with room for one");
            Check.Equal(1, escort.Count(r => r.EscortRank == EscortRank.Leaderless && r.VipIdentityId == 50), "the other carries on leaderless");
            var leftOver = escort.First(r => r.EscortRank == EscortRank.Leaderless);
            Check.Equal(leftOver.Id, EscortRules.Candidates(escort, 1, vet).First().Id, "and is the first recruited back");

            var a = Crew("a", CrewRole.Security, 0);
            var b = Crew("b", CrewRole.Medic, 2);
            var noLead = Crew("n", CrewRole.Security, 2);
            EscortRules.Start(noLead, 60);
            EscortRules.Enlist(a, noLead);
            EscortRules.Enlist(b, noLead);
            var rest = new List<CrewRecord> { a, b };
            Check.That(EscortRules.Repair(rest, r => 4, gone) == null && gone.Count == 2, "nobody who can lead: the escort stands down");
        }

        private static void Reconcile()
        {
            Check.Section("escort reconciler");
            var o = new Observation { FactionExists = true, IdentityExists = true, IdentityIsMember = true, BodyAlive = true, LeaderInFaction = true, LeaderPresent = true };
            var r = Crew("e", CrewRole.Security, 1);
            r.IdentityId = 3;
            EscortRules.Start(r, 9);
            Check.Equal(Decision.Keep, Reconciler.Decide(r, o), "an escort needs no post");
            var gone = o;
            gone.LeaderPresent = false;
            Check.Equal(Decision.SquadWait, Reconciler.Decide(r, gone), "its VIP gone, it waits");
            Check.That(SquadRules.Wait(r, 1, 2, 3) && r.Order == SquadOrder.Hold, "holding where it stands");
            Check.That(SquadRules.Resume(r) && r.Order == SquadOrder.None && !r.Waiting, "the VIP back, it patrols again (no order)");
            var left = o;
            left.LeaderInFaction = false;
            Check.Equal(Decision.SquadStandDown, Reconciler.Decide(r, left), "the VIP left the faction: stand down");
            var a = CrewAssignment.From(r, Settings.Defaults(), null, 77);
            Check.That(a.VipIdentityId == 9 && a.EscortRank == EscortRank.Leader && a.GridId == 77 && a.PostId == 0 && !a.InSquad, "published with its VIP and the VIP's grid");
        }

        private static void Wire()
        {
            Check.Section("escort wire formats");
            var r = Crew("w", CrewRole.Mercenary, 1);
            EscortRules.Start(r, 42);
            var m = Crew("m", CrewRole.Security, 0);
            EscortRules.Enlist(m, r);
            m.Patrol = EscortPatrol.Perimeter;
            m.PatrolIndex = 1;
            m.PatrolCount = 3;
            var back = RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { r, m })).ToList();
            Check.That(back[0].EscortRank == EscortRank.Leader && back[0].VipIdentityId == 42 && back[1].EscortLeaderId == "w" && back[1].Patrol == EscortPatrol.Perimeter
                && back[1].PatrolIndex == 1 && back[1].PatrolCount == 3, "records keep their escort");
            var a = new Assignment { IdentityId = 5, VipIdentityId = 42, EscortRank = EscortRank.Member, Patrol = EscortPatrol.Close, PatrolIndex = 1, PatrolCount = 2 };
            var told = PluginProtocol.Parse(PluginProtocol.Assign(a)).Assignment;
            Check.That(told != null && told.VipIdentityId == 42 && told.EscortRank == EscortRank.Member && told.Patrol == EscortPatrol.Close && told.PatrolIndex == 1 && told.PatrolCount == 2,
                "the plugin is told the escort");
            var q = MessageCodec.Decode(MessageCodec.EncodeRequest(new Request { Kind = RequestKind.Escort, CrewId = "w" })) as Request;
            Check.That(q != null && q.Kind == RequestKind.Escort && q.CrewId == "w", "an escort request survives the wire");
            Check.That(MessageCodec.Decode(MessageCodec.EncodeRequest(new Request { Kind = RequestKind.StandDownEscort })) is Request, "so does standing it down");
            string c;
            Check.That(ChatCommands.TryParse("/hh StandDown   Escort", out c) && c == ChatCommands.StandDownEscort, "/hh standdown escort, any case and spacing");
        }

        private static Request Click(CrewScreenModel m, Rect r, float now)
        {
            m.HandleInput(r.CenterX, r.CenterY, true, false, false, 0, now);
            return m.HandleInput(r.CenterX, r.CenterY, true, true, true, 0, now);
        }

        private static void Screen()
        {
            Check.Section("escort screen");
            float t = 10;
            var sergeant = Crew("s", CrewRole.Security, 1, CrewState.Reserve);
            var guard = Crew("g", CrewRole.Security, 0, CrewState.Reserve);
            var v = new RosterView { FactionId = 1, BlockId = 501, CanManage = true, FactionCap = 8, GridCap = 4, ViewerIdentityId = 50, MaxSquad = 4 };
            v.Records.AddRange(new[] { sergeant, guard });
            v.Titles["s"] = "Sergeant Security";
            v.Titles["g"] = "Guard Security";
            var m = new CrewScreenModel(Panel, new[] { "Default_Astronaut" });
            m.SetView(v, t);
            Click(m, m.RowRect(0), t);
            var q = Click(m, m.EscortButton, t);
            Check.That(q != null && q.Kind == RequestKind.Escort && q.CrewId == "s", "Lead my escort asks the Sergeant to lead");
            m.SetView(v, t + 1);
            Click(m, m.RowRect(1), t + 1);
            Check.That(m.EscortProblem() != null && m.EscortProblem().Contains("Guard Security"), "a Guard can't lead (" + m.EscortProblem() + ")");

            EscortRules.Start(sergeant, 50);
            sergeant.State = CrewState.Deployed;
            m.SetView(v, t + 2);
            Click(m, m.RowRect(0), t + 2);
            Check.That(m.SelectedInMySquad(), "my escort leader is with me");
            var sd = Click(m, m.SquadButton, t + 2);
            Check.That(sd != null && sd.Kind == RequestKind.StandDown && sd.CrewId == "s", "Stand down escort stands its leader down");
            Check.Equal("Escort leader", CrewScreenModel.StateLabel(sergeant), "the list shows the escort leader");
        }
    }
}
