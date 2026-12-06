using System;
using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using HiredHands.Core.Ui;

namespace HiredHands.Harness
{
    /// <summary>Phase 5: posts by role, where crew appear, beds and watches, the codecs, free-time banter and
    /// conversations, the crew screen's post and bed actions, and the scenario hook's messages.</summary>
    public static class PostChecks
    {
        private static readonly Rect Panel = new Rect(0.1f, 0.08f, 0.8f, 0.84f);

        public static void Run()
        {
            Posts();
            Spawning();
            BedAndWatchRules();
            Codecs();
            Clock();
            Conversations();
            Screen();
            Hooks();
        }

        private static CrewRecord Crew(string id, CrewRole role, CrewState state = CrewState.Reserve, long grid = 0)
        {
            return new CrewRecord
            {
                Id = id,
                Name = "Crew " + id,
                FactionId = 10,
                State = state,
                IdentityId = 200 + id.Length,
                Role = role,
                GridId = grid,
                PostId = grid == 0 ? 0 : grid + 1,
                GridName = grid == 0 ? string.Empty : "Grid " + grid,
            };
        }

        private static void Posts()
        {
            Check.Section("posts by role");
            var kinds = new[] { PostKind.Medical, PostKind.Engineering, PostKind.Power, PostKind.Cargo, PostKind.Helm, PostKind.Other };
            Check.That(kinds.All(k => PostRules.MayPost(CrewRole.Security, k)), "security may be posted at any crew block");
            Check.That(!PostRules.MayPost(CrewRole.Security, PostKind.Bed) && !PostRules.MayPost(CrewRole.Security, PostKind.None), "beds and excluded blocks are nobody's post");
            Check.That(PostRules.MayPost(CrewRole.Engineer, PostKind.Engineering) && PostRules.MayPost(CrewRole.Engineer, PostKind.Power), "engineers work at engineering and power blocks");
            Check.That(!PostRules.MayPost(CrewRole.Engineer, PostKind.Cargo) && !PostRules.MayPost(CrewRole.Engineer, PostKind.Other), "but not at cargo or other blocks");
            Check.That(kinds.Where(k => PostRules.MayPost(CrewRole.Medic, k)).SequenceEqual(new[] { PostKind.Medical }), "medics only at medical rooms and survival kits");
            Check.That(kinds.Where(k => PostRules.MayPost(CrewRole.Quartermaster, k)).SequenceEqual(new[] { PostKind.Cargo }), "quartermasters only at cargo");
            Check.That(kinds.Where(k => PostRules.MayPost(CrewRole.Pilot, k)).SequenceEqual(new[] { PostKind.Helm }), "pilots only at the helm");
            Check.That(!kinds.Any(k => PostRules.MayPost(CrewRole.Mercenary, k)), "mercenaries have no post");

            var eng = Crew("e", CrewRole.Engineer);
            Check.That(Rules.PostProblem(eng, PostKind.Power, string.Empty) == null, "an engineer can be posted at a reactor");
            string wrong = Rules.PostProblem(eng, PostKind.Cargo, string.Empty);
            Check.That(wrong != null && wrong.Contains("Engineer") && wrong.Contains("assembler"), "the refusal names the role and where it may go (" + wrong + ")");
            Check.That(Rules.PostProblem(eng, PostKind.Bed, string.Empty).Contains("bed"), "a bed is refused as a post");
            Check.That(Rules.PostProblem(eng, PostKind.Power, "Crew x").Contains("already Crew x's post"), "one crew member per post");
            Check.That(Rules.PostProblem(eng, PostKind.Power, eng.Name) == null, "posting someone again at their own post is fine");
        }

        private static void Spawning()
        {
            Check.Section("where crew appear");
            Check.Equal(SpawnPoint.Medical, SpawnRules.Choose(true, true, true, true), "the first time at the medical room, even with a bed");
            Check.Equal(SpawnPoint.Post, SpawnRules.Choose(true, true, false, true), "the first time without a medical room: beside the post");
            Check.Equal(SpawnPoint.Bed, SpawnRules.Choose(false, true, true, true), "later at the bed");
            Check.Equal(SpawnPoint.Medical, SpawnRules.Choose(false, false, true, true), "later without a bed: the medical room");
            Check.Equal(SpawnPoint.Post, SpawnRules.Choose(false, false, false, true), "with neither: beside the post");
            Check.Equal(SpawnPoint.None, SpawnRules.Choose(false, false, false, false), "nowhere at all: refused");
        }

        private static void BedAndWatchRules()
        {
            Check.Section("beds and watches");
            var reserve = Crew("r", CrewRole.Security);
            var posted = Crew("p", CrewRole.Security, CrewState.Deployed, 500);
            Check.That(Rules.BedProblem(reserve, 10, true, null, true, string.Empty).Contains("Post"), "a bed needs a post first");
            Check.That(Rules.BedProblem(posted, 10, true, null, false, string.Empty).Contains("Grid 500"), "a bed on another grid is refused, naming the post grid");
            Check.That(Rules.BedProblem(posted, 10, true, null, true, "Crew q").Contains("already Crew q's"), "one crew member per bed");
            Check.That(Rules.BedProblem(posted, 10, true, null, true, posted.Name).Contains("already"), "a bed already theirs is said so");
            Check.Equal("Unpowered.", Rules.BedProblem(posted, 10, true, "Unpowered.", true, string.Empty), "the block's own problem comes first");
            Check.That(Rules.BedProblem(posted, 11, true, null, true, string.Empty) != null, "another faction's crew can't be given a bed");
            Check.That(Rules.BedProblem(posted, 10, false, null, true, string.Empty) != null, "only managers give beds");
            Check.That(Rules.BedProblem(posted, 10, true, null, true, string.Empty) == null, "a posted crew member gets a free bed on their grid");
            var squad = Crew("s", CrewRole.Mercenary, CrewState.Deployed, 500);
            squad.LeaderIdentityId = 77;
            Check.That(squad.InSquad && Rules.BedProblem(squad, 10, true, null, true, string.Empty) != null, "squad members get no bed");

            Check.That(Rules.ClearBedProblem(posted, 10, true).Contains("no bed"), "no bed to take away");
            posted.BedId = 600;
            Check.That(Rules.ClearBedProblem(posted, 10, true) == null, "a bed can be taken away");
            Check.That(Rules.WatchProblem(posted, 10, true, 2) == null && Rules.WatchProblem(posted, 10, true, 0) == null, "watches 0 to 2 are fine");
            Check.That(Rules.WatchProblem(posted, 10, true, 3) != null && Rules.WatchProblem(posted, 10, true, -1) != null, "there are only three watches");
            Check.That(Rules.WatchProblem(posted, 10, false, 1) != null, "only managers set watches");
        }

        private static void Codecs()
        {
            Check.Section("post codecs");
            var r = Crew("c", CrewRole.Engineer, CrewState.Deployed, 500);
            r.BedId = 610;
            r.Watch = 2;
            r.HasDeployed = true;
            var back = RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { r })).Single();
            Check.That(back.HasDeployed && back.PostId == 501 && back.BedId == 610 && back.Watch == 2, "a record keeps its post, bed, watch and first deployment");
            r.HasDeployed = false;
            Check.That(!RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { r })).Single().HasDeployed, "a record not yet deployed stays so");

            // A record saved before Phase 5: 30 fields, a spawn block and no post.
            var old = Crew("o", CrewRole.Security, CrewState.Standby, 700);
            old.PostId = 0;
            old.SpawnBlockId = 777;
            var row = TextCodec.Parse(RecordCodec.WriteAll(new[] { old })).Single().Take(30).ToArray();
            var migrated = RecordCodec.Read(row);
            Check.That(migrated != null && migrated.PostId == 777 && migrated.HasDeployed, "an old assigned record's spawn block becomes its post, and it has deployed");
            var oldReserve = Crew("v", CrewRole.Security);
            var reserveRow = TextCodec.Parse(RecordCodec.WriteAll(new[] { oldReserve })).Single().Take(30).ToArray();
            Check.That(!RecordCodec.Read(reserveRow).HasDeployed, "an old reserve record first appears at a medical room");

            var q = MessageCodec.Decode(MessageCodec.EncodeRequest(new Request { Kind = RequestKind.SetWatch, CrewId = "c", BlockId = 9, Watch = 2 })) as Request;
            Check.That(q != null && q.Kind == RequestKind.SetWatch && q.Watch == 2 && q.BlockId == 9, "a watch request keeps its watch");
            foreach (var kind in new[] { RequestKind.AssignBed, RequestKind.ClearBed, RequestKind.PostsQuery })
                Check.That(MessageCodec.Decode(MessageCodec.EncodeRequest(new Request { Kind = kind })) is Request, kind + " requests are accepted");

            var v = new RosterView { FactionId = 10, BlockId = 5, BlockKind = PostKind.Power };
            v.Records.Add(r);
            v.Titles["c"] = "Chief Engineer";
            v.BlockNames[501] = "Reactor, \"main\"";
            v.BlockNames[610] = "Bunk 2";
            var vb = MessageCodec.Decode(MessageCodec.EncodeView(v)) as RosterView;
            Check.That(vb != null && vb.BlockKind == PostKind.Power, "the view keeps the block's kind");
            Check.That(vb != null && vb.Titles.Count == 1 && vb.Titles["c"] == "Chief Engineer", "the view keeps the titles");
            Check.That(vb != null && vb.BlockNames.Count == 2 && vb.BlockNames[501] == "Reactor, \"main\"" && vb.BlockNames[610] == "Bunk 2", "the view keeps the block names");

            var posts = new Dictionary<long, string> { { 501, "Crew: Crew c (post)" }, { 610, "Crew: Crew c (bed), Crew d (post)" } };
            var pb = MessageCodec.Decode(MessageCodec.EncodePosts(posts)) as Dictionary<long, string>;
            Check.That(pb != null && pb.Count == 2 && pb[501] == posts[501] && pb[610] == posts[610], "the post lines arrive whole");
            var none = MessageCodec.Decode(MessageCodec.EncodePosts(new Dictionary<long, string>())) as Dictionary<long, string>;
            Check.That(none != null && none.Count == 0, "no posts is an empty list, not nothing");
        }

        private static void Clock()
        {
            Check.Section("banter clock");
            var rng = new Random(5);
            var c = new BanterClock();
            Check.That(!c.IsDue(0, rng), "the first look only sets the clock");
            Check.That(!c.IsDue(BanterClock.MinGapSeconds - 1, rng), "nobody talks before the shortest gap");
            Check.That(c.IsDue(BanterClock.MaxGapSeconds + 1, rng), "someone may talk after the longest gap");
            double t = 1000;
            var lines = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("a", "one"),
                new KeyValuePair<string, string>("b", "two"),
                new KeyValuePair<string, string>("a", "three"),
            };
            c.Play(lines, t, rng);
            Check.That(!c.IsDue(t + 10000, rng), "no new cluster while one is still being said");
            var first = c.TakeDue(t);
            Check.That(first.Count == 1 && first[0].Text == "one", "the first line is said at once");
            Check.Equal(0, c.TakeDue(t + BanterClock.MinPauseSeconds - 0.01).Count, "the next waits at least the shortest pause");
            var second = c.TakeDue(t + BanterClock.MaxPauseSeconds);
            Check.That(second.Count == 1 && second[0].Text == "two", "and comes within the longest pause");
            var rest = c.TakeDue(t + (2 * BanterClock.MaxPauseSeconds));
            Check.That(rest.Count == 1 && rest[0].CrewId == "a" && c.Pending == 0, "the lines come one at a time, in order");
            double end = t + (2 * BanterClock.MaxPauseSeconds);
            Check.That(!c.IsDue(end + BanterClock.MinGapSeconds - 1, rng) && c.IsDue(end + BanterClock.MaxGapSeconds + 1, rng), "the next cluster comes a gap after the last line");

            c.Skip(5000);
            Check.That(!c.IsDue(5000 + BanterClock.RetrySeconds - 1, rng) && c.IsDue(5000 + BanterClock.RetrySeconds, rng), "with nobody to hear, it looks again a minute later");
            c.Play(lines, 6000, rng);
            c.Silence("a");
            var left = c.TakeDue(7000);
            Check.That(left.Count == 1 && left[0].CrewId == "b", "a silenced crew member's lines are dropped");
        }

        private static RadioSpeaker Speaker(string name, CrewRole role, params string[] models)
        {
            var s = new RadioSpeaker { Name = name, Role = role, Gender = "Male" };
            s.Models.AddRange(models);
            return s;
        }

        private static RadioConversation Talk(string name, params string[][] partRoles)
        {
            var c = new RadioConversation { Name = name };
            foreach (var roles in partRoles)
            {
                var p = new RadioConversationPart();
                p.Roles.AddRange(roles);
                c.Parts.Add(p);
            }

            return c;
        }

        private static void Conversations()
        {
            Check.Section("conversations");
            var morning = Talk("Morning", new[] { "Security" }, new string[0]);
            morning.Lines.Add(new RadioLineEntry { Part = 1, Text = "Morning, {0}." });
            morning.Lines.Add(new RadioLineEntry { Part = 2, Text = "Morning, {0}. Coffee?" });
            morning.Lines.Add(new RadioLineEntry { Part = 1, Text = "Please." });
            var catalog = new RadioCatalog();
            var warnings = new List<string>();
            var file = new RadioLineFile();
            file.Conversations.Add(morning);
            Check.Equal(1, catalog.Add(file, "test", warnings), "a good conversation is added");
            Check.Equal(0, warnings.Count, "without warnings");

            var ann = Speaker("Ann", CrewRole.Security, "Default_Astronaut_Female");
            var bo = Speaker("Bo", CrewRole.Engineer, "Default_Astronaut");
            var script = catalog.Converse(new List<RadioSpeaker> { bo, ann }, 0, 0);
            Check.That(script != null && script.Count == 3, "two crew who fit the parts talk");
            Check.That(script != null && script[0].Speaker == 1 && script[0].Text == "Morning, Bo.", "the part is cast by role, and {0} names the one spoken to (" + (script == null ? "-" : script[0].Text) + ")");
            Check.That(script != null && script[1].Speaker == 0 && script[1].Text == "Morning, Ann. Coffee?", "the reply names the one who spoke before");
            Check.That(script != null && script[2].Speaker == 1, "a part speaks again in turn");
            Check.That(catalog.Converse(new List<RadioSpeaker> { bo, Speaker("Cy", CrewRole.Engineer) }, 0, 0) == null, "nobody to take a role's part: no conversation");
            Check.That(catalog.Converse(new List<RadioSpeaker> { ann }, 0, 0) == null, "one crew member alone holds no conversation");

            // A droid line set that replaces banter keeps droids out of everyone's talk, except talks written for them.
            var droids = new RadioLineSet { Name = "Droids", Replace = true };
            droids.Models.Add("B1_Droid");
            droids.Lines.Add(new RadioLineEntry { Event = RadioLines.Banter, Text = "Roger roger." });
            var droidTalk = Talk("Droid talk", new string[0], new string[0]);
            droidTalk.Parts[0].Models.Add("B1_Droid");
            droidTalk.Parts[1].Models.Add("B1_Droid");
            droidTalk.Lines.Add(new RadioLineEntry { Part = 1, Text = "Roger roger." });
            droidTalk.Lines.Add(new RadioLineEntry { Part = 2, Text = "Uh, roger roger." });
            var dfile = new RadioLineFile();
            dfile.Sets.Add(droids);
            dfile.Conversations.Add(droidTalk);
            catalog.Add(dfile, "droids", warnings);
            var d1 = Speaker("OOM-9", CrewRole.Security, "B1_Droid");
            var d2 = Speaker("OOM-10", CrewRole.Engineer, "B1_Droid");
            Check.That(catalog.Converse(new List<RadioSpeaker> { d1, bo }, 0, 0) == null, "a droid doesn't take a part written for anyone");
            var droidScript = catalog.Converse(new List<RadioSpeaker> { d1, d2 }, 0.99, 0);
            Check.That(droidScript != null && droidScript[0].Text == "Roger roger.", "droids talk in their own conversations");

            Check.Section("conversation files");
            var bad = new RadioLineFile();
            var solo = Talk("Solo", new string[0]);
            solo.Lines.Add(new RadioLineEntry { Part = 1, Text = "Hm." });
            var five = Talk("Crowd", new string[0], new string[0], new string[0], new string[0], new string[0]);
            var mute = Talk("Mute", new string[0], new string[0]);
            mute.Lines.Add(new RadioLineEntry { Part = 1, Text = "Hello?" });
            var stray = Talk("Stray", new string[0], new string[0]);
            stray.Lines.Add(new RadioLineEntry { Part = 1, Text = "A." });
            stray.Lines.Add(new RadioLineEntry { Part = 2, Text = "B." });
            stray.Lines.Add(new RadioLineEntry { Part = 3, Text = "C." });
            var badRole = Talk("Bad role", new[] { "Butler" }, new string[0]);
            badRole.Lines.Add(new RadioLineEntry { Part = 1, Text = "A." });
            badRole.Lines.Add(new RadioLineEntry { Part = 2, Text = "B." });
            bad.Conversations.AddRange(new[] { solo, five, mute, stray, badRole });
            var w = new List<string>();
            var fresh = new RadioCatalog();
            Check.Equal(1, fresh.Add(bad, "bad.xml", w), "only the conversation with a stray line survives");
            Check.That(w.Any(x => x.Contains("Solo") && x.Contains("2 to 4")), "one part is too few");
            Check.That(w.Any(x => x.Contains("Crowd") && x.Contains("2 to 4")), "five parts are too many");
            Check.That(w.Any(x => x.Contains("Mute") && x.Contains("never speaks")), "every part must speak");
            Check.That(w.Any(x => x.Contains("'C.'") && x.Contains("Part 3")), "a line for a part that doesn't exist is dropped");
            Check.That(w.Any(x => x.Contains("Bad role")), "unknown roles are reported");
            Check.That(w.All(x => x.Contains("bad.xml conversation")), "every warning names the file");
            Check.Equal(2, fresh.LineCount, "the stray line is gone, the other two stay");
        }

        private static RosterView View(PostKind kind, params CrewRecord[] records)
        {
            var v = new RosterView { FactionId = 10, FactionTag = "ABC", BlockId = 501, GridId = 500, GridName = "Home", FactionCap = 8, GridCap = 4, CanManage = true, BlockKind = kind };
            v.Records.AddRange(records);
            for (int i = 0; i < CrewRoles.Count; i++)
                v.RoleGridCaps.Add(4);
            return v;
        }

        private static Request Click(CrewScreenModel m, Rect r, float now)
        {
            m.HandleInput(r.CenterX, r.CenterY, true, false, false, 0, now);
            return m.HandleInput(r.CenterX, r.CenterY, true, true, true, 0, now);
        }

        private static bool Draws(CrewScreenModel m, string text, float now)
        {
            return m.BuildDrawList(now).Any(d => d.Kind == DrawKind.Text && d.Text != null && d.Text.Contains(text));
        }

        private static void Screen()
        {
            Check.Section("screen posts and beds");
            float t = 50;
            var medic = Crew("m", CrewRole.Medic);
            var guard = Crew("g", CrewRole.Security, CrewState.Deployed, 500);
            guard.PostId = 777;
            guard.BedId = 610;
            guard.Watch = 1;
            var m = new CrewScreenModel(Panel, new[] { "Default_Astronaut" });
            var v = View(PostKind.Engineering, medic, guard);
            v.Titles["g"] = "Warden Security";
            v.BlockNames[777] = "Door 3";
            v.BlockNames[610] = "Bunk 2";
            m.SetView(v, t);
            Click(m, m.RowRect(0), t);
            string p = m.AssignProblem();
            Check.That(p != null && p.Contains("medical room"), "a medic can't be posted at an assembler (" + p + ")");
            Check.That(Draws(m, "Post here", t), "the assign button says Post here");
            Check.That(Draws(m, "Warden Security", t), "the list shows the server's titles");
            Check.That(Draws(m, "Medic", t), "and the role when there is no title");

            Click(m, m.RowRect(1), t);
            Check.Equal(1, m.Watch, "the watch button starts at the selected crew member's watch");
            Check.That(Draws(m, "Post: Door 3", t) && Draws(m, "Bed: Bunk 2", t) && Draws(m, "Watch 2", t), "the detail shows post, bed and watch by name");
            var q = Click(m, m.WatchButton, t);
            Check.That(q != null && q.Kind == RequestKind.SetWatch && q.Watch == 2 && q.CrewId == "g", "the watch button moves an assigned crew member to the next watch");
            m.SetView(v, t + 1);
            Click(m, m.RowRect(1), t + 1);
            var clear = Click(m, m.ClearBedButton, t + 1);
            Check.That(clear != null && clear.Kind == RequestKind.ClearBed && clear.CrewId == "g", "the bed can be taken away");
            m.SetView(v, t + 2);
            Click(m, m.RowRect(0), t + 2);
            Check.That(m.ClearBedProblem() != null && Click(m, m.ClearBedButton, t + 2) == null, "no bed, nothing to take away");
            Check.That(Click(m, m.WatchButton, t + 2) == null && m.Watch == 1, "a reserve crew member's watch is chosen for the next posting, without a request");

            var med = View(PostKind.Medical, medic);
            m.SetView(med, t + 3);
            Click(m, m.RowRect(0), t + 3);
            Click(m, m.WatchButton, t + 3);
            var assign = Click(m, m.AssignButton, t + 3);
            Check.That(assign != null && assign.Kind == RequestKind.Assign && assign.Watch == 1 && assign.BlockId == 501, "posting sends the chosen watch");

            var bedView = View(PostKind.Bed, guard);
            bedView.GridId = 500;
            bedView.BlockId = 611;
            m.SetView(bedView, t + 4);
            Click(m, m.RowRect(0), t + 4);
            Check.That(Draws(m, "Bed here", t + 4), "on a bed the button says Bed here");
            var bed = Click(m, m.AssignButton, t + 4);
            Check.That(bed != null && bed.Kind == RequestKind.AssignBed && bed.BlockId == 611, "and gives the bed");
            var taken = View(PostKind.Bed, guard, medic);
            taken.BlockId = 610;
            m.SetView(taken, t + 5);
            Click(m, m.RowRect(0), t + 5);
            Check.That(m.AssignProblem() != null && m.AssignProblem().Contains("already"), "a bed already theirs can't be given again");
            Click(m, m.RowRect(1), t + 5);
            Check.That(m.AssignProblem() != null && m.AssignProblem().Contains("Post"), "a reserve crew member gets no bed");
        }

        private static void Hooks()
        {
            Check.Section("scenario hooks");
            var hire = TestHooks.Parse(TestHooks.Hire(42, CrewRole.Engineer, 2, "Jo Smith"));
            Check.That(hire != null && hire[0] == TestHooks.HireTag && TextCodec.ReadLong(hire, 1) == 42 && TextCodec.ReadInt(hire, 2) == (int)CrewRole.Engineer && TextCodec.ReadInt(hire, 3) == 2 && hire[4] == "Jo Smith", "a hire carries hirer, role, tier and name");
            var q = new Request { Kind = RequestKind.Assign, CrewId = "abc", BlockId = 9001, Watch = 1 };
            var req = TestHooks.Parse(TestHooks.AsPlayer(43, q));
            var inner = req == null ? null : MessageCodec.Decode(req[2]) as Request;
            Check.That(req != null && req[0] == TestHooks.RequestTag && TextCodec.ReadLong(req, 1) == 43, "a request carries the player's identity");
            Check.That(inner != null && inner.Kind == RequestKind.Assign && inner.CrewId == "abc" && inner.BlockId == 9001 && inner.Watch == 1, "and the request whole");
            Check.That(TestHooks.Parse(12) == null && TestHooks.Parse("hello") == null && TestHooks.Parse(null) == null, "other mod messages are ignored");
            Check.That(!new Settings().ScenarioHooks && !Settings.Defaults().ScenarioHooks, "scenario hooks are off by default");
        }
    }
}
