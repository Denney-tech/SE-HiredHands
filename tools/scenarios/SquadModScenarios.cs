using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// Squads through the mod's server (Phase 7; user decisions 2026-11-27), with the station bot (a faction member with
    /// a body) standing in for the leader: a Mercenary taken from reserve appears at the survival kit near the leader,
    /// following, its work grid the leader's; orders and status are answered; with the leader gone it holds where it is
    /// and follows again when the leader is back; stood down without a post, it goes back to reserve.
    /// </summary>
    public sealed class SquadJoinsThroughTheMod : ModHookScenario
    {
        public override int MaxFrames => 4000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpHooked(new Vector3D(5000, 0, 4200), "HSJ"))
                yield return w;
            if (!Hooked)
                yield break;
            long leader = Identity;
            string merc = Hire(CrewRole.Mercenary, "Quinn Squad");
            if (!Check(merc != null, "a Mercenary was hired through the hook"))
                yield break;

            Mark();
            SendAs(leader, new Request { Kind = RequestKind.JoinSquad, CrewId = merc });
            yield return 30;
            Check(Logged("Quinn Squad appeared at " + Kit.CustomName + " to join their squad."), "from reserve, it appeared at the kit near its leader (" + LastReply() + ")");
            var body = Body("Quinn Squad");
            if (!Check(body != null, "with a body"))
                yield break;
            long member = IdentityOf(body.EntityId);
            var told = Told(member);
            Check(told != null && told.LeaderIdentityId == leader && told.Order == SquadOrder.Follow && told.PostId == 0,
                "the plugin was told it follows the leader");
            Check(told != null && told.GridId == Station.Grid.EntityId, "on the leader's grid, the station (" + (told?.GridId.ToString() ?? "-") + ")");

            Mark();
            SendAs(leader, new Request { Kind = RequestKind.SquadStatus });
            yield return 5;
            Check(LastReply().Contains("Quinn Squad (Mercenary, "), "the status names the member (" + LastReply() + ")");
            SendAs(leader, new Request { Kind = RequestKind.SquadOrder, Order = SquadOrder.Hold });
            yield return 5;
            Check(LastReply().Contains("Squad (1): holding where you stand."), "a Hold order is answered (" + LastReply() + ")");
            Check(Told(member)?.Order == SquadOrder.Hold, "and published");
            SendAs(leader, new Request { Kind = RequestKind.SquadOrder, Order = SquadOrder.Attack, BlockId = Station.Panel.EntityId });
            yield return 5;
            Check(LastReply().Contains("That's a friend."), "the faction's own panel is no target (" + LastReply() + ")");
            SendAs(leader, new Request { Kind = RequestKind.SquadOrder, Order = SquadOrder.Follow });
            yield return 5;

            // The leader goes far away: the member holds where it is (no left-behind teleport), then follows again.
            var home = Character.WorldMatrix;
            var spot = body.GetPosition();
            Mark();
            Character.Teleport(MatrixD.CreateWorld(home.Translation + new Vector3D(1500, 0, 0), home.Forward, home.Up));
            foreach (var w in WaitFor("Quinn Squad lost their squad leader; holding where they are.", 400))
                yield return w;
            Check(Logged("Quinn Squad lost their squad leader; holding where they are."), "with the leader 1.5 km away, it waits");
            Check(Told(member)?.Order == SquadOrder.Hold, "holding (" + Told(member)?.Order + ")");
            yield return 240;
            Check(Vector3D.Distance(body.GetPosition(), spot) < 5, "where it stood (" + Vector3D.Distance(body.GetPosition(), spot).ToString("0.0") + " m off)");
            Mark();
            Character.Teleport(home);
            foreach (var w in WaitFor("Quinn Squad's squad leader is back; following again.", 400))
                yield return w;
            Check(Logged("Quinn Squad's squad leader is back; following again."), "the leader back, it follows again");
            Check(Told(member)?.Order == SquadOrder.Follow, "and the plugin was told");

            Mark();
            SendAs(leader, new Request { Kind = RequestKind.StandDown, CrewId = merc });
            yield return 30;
            Check(LastReply().Contains("Quinn Squad goes back to reserve."), "stood down without a post, it goes back to reserve (" + LastReply() + ")");
            Check(Body("Quinn Squad") == null && Forgotten.Contains(member), "its body is gone and the plugin forgot it");
        }
    }

    /// <summary>
    /// A posted guard taken into the squad walks over (it is near), works on the leader's grid, and stood down walks back
    /// to its post: the plugin is told the post again.
    /// </summary>
    public sealed class SquadMemberStandsDownToPost : ModHookScenario
    {
        public override int MaxFrames => 3000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpHooked(new Vector3D(5000, 0, 4600), "HHR"))
                yield return w;
            if (!Hooked)
                yield break;
            long leader = Identity;
            var panel = (IMyTerminalBlock)Station.Panel;
            string guard = Hire(CrewRole.Security, "Rory Post");
            if (!Check(guard != null, "a guard was hired through the hook"))
                yield break;
            Send(new Request { Kind = RequestKind.Assign, CrewId = guard, BlockId = panel.EntityId, Watch = DutyWatch() });
            yield return 30;
            var body = Body("Rory Post");
            if (!Check(body != null, "posted at the panel, it deployed (" + LastReply() + ")"))
                yield break;
            long member = IdentityOf(body.EntityId);

            Mark();
            SendAs(leader, new Request { Kind = RequestKind.JoinSquad, CrewId = guard });
            yield return 10;
            Check(LastReply().Contains("Rory Post joins your squad and is on the way to you."), "deployed nearby, it walks over (" + LastReply() + ")");
            Check(Body("Rory Post")?.EntityId == body.EntityId, "with the same body");
            var told = Told(member);
            Check(told != null && told.LeaderIdentityId == leader && told.PostId == 0 && told.GridId == Station.Grid.EntityId,
                "the plugin was told: the leader's squad, no post, the leader's grid");

            Mark();
            SendAs(leader, new Request { Kind = RequestKind.StandDown, CrewId = guard });
            yield return 10;
            Check(LastReply().Contains("Rory Post heads back to their post, " + panel.CustomName + "."), "stood down, it heads back to its post (" + LastReply() + ")");
            told = Told(member);
            Check(told != null && told.LeaderIdentityId == 0 && told.PostId == panel.EntityId && told.GridId == Station.Grid.EntityId,
                "the plugin was told its post again");
        }
    }
}
