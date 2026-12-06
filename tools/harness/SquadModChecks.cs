using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using HiredHands.Core.Ui;

namespace HiredHands.Harness
{
    /// <summary>Phase 7, the mod's side of squads: joining, orders, waiting for a gone leader, standing down, the
    /// reconciler's squad branch, chat words and order keys (user decisions 2026-11-27).</summary>
    public static class SquadModChecks
    {
        public static void Run()
        {
            Orders();
            Waiting();
            Problems();
            Reconcile();
            Words();
            Keys();
            Screen();
        }

        private static void Orders()
        {
            Check.Section("squad orders");
            var r = new CrewRecord { Name = "Ann", Role = CrewRole.Mercenary };
            SquadRules.Join(r, 77);
            Check.That(r.InSquad && r.LeaderIdentityId == 77 && r.Order == SquadOrder.Follow && !r.Waiting, "joining follows the leader");
            SquadRules.Give(r, SquadOrder.Hold, 0, 1, 2, 3);
            Check.That(r.Order == SquadOrder.Hold && r.HoldX == 1 && r.HoldZ == 3, "hold takes the leader's spot");
            SquadRules.Give(r, SquadOrder.Attack, 555, 0, 0, 0);
            Check.That(r.Order == SquadOrder.Attack && r.TargetEntityId == 555 && r.ResumeOrder == SquadOrder.Hold, "attack remembers the hold to go back to");
            SquadRules.Give(r, SquadOrder.Attack, 556, 0, 0, 0);
            Check.That(r.TargetEntityId == 556 && r.ResumeOrder == SquadOrder.Hold, "a second attack keeps the first order to go back to");
            Check.Equal(SquadOrder.Hold, SquadRules.Effective(r.Order, r.ResumeOrder, true, r.Role), "the target down, back to holding");
            Check.Equal(SquadOrder.Attack, SquadRules.Effective(r.Order, r.ResumeOrder, false, CrewRole.Security), "a guard attacks");
            Check.Equal(SquadOrder.Hold, SquadRules.Effective(r.Order, r.ResumeOrder, false, CrewRole.Medic), "a medic keeps supporting instead (the order before)");
            Check.Equal(SquadOrder.Follow, SquadRules.Effective(SquadOrder.Attack, SquadOrder.None, false, CrewRole.Engineer), "an engineer told to attack keeps following");
            Check.That(SquadRules.Fights(CrewRole.Security) && SquadRules.Fights(CrewRole.Mercenary) && !SquadRules.Fights(CrewRole.Pilot) && !SquadRules.Fights(CrewRole.Quartermaster),
                "only Security and Mercenaries chase");
            SquadRules.Leave(r);
            Check.That(!r.InSquad && r.Order == SquadOrder.None && r.TargetEntityId == 0, "leaving clears the squad fields");
        }

        private static void Waiting()
        {
            Check.Section("squad waiting");
            var r = new CrewRecord { Name = "Bo" };
            SquadRules.Join(r, 5);
            Check.That(SquadRules.Wait(r, 10, 20, 30), "a following member waits when its leader is gone");
            Check.That(r.Waiting && r.Order == SquadOrder.Hold && r.HoldY == 20, "holding where it stands");
            Check.That(!SquadRules.Wait(r, 0, 0, 0) && r.HoldY == 20, "and keeps that spot");
            Check.That(SquadRules.Resume(r) && !r.Waiting && r.Order == SquadOrder.Follow, "the leader back, it follows again");
            Check.That(!SquadRules.Resume(r), "resuming twice changes nothing");
            SquadRules.Give(r, SquadOrder.Hold, 0, 7, 7, 7);
            Check.That(!SquadRules.Wait(r, 1, 1, 1) && !r.Waiting && r.HoldX == 7, "a member holding at the leader's order keeps its point and doesn't wait");
            SquadRules.Give(r, SquadOrder.Attack, 9, 0, 0, 0);
            Check.That(SquadRules.Wait(r, 2, 2, 2) && r.TargetEntityId == 0, "an attack is dropped when the leader goes");
            SquadRules.Wait(r, 3, 3, 3);
            SquadRules.Give(r, SquadOrder.Regroup, 0, 0, 0, 0);
            Check.That(!r.Waiting && r.Order == SquadOrder.Regroup, "a new order ends waiting");
        }

        private static void Problems()
        {
            Check.Section("squad rules");
            var r = new CrewRecord { Id = "a", Name = "Cy", FactionId = 1 };
            Check.That(Rules.JoinSquadProblem(r, 1, true, 50, null, 0, 4) == null, "a manager takes a free crew member");
            Check.That(Rules.JoinSquadProblem(r, 2, true, 50, null, 0, 4) != null && Rules.JoinSquadProblem(r, 1, false, 50, null, 0, 4) != null, "not another faction's, not without manage rights");
            Check.Equal("Your squad is full (4 of 4).", Rules.JoinSquadProblem(r, 1, true, 50, null, 4, 4), "the squad size is capped");
            Check.Equal("This server doesn't allow squads.", Rules.JoinSquadProblem(r, 1, true, 50, null, 0, 0), "a size of 0 turns squads off");
            r.LeaderIdentityId = 50;
            Check.Equal("Cy is already in your squad.", Rules.JoinSquadProblem(r, 1, true, 50, null, 1, 4), "already yours");
            Check.Equal("Cy is in Dee's squad.", Rules.JoinSquadProblem(r, 1, true, 60, "Dee", 0, 4), "someone else's");
            Check.That(Rules.StandDownProblem(r, 1, 50) == null && Rules.StandDownProblem(r, 1, 60) != null, "only the leader stands a member down");
            Check.That(Rules.OrderProblem(0, SquadOrder.Follow, null).StartsWith("You have no squad"), "no squad, no orders");
            Check.That(Rules.OrderProblem(2, SquadOrder.Attack, "x") == "x" && Rules.OrderProblem(2, SquadOrder.Hold, "x") == null, "only an attack needs a target");
            Check.That(Rules.TargetProblem(false, false, 0).StartsWith("Aim at") && Rules.TargetProblem(true, true, 1) == "That's a friend." &&
                Rules.TargetProblem(true, false, 501).Contains("too far") && Rules.TargetProblem(true, false, 499) == null, "a target is seen, not a friend, and within 500 m");
        }

        private static void Reconcile()
        {
            Check.Section("squad reconciler");
            var o = new Observation { FactionExists = true, IdentityExists = true, IdentityIsMember = true, BodyAlive = true, LeaderInFaction = true, LeaderPresent = true };
            var r = new CrewRecord { State = CrewState.Deployed, IdentityId = 3 };
            SquadRules.Join(r, 9);
            Check.Equal(Decision.Keep, Reconciler.Decide(r, o), "a squad member needs no post");
            var gone = o;
            gone.LeaderPresent = false;
            Check.Equal(Decision.SquadWait, Reconciler.Decide(r, gone), "its leader gone, it waits");
            r.Waiting = true;
            Check.Equal(Decision.Keep, Reconciler.Decide(r, gone), "once");
            Check.Equal(Decision.SquadResume, Reconciler.Decide(r, o), "the leader back, it resumes");
            r.Waiting = false;
            SquadRules.Give(r, SquadOrder.Hold, 0, 0, 0, 0);
            Check.Equal(Decision.Keep, Reconciler.Decide(r, gone), "holding at an order, it doesn't wait");
            var left = o;
            left.LeaderInFaction = false;
            Check.Equal(Decision.SquadStandDown, Reconciler.Decide(r, left), "the leader left the faction: stand down");
            var lost = o;
            lost.BodyAlive = false;
            Check.Equal(Decision.BodyLostToStandby, Reconciler.Decide(r, lost), "the game removed its body: stand by for the leader");
            lost.LeaderInFaction = false;
            Check.Equal(Decision.SquadStandDown, Reconciler.Decide(r, lost), "body and leader gone: stand down");
            var died = o;
            died.BodyDied = true;
            Check.Equal(Decision.Died, Reconciler.Decide(r, died), "death is still final");

            r.State = CrewState.Standby;
            var s = new Observation { FactionExists = true, IdentityExists = true, IdentityIsMember = true, LeaderInFaction = true, LeaderPresent = true, SpawnNearLeader = true };
            Check.Equal(Decision.Redeploy, Reconciler.Decide(r, s), "standing by, it reappears by the leader at a kit near them");
            s.SpawnNearLeader = false;
            Check.Equal(Decision.Keep, Reconciler.Decide(r, s), "no kit near the leader: it keeps waiting");
            s.SpawnNearLeader = true;
            s.LeaderPresent = false;
            Check.Equal(Decision.Keep, Reconciler.Decide(r, s), "nor while the leader is away");
            s.LeaderInFaction = false;
            Check.Equal(Decision.SquadStandDown, Reconciler.Decide(r, s), "leader left: stand down");
            Check.Equal(Decision.Keep, Reconciler.Decide(r, new Observation { FactionExists = true, IdentityExists = true, IdentityIsMember = true, LeaderInFaction = true }),
                "the post checks don't apply to a squad member on standby");

            var posted = new CrewRecord { State = CrewState.Deployed, IdentityId = 3 };
            Check.Equal(Decision.PostGone, Reconciler.Decide(posted, new Observation { FactionExists = true, IdentityExists = true, IdentityIsMember = true, BodyAlive = true }),
                "posted crew still need their post");
        }

        private static void Words()
        {
            Check.Section("squad chat words");
            string c;
            Check.That(ChatCommands.TryParse("/hh Hold", out c) && ChatCommands.OrderOf(c) == SquadOrder.Hold, "/hh hold is an order");
            Check.That(ChatCommands.OrderOf("attack") == SquadOrder.Attack && ChatCommands.OrderOf("regroup") == SquadOrder.Regroup && ChatCommands.OrderOf("follow") == SquadOrder.Follow,
                "follow, attack and regroup too");
            Check.Equal(SquadOrder.None, ChatCommands.OrderOf(ChatCommands.Squad), "squad isn't an order");
            Check.That(ChatCommands.Help.Contains("/hh standdown") && ChatCommands.Help.Contains("Ctrl+Alt+F"), "help names the squad commands and keys");

            var q = new Request { Kind = RequestKind.SquadOrder, Order = SquadOrder.Attack, BlockId = 42 };
            var back = MessageCodec.Decode(MessageCodec.EncodeRequest(q)) as Request;
            Check.That(back != null && back.Kind == RequestKind.SquadOrder && back.Order == SquadOrder.Attack && back.BlockId == 42, "an order request survives the wire");
            Check.That(MessageCodec.Decode(MessageCodec.EncodeRequest(new Request { Kind = RequestKind.SquadStatus })) is Request, "so does a status query");

            var rec = new CrewRecord { Id = "w", Name = "Wy", Waiting = true };
            Check.That(RecordCodec.ReadAll(RecordCodec.WriteAll(new[] { rec })).First().Waiting, "the record keeps waiting");
        }

        private static void Keys()
        {
            Check.Section("squad keys");
            var d = new KeyBindings();
            Check.Equal("Ctrl+Alt+F", d.Of(SquadOrder.Follow).ToString(), "Follow defaults to Ctrl+Alt+F");
            var problems = new List<string>();
            var k = KeyBindings.Parse("# mine\nhold = shift+NumPad5\nAttack=Ctrl+\nBogus=F1\n", problems);
            Check.That(k.Of(SquadOrder.Hold).Shift && !k.Of(SquadOrder.Hold).Ctrl && k.Of(SquadOrder.Hold).Key == "NumPad5", "a line rebinds its order");
            Check.Equal("Ctrl+Alt+A", k.Of(SquadOrder.Attack).ToString(), "a bad line keeps the default");
            Check.Equal(2, problems.Count, "and is reported (" + string.Join(" | ", problems) + ")");
            var round = KeyBindings.Parse(k.Write(), null);
            Check.That(KeyBindings.Orders.All(o => round.Of(o).ToString() == k.Of(o).ToString()), "the written file reads back the same");
            Check.That(d.Describe().StartsWith("Follow Ctrl+Alt+F, Hold Ctrl+Alt+H"), "keys are described in words");
        }

        private static readonly Rect Panel = new Rect(0.1f, 0.08f, 0.8f, 0.84f);

        private static Request Click(CrewScreenModel m, Rect r, float now)
        {
            m.HandleInput(r.CenterX, r.CenterY, true, false, false, 0, now);
            return m.HandleInput(r.CenterX, r.CenterY, true, true, true, 0, now);
        }

        private static void Screen()
        {
            Check.Section("squad screen");
            float t = 10;
            var free = new CrewRecord { Id = "f", Name = "Free", FactionId = 10, Role = CrewRole.Mercenary };
            var mine = new CrewRecord { Id = "m", Name = "Mine", FactionId = 10, State = CrewState.Deployed, GridName = "Home" };
            SquadRules.Join(mine, 50);
            var theirs = new CrewRecord { Id = "t", Name = "Theirs", FactionId = 10, State = CrewState.Deployed };
            SquadRules.Join(theirs, 60);
            var v = new RosterView { FactionId = 10, FactionTag = "ABC", BlockId = 501, CanManage = true, FactionCap = 8, GridCap = 4, ViewerIdentityId = 50, MaxSquad = 2 };
            v.Records.AddRange(new[] { free, mine, theirs });
            v.LeaderNames[60] = "Dee";
            var back = MessageCodec.Decode(MessageCodec.EncodeView(v)) as RosterView;
            Check.That(back != null && back.ViewerIdentityId == 50 && back.MaxSquad == 2 && back.LeaderName(60) == "Dee" && back.SquadSize() == 1,
                "the view carries the viewer, the squad cap and leader names");

            var m = new CrewScreenModel(Panel, new[] { "Default_Astronaut" });
            m.SetView(back, t);
            Click(m, m.RowRect(0), t);
            var q = Click(m, m.SquadButton, t);
            Check.That(q != null && q.Kind == RequestKind.JoinSquad && q.CrewId == "f", "Take into my squad asks to join");

            m.SetView(back, t + 1);
            Click(m, m.RowRect(1), t + 1);
            Check.That(m.SelectedInMySquad() && m.SquadProblem() == null, "a member of my squad can be stood down");
            var sd = Click(m, m.SquadButton, t + 1);
            Check.That(sd != null && sd.Kind == RequestKind.StandDown && sd.CrewId == "m", "Stand down names the member");
            Check.Equal("With a squad", CrewScreenModel.StateLabel(mine), "the list shows squad members as with a squad");

            m.SetView(back, t + 2);
            Click(m, m.RowRect(2), t + 2);
            Check.Equal("Theirs is in Dee's squad.", m.SquadProblem(), "someone else's squad member can't be taken");

            back.MaxSquad = 1;
            m.SetView(back, t + 3);
            Click(m, m.RowRect(0), t + 3);
            Check.Equal("Your squad is full (1 of 1).", m.SquadProblem(), "a full squad takes no one else");
        }
    }
}
