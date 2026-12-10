using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>The mod-to-plugin protocol, the handshake state machine and the role table.</summary>
    public static class PluginChecks
    {
        public static void Run()
        {
            Protocol();
            Handshake();
            Roles();
            MoveWatchChecks.Run();
            ReservationChecks.Run();
        }

        private static void Protocol()
        {
            Check.Section("Plugin protocol");

            var hello = PluginProtocol.Parse(PluginProtocol.Hello());
            Check.That(hello.Kind == PluginMessageKind.Hello && hello.ProtocolVersion == PluginProtocol.Version, "hello round trips");

            var ack = PluginProtocol.Parse(PluginProtocol.Ack("1.2.3.4", 1500, true));
            Check.That(ack.Kind == PluginMessageKind.Ack && ack.ProtocolVersion == PluginProtocol.Version && ack.PluginVersion == "1.2.3.4", "ack round trips");
            Check.Equal(1500, ack.BotRemovalRangeMeters, "ack carries the plugin's bot removal range");
            var oldLine = new System.Text.StringBuilder();
            TextCodec.Line(oldLine).Add("ack").Add(PluginProtocol.Version).Add("1.0");
            var oldAck = PluginProtocol.Parse(oldLine.ToString());
            Check.That(oldAck.Kind == PluginMessageKind.Ack && oldAck.BotRemovalRangeMeters == 0, "an ack without the range still parses, range 0");
            Check.That(ack.PicksModels, "ack says the plugin picks models");
            Check.That(!oldAck.PicksModels, "an older plugin's ack doesn't pick models");
            var pick = PluginProtocol.Parse(PluginProtocol.SpawnModel("LivingCrewsHireMale", "Male Astronaut 1"));
            Check.That(pick.Kind == PluginMessageKind.SpawnModel && pick.BotSubtype == "LivingCrewsHireMale" && pick.Model == "Male Astronaut 1", "a model pick round trips");
            var clear = PluginProtocol.Parse(PluginProtocol.SpawnModel("LivingCrewsHireMale", string.Empty));
            Check.That(clear.Kind == PluginMessageKind.SpawnModel && clear.Model == string.Empty, "an empty pick clears");
            Check.That(PluginProtocol.Parse(PluginProtocol.SpawnModel(string.Empty, "X")).Kind == PluginMessageKind.Unknown, "a pick without a definition is ignored");
            var picks = new PluginHandshake();
            picks.OnAck(PluginProtocol.Version, "1.0", 0, true);
            Check.That(picks.PicksModels, "a ready plugin that picks models is used for it");
            var noPicks = new PluginHandshake();
            noPicks.OnAck(PluginProtocol.Version + 1, "9.9", 0, true);
            Check.That(!noPicks.PicksModels, "a mismatched plugin never picks models");

            var a = new Assignment
            {
                IdentityId = -144115188075855872, CrewId = "id\twith\ttabs", Role = CrewRole.Medic, Tier = 2, GridId = 987654321,
                Activity = "Meal", LeaderIdentityId = 42, Order = SquadOrder.Hold, HoldX = 1234567.875, HoldY = -0.1, HoldZ = 1e-9,
                TargetEntityId = 77, PostId = 115000000000000001, BedId = 115000000000000002, ResumeOrder = SquadOrder.Hold,
            };
            var back = PluginProtocol.Parse(PluginProtocol.Assign(a));
            Check.Equal(PluginMessageKind.Assign, back.Kind, "assign kind");
            Check.That(back.Assignment.PostId == a.PostId && back.Assignment.BedId == a.BedId, "post and bed ids round trip");
            Check.Equal(SquadOrder.Hold, back.Assignment.ResumeOrder, "the order to resume after an attack round trips");
            var shorter = PluginProtocol.Assign(a).Replace("\t" + a.PostId + "\t" + a.BedId + "\t" + (int)a.ResumeOrder, string.Empty);
            var old = PluginProtocol.Parse(shorter);
            Check.That(old.Kind == PluginMessageKind.Assign && old.Assignment.PostId == 0 && old.Assignment.BedId == 0,
                "an assign without the appended post and bed fields still parses, with neither set");
            Check.Equal(PluginProtocol.Assign(a), PluginProtocol.Assign(back.Assignment), "assign round trips every field");
            Check.That(back.Assignment.HoldX == a.HoldX && back.Assignment.HoldZ == a.HoldZ, "hold point keeps full double precision");
            Check.That(back.Assignment.InSquad, "leader set means in a squad");

            var forget = PluginProtocol.Parse(PluginProtocol.Forget(-5));
            Check.That(forget.Kind == PluginMessageKind.Forget && forget.IdentityId == -5, "forget round trips");

            var ev = PluginProtocol.Parse(PluginProtocol.Event(9, "OutOfParts", "SteelPlate x12\nMotor x1"));
            Check.That(ev.Kind == PluginMessageKind.Event && ev.IdentityId == 9 && ev.EventName == "OutOfParts" && ev.Detail == "SteelPlate x12\nMotor x1", "event round trips with a newline");

            Check.Equal(PluginMessageKind.Unknown, PluginProtocol.Parse(null).Kind, "null payload");
            Check.Equal(PluginMessageKind.Unknown, PluginProtocol.Parse(12345).Kind, "non-string payload");
            Check.Equal(PluginMessageKind.Unknown, PluginProtocol.Parse("nonsense\t1").Kind, "unknown tag");
            Check.Equal(PluginMessageKind.Unknown, PluginProtocol.Parse(PluginProtocol.Hello() + "\n" + PluginProtocol.Hello()).Kind, "two lines are refused");
            Check.Equal(PluginMessageKind.Unknown, PluginProtocol.Parse("assign\t0").Kind, "assign without an identity is refused");

            var bad = PluginProtocol.Parse("assign\t5\tx\t99\t0\t0\t\t0\t42");
            Check.That(bad.Assignment.Role == CrewRole.Security && bad.Assignment.Order == SquadOrder.None, "out-of-range role and order fall back");
        }

        private static void Handshake()
        {
            Check.Section("Plugin handshake");

            var h = new PluginHandshake();
            Check.That(h.ShouldSendHello(0), "hello at once");
            Check.That(!h.ShouldSendHello(1), "not again the next tick");
            Check.That(h.ShouldSendHello(PluginHandshake.RetryTicks), "retry after the interval");
            Check.Equal(PluginStatus.Waiting, h.Status, "waiting while inside the grace time");
            Check.That(h.Problem() != null, "plugin roles blocked while waiting");

            h.ShouldSendHello(PluginHandshake.AbsentAfterTicks);
            Check.Equal(PluginStatus.Absent, h.Status, "absent after the grace time");
            Check.That(!h.ShouldSendHello(PluginHandshake.AbsentAfterTicks + PluginHandshake.RetryTicks), "absent retries slowly");
            Check.That(h.ShouldSendHello(PluginHandshake.AbsentAfterTicks + PluginHandshake.SlowRetryTicks), "absent still retries");

            Check.That(h.OnAck(PluginProtocol.Version, "1.0"), "a late answer makes it ready and asks for a republish");
            Check.That(h.Ready && h.Problem() == null, "ready allows plugin roles");
            Check.That(!h.OnAck(PluginProtocol.Version, "1.0"), "a second answer does not republish");
            Check.That(!h.ShouldSendHello(100000), "no hellos once ready");

            Check.Equal(BotRemoval.GameRangeMeters, h.BotRemovalRangeMeters, "a plugin that sends no range leaves the game's 400 m");
            var r = new PluginHandshake();
            Check.Equal(BotRemoval.GameRangeMeters, r.BotRemovalRangeMeters, "without the plugin the game's 400 m applies");
            r.OnAck(PluginProtocol.Version, "1.0", 2000);
            Check.Equal(2000, r.BotRemovalRangeMeters, "the plugin's range applies once it is ready");

            var m = new PluginHandshake();
            Check.That(!m.OnAck(PluginProtocol.Version + 1, "9.9"), "a mismatched answer is not ready");
            Check.Equal(PluginStatus.Mismatch, m.Status, "mismatch status");
            Check.That(m.Problem().Contains("does not match"), "mismatch explains itself");
            Check.That(!m.ShouldSendHello(100000), "no hellos after a mismatch");
            m.OnAck(PluginProtocol.Version + 1, "9.9", 5000);
            Check.Equal(BotRemoval.GameRangeMeters, m.BotRemovalRangeMeters, "a mismatched plugin's range is ignored");

            Check.Section("Bot removal range");
            Check.Equal(1000, BotRemoval.FaunaRange(BotRemoval.GameRangeMeters), "fauna cleanup is the game's 1 km at the default");
            Check.Equal(250, BotRemoval.RedeployCap(BotRemoval.GameRangeMeters), "without the plugin crew redeploy within 250 m");
            Check.Equal(250, new Settings().RedeployRangeMeters, "the default redeploy range is that cap");
            Check.Equal(250, BotRemoval.EffectiveRedeployRange(850, 400), "a larger setting is capped");
            Check.Equal(200, BotRemoval.EffectiveRedeployRange(200, 400), "a smaller setting stands");
            Check.Equal(850, BotRemoval.EffectiveRedeployRange(850, 1000), "a plugin range of 1 km allows the old 850 m");
            Check.Equal(BotRemoval.MinRangeMeters, BotRemoval.Clamp(0), "the range has a floor");
            Check.Equal(BotRemoval.MaxRangeMeters, BotRemoval.Clamp(int.MaxValue), "and a ceiling");
            Check.Equal(Settings.MinRedeployRangeMeters, BotRemoval.RedeployCap(BotRemoval.MinRangeMeters), "the cap never drops below the setting's floor");
        }

        private static void Roles()
        {
            Check.Section("Crew roles");
            Check.That(!CrewRoles.NeedsPlugin(CrewRole.Security) && !CrewRoles.NeedsPlugin(CrewRole.Pilot), "security and pilot work without the plugin");
            Check.That(CrewRoles.NeedsPlugin(CrewRole.Mercenary) && CrewRoles.NeedsPlugin(CrewRole.Engineer) && CrewRoles.NeedsPlugin(CrewRole.Medic) && CrewRoles.NeedsPlugin(CrewRole.Quartermaster), "the other roles need it");

            CrewRole r;
            Check.That(CrewRoles.TryParse("quartermaster", out r) && r == CrewRole.Quartermaster, "role names parse case-insensitively");
            Check.That(!CrewRoles.TryParse("Janitor", out r), "unknown role refused");
        }
    }
}
