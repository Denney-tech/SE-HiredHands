using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>The quartermaster's rules: when a block needs supply and how much it gets.</summary>
    public static class SupplyChecks
    {
        public static void Run()
        {
            Check.Section("Quartermaster supply");

            Check.Equal(1, SupplyRules.JobsPerTrip(0), "a Clerk serves one job per trip");
            Check.Equal(2, SupplyRules.JobsPerTrip(1), "a Supply Officer two");
            Check.Equal(4, SupplyRules.JobsPerTrip(2), "a Logistics Chief four");
            Check.Equal(1, SupplyRules.JobsPerTrip(-1), "a bad tier counts as the first");
            Check.That(SupplyKind.Weapon < SupplyKind.Person && SupplyKind.Person < SupplyKind.Reactor && SupplyKind.Reactor < SupplyKind.Generator,
                "jobs come weapons, people, reactors, generators");

            Check.That(SupplyRules.IsLow(0.2, 0.25) && !SupplyRules.IsLow(0.25, 0.25), "a block is low below its refill level");
            Check.Equal(40, SupplyRules.UnitsToFill(0.1, 1.0, 0.5, 0.01), "a turret at a tenth gets what brings it to half");
            Check.Equal(1, SupplyRules.UnitsToFill(0.495, 1.0, 0.5, 0.016), "a part unit rounds up");
            Check.Equal(0, SupplyRules.UnitsToFill(0.6, 1.0, 0.5, 0.01), "a block above its target gets nothing");
            Check.Equal(0, SupplyRules.UnitsToFill(0.1, 1.0, 0.5, 0), "nothing for an item without volume");

            Check.That(SupplyRules.ReactorLow(149, 5) && !SupplyRules.ReactorLow(150, 5), "a reactor is low below 30 minutes of full power");
            Check.Equal(200, SupplyRules.ReactorUnits(100, 5), "and is topped up to 60 minutes");
            Check.Equal(0, SupplyRules.ReactorUnits(400, 5), "a full reactor gets nothing");
            Check.That(!SupplyRules.ReactorLow(0, 0), "a reactor that burns nothing never needs fuel");

            Check.Equal(4, SupplyRules.Magazines(1, false), "a gun with one magazine left is topped up to five");
            Check.Equal(0, SupplyRules.Magazines(2, false), "two magazines are enough unasked");
            Check.Equal(3, SupplyRules.Magazines(2, true), "asked, it tops up to five anyway");
            Check.Equal(0, SupplyRules.Magazines(6, true), "never beyond five");
            Check.Equal(2, SupplyRules.Kits(true, false, 0), "low health brings two medkits");
            Check.Equal(1, SupplyRules.Kits(false, true, 1), "asked, kits top up to two");
            Check.Equal(0, SupplyRules.Kits(false, false, 0), "nothing low and nothing asked: no kits");
            Check.Equal(0, SupplyRules.Kits(true, true, 2), "never beyond two");
            Check.Equal(2, SupplyRules.MedicKits(0), "an Orderly carries two medkits");
            Check.Equal(8, SupplyRules.MedicKits(2), "a Doctor eight");
            Check.Equal(3, SupplyRules.MedicTopUp(1, 1), "a Nurse with one is brought three");

            var r = new SupplyRequests();
            r.Ask(4, 0);
            r.Ask(0, 0);
            Check.That(r.IsAsked(4, 100) && r.Count == 1, "a request holds, and nobody (0) can't ask");
            Check.That(!r.IsAsked(4, 301) && r.Count == 0, "a request ends after five minutes");
            r.Ask(4, 400);
            r.Served(4);
            Check.That(!r.IsAsked(4, 401), "or once served");

            var m = PluginProtocol.Parse(PluginProtocol.SupplyRequest(77));
            Check.That(m.Kind == PluginMessageKind.SupplyRequest && m.IdentityId == 77, "a supply request reaches the plugin");
            Check.That(PluginProtocol.Parse(PluginProtocol.SupplyRequest(0)).Kind == PluginMessageKind.Unknown, "nobody's request is dropped");

            string cmd;
            Check.That(ChatCommands.TryParse(" /HH Supply ", out cmd) && cmd == ChatCommands.Supply, "/hh supply is a command, any case");
            Check.That(ChatCommands.TryParse("/hh", out cmd) && cmd == string.Empty, "a bare /hh asks for help");
            Check.That(!ChatCommands.TryParse("/hhx supply", out cmd) && !ChatCommands.TryParse("hello /hh", out cmd) && !ChatCommands.TryParse(null, out cmd),
                "other chat is left alone");
            Check.That(Rules.SupplyRequestProblem(false, true) != null && Rules.SupplyRequestProblem(true, false) != null && Rules.SupplyRequestProblem(true, true) == null,
                "a request needs a player faction and the plugin");
            var rq = MessageCodec.Decode(MessageCodec.EncodeRequest(new Request { Kind = RequestKind.SupplyRequest })) as Request;
            Check.That(rq != null && rq.Kind == RequestKind.SupplyRequest, "the supply request crosses the network");

            var w = new SupplyWatch();
            Check.That(w.Needs(1, true, false, 0), "a low block with its conveyor off needs supply at once");
            Check.That(!w.Needs(2, true, true, 0), "with its conveyor on, not at once...");
            Check.That(!w.Needs(2, true, true, 9.9), "...nor before 10 s...");
            Check.That(w.Needs(2, true, true, 10), "...but after 10 s low");
            Check.That(!w.Needs(2, false, true, 11) && !w.Needs(2, true, true, 12), "filled in between, the wait starts over");
            w.Forget(1);
            Check.That(w.Count == 1, "a supplied block is forgotten");
        }
    }
}
