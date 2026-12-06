using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>Projection weld orders: lifetime, one prompt per blueprint, storage and messages.</summary>
    public static class WeldOrderChecks
    {
        public static void Run()
        {
            Check.Section("Weld orders (projections)");

            string bp = WeldOrders.Blueprint("Rescue Ship", 120);
            Check.Equal("Rescue Ship (120 blocks)", bp, "a blueprint is its grid name and block count");
            var o = new WeldOrder { ProjectorId = 5, OrderedBy = 9, Blueprint = bp };
            Check.That(WeldOrders.EndReason(o, true, 40, bp) == null, "an order holds while blocks remain");
            Check.Equal(WeldOrders.Finished, WeldOrders.EndReason(o, true, 0, bp), "it ends when every block is placed");
            Check.Equal(WeldOrders.Removed, WeldOrders.EndReason(o, false, 40, bp), "or when the projection is gone");
            Check.Equal(WeldOrders.Changed, WeldOrders.EndReason(o, true, 40, WeldOrders.Blueprint("Missile", 12)), "or when another blueprint loads");
            Check.Equal(WeldOrders.Changed, WeldOrders.EndReason(o, true, 0, WeldOrders.Blueprint("Rescue Ship", 121)), "a reloaded blueprint with other blocks is another blueprint");
            foreach (var reason in new[] { WeldOrders.Finished, WeldOrders.Removed, WeldOrders.Changed })
                Check.That(WeldOrders.EndText(reason, "Projector", bp).Length > 0, "end text for " + reason);
            Check.That(WeldOrders.EndText("x", "P", bp) == null, "no text for an unknown reason");

            var w = new WeldOrders();
            Check.That(w.ShouldPrompt(7, bp), "an unordered projection is prompted once...");
            Check.That(!w.ShouldPrompt(7, bp), "...and not again for the same blueprint");
            Check.That(w.ShouldPrompt(7, WeldOrders.Blueprint("Other", 3)), "a new blueprint is prompted again");
            Check.That(!w.ShouldPrompt(0, bp), "no prompt without a projector");
            w.Set(o);
            Check.That(w.IsOrdered(5) && w.Get(5).OrderedBy == 9 && w.Count == 1, "orders are kept per projector");
            Check.That(!w.ShouldPrompt(5, bp), "an ordered projection is never prompted");
            w.Remove(5);
            Check.That(!w.ShouldPrompt(5, bp), "nor after its order ends, for the same blueprint");
            Check.That(w.ShouldPrompt(5, WeldOrders.Blueprint("Missile", 12)), "but a new blueprint there is prompted");

            w.Set(new WeldOrder { ProjectorId = 6, OrderedBy = 2, Blueprint = "Tab\tName (3 blocks)" });
            var back = new WeldOrders();
            back.ReadAll("other line\n" + w.WriteAll());
            Check.That(back.IsOrdered(6) && back.Get(6).OrderedBy == 2 && back.Get(6).Blueprint == "Tab\tName (3 blocks)", "orders survive saving");
            Check.That(!back.ShouldPrompt(7, WeldOrders.Blueprint("Other", 3)), "and so do the prompts already made");
            back.Forget(6);
            Check.That(!back.IsOrdered(6) && back.Count == 0, "a projector that is gone is forgotten");

            long id;
            string blueprint, name;
            Check.That(WeldOrders.TryParsePromptDetail(WeldOrders.PromptDetail(42, bp, "Big\tProjector"), out id, out blueprint, out name)
                && id == 42 && blueprint == bp && name == "Big\tProjector", "the prompt event's detail round trips");
            Check.That(!WeldOrders.TryParsePromptDetail("garbage", out id, out blueprint, out name), "a bad detail is refused");

            var msg = PluginProtocol.Parse(PluginProtocol.WeldOrder(77, true));
            Check.That(msg.Kind == PluginMessageKind.WeldOrder && msg.ProjectorId == 77 && msg.Ordered, "the plugin hears an order");
            Check.That(!PluginProtocol.Parse(PluginProtocol.WeldOrder(77, false)).Ordered, "and its end");
            Check.Equal(PluginMessageKind.Unknown, PluginProtocol.Parse(PluginProtocol.WeldOrder(0, true)).Kind, "an order without a projector is dropped");

            var ids = MessageCodec.Decode(MessageCodec.EncodeWeldOrders(new long[] { 3, 4 })) as System.Collections.Generic.HashSet<long>;
            Check.That(ids != null && ids.Count == 2 && ids.Contains(3) && ids.Contains(4), "the checkboxes' list round trips");
            var none = MessageCodec.Decode(MessageCodec.EncodeWeldOrders(new long[0])) as System.Collections.Generic.HashSet<long>;
            Check.That(none != null && none.Count == 0, "an empty list too");
            var q = MessageCodec.Decode(MessageCodec.EncodeRequest(new Request { Kind = RequestKind.SetWeldOrder, BlockId = 8, Flag = true })) as Request;
            Check.That(q != null && q.Kind == RequestKind.SetWeldOrder && q.BlockId == 8 && q.Flag, "a weld order request round trips");
            Check.That(MessageCodec.Decode(MessageCodec.EncodeRequest(new Request { Kind = RequestKind.WeldOrderQuery })) is Request, "so does the query");

            var crew = new CrewIdentities();
            Check.That(crew.Add(11) && !crew.Add(11) && !crew.Add(0) && crew.Count == 1, "crew identities: each once, never 0");
            crew.Add(12);
            var crewBack = new CrewIdentities();
            crewBack.ReadAll("weld-order\t1\t2\t3\n" + crew.WriteAll());
            Check.That(crewBack.Count == 2 && crewBack.Contains(11) && crewBack.Contains(12), "crew identities survive saving, other lines ignored");
            var idMsg = PluginProtocol.Parse(PluginProtocol.CrewIdentity(12));
            Check.That(idMsg.Kind == PluginMessageKind.CrewIdentity && idMsg.IdentityId == 12, "the plugin hears a crew identity");
            Check.Equal(PluginMessageKind.Unknown, PluginProtocol.Parse(PluginProtocol.CrewIdentity(0)).Kind, "identity 0 is dropped");

            Check.That(Rules.WeldOrderProblem(false, true, true, true, true) != null, "no faction, no orders");
            Check.That(Rules.WeldOrderProblem(true, false, true, true, true) != null, "only projectors");
            Check.That(Rules.WeldOrderProblem(true, true, false, true, true) != null, "only your own or your faction's");
            Check.That(Rules.WeldOrderProblem(true, true, true, false, true) != null, "not a projector that can't be welded");
            Check.That(Rules.WeldOrderProblem(true, true, true, true, false) != null, "not while nothing is projected");
            Check.That(Rules.WeldOrderProblem(true, true, true, true, true) == null, "otherwise allowed");
        }
    }
}
