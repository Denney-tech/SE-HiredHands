using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.Utils;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// Posts through the mod's own server code, driven by the scenario hook (Settings.xml ScenarioHooks, which
    /// Run-Scenarios.ps1 turns on). A guard is hired and posted at the button panel and first appears at the survival
    /// kit; the plugin is told its post, bed and routine activity (checked on the plugin's channel); it gets a bed and
    /// a watch. An engineer is refused the panel. A second guard posted at the cargo container appears beside it with
    /// the kit off, and goes back to reserve when the container is torn down. The first guard's death frees the panel.
    /// With its body removed, that guard stands by, and goes back to reserve when the panel is torn down too.
    /// </summary>
    public sealed class CrewPostsThroughTheMod : ModHookScenario
    {
        public override int MaxFrames => 7200;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpHooked(new Vector3D(5000, 0, 1200), "HHA"))
                yield return w;
            if (!Hooked)
                yield break;
            var kit = Kit;
            var panel = (IMyTerminalBlock)Station.Panel;
            var cargo = (IMyTerminalBlock)Station.Cargo;

            // Hire and post: the first time at the survival kit.
            string guard = Hire(CrewRole.Security, "Pat Post");
            if (!Check(guard != null, "a guard was hired through the hook"))
                yield break;
            int watch = DutyWatch();
            Mark();
            Send(new Request { Kind = RequestKind.Assign, CrewId = guard, BlockId = panel.EntityId, Watch = watch });
            yield return 30;
            Check(Logged("Reply: Pat Post reports for duty at " + panel.CustomName), "posted at the panel (" + LastReply() + ")");
            Check(Logged("Pat Post appeared at " + kit.CustomName + " (medical)"), "the first time, at the survival kit");
            var body = Body("Pat Post");
            if (!Check(body != null, "the guard has a body"))
                yield break;
            Check(Vector3D.Distance(body.GetPosition(), kit.GetPosition()) < 4, "standing by the kit (" + Vector3D.Distance(body.GetPosition(), kit.GetPosition()).ToString("0.0") + " m)");
            long guardIdentity = IdentityOf(body.EntityId);
            var told = Told(guardIdentity);
            Check(told != null && told.CrewId == guard && told.PostId == panel.EntityId && told.GridId == Station.Grid.EntityId && told.Role == CrewRole.Security,
                "the plugin was told the guard's post and grid");
            Check(told != null && told.Activity == Routine.Duty, "and that it is on Duty (" + (told?.Activity ?? "-") + ")");

            Mark();
            int nextWatch = (watch + 1) % Routine.Watches;
            Send(new Request { Kind = RequestKind.AssignBed, CrewId = guard, BlockId = Station.Bed.EntityId });
            Send(new Request { Kind = RequestKind.SetWatch, CrewId = guard, Watch = nextWatch });
            Send(new Request { Kind = RequestKind.Assign, CrewId = guard, BlockId = cargo.EntityId });
            yield return 10;
            Check(Logged("Reply: " + Station.Bed.CustomName + " is Pat Post's bed now."), "the bed is the guard's");
            Check(Told(guardIdentity)?.BedId == Station.Bed.EntityId, "and the plugin was told");
            Check(Logged("Reply: Pat Post is on watch " + (nextWatch + 1) + " now."), "the watch changed");
            string expected = Routine.ActivityAt(DayNow(), nextWatch);
            Check(Told(guardIdentity)?.Activity == expected, "the plugin was told what the new watch does now (" + expected + ")");
            Check(Logged("Reply: Pat Post is already deployed here."), "a deployed guard isn't posted twice (" + LastReply() + ")");

            // Role rules: an engineer can't take the panel (and not someone else's post).
            string engineer = Hire(CrewRole.Engineer, "Eddie Gear");
            Mark();
            Send(new Request { Kind = RequestKind.Assign, CrewId = engineer, BlockId = panel.EntityId });
            yield return 10;
            Check(Logged("Reply: Eddie Gear is an Engineer: they can be posted at an assembler"), "an engineer is refused the panel (" + LastReply() + ")");

            // Without a medical block: beside the post. Tearing the post down sends the crew member back to reserve.
            string second = Hire(CrewRole.Security, "Sam Second");
            kit.Enabled = false;
            yield return 10;
            Mark();
            Send(new Request { Kind = RequestKind.Assign, CrewId = second, BlockId = cargo.EntityId, Watch = watch });
            yield return 30;
            Check(Logged("Sam Second appeared at " + cargo.CustomName + " (post)"), "with the kit off, the second guard appeared at its post (" + LastReply() + ")");
            var secondBody = Body("Sam Second");
            Check(secondBody != null && Vector3D.Distance(secondBody.GetPosition(), cargo.GetPosition()) < 4.5, "standing beside the container");
            Station.Grid.RazeBlock(TestStation.CargoCell);
            foreach (var w in WaitFor("Sam Second's post on", 400))
                yield return w;
            Check(Logged("Sam Second's post on") && Logged("is gone; back in reserve."), "tearing the post down sent the guard back to reserve");
            yield return 10;
            Check(Body("Sam Second") == null, "and took the body away");

            // Death: the record goes, and the panel is free again.
            var c = Body("Pat Post") as MyCharacter;
            if (!Check(c != null, "the first guard is still deployed"))
                yield break;
            Mark();
            c.DoDamage(10000f, MyStringHash.GetOrCompute("Bullet"), true);
            foreach (var w in WaitFor("Pat Post (HHA) was killed.", 400))
                yield return w;
            Check(Logged("Pat Post (HHA) was killed."), "the guard's death was noticed");
            Check(Forgotten.Contains(guardIdentity), "and the plugin was told to forget it");
            Mark();
            Send(new Request { Kind = RequestKind.Assign, CrewId = second, BlockId = panel.EntityId, Watch = watch });
            yield return 30;
            Check(Logged("Reply: Sam Second reports for duty at " + panel.CustomName), "the dead guard's post can be given to someone else (" + LastReply() + ")");
            Check(Logged("Sam Second appeared at " + panel.CustomName + " (post)"), "beside the panel, since the kit is still off");

            // Standby: the game removes the body; the post is kept until it, too, is gone.
            var samBody = Body("Sam Second");
            if (!Check(samBody != null, "the second guard has a body at the panel"))
                yield break;
            long samIdentity = IdentityOf(samBody.EntityId);
            Mark();
            MercenaryBotLives.Despawn(samBody.EntityId);
            foreach (var w in WaitFor("Sam Second lost their body on", 400))
                yield return w;
            Check(Logged("Sam Second lost their body on") && Logged("standing by until a player comes near"), "with its body removed, the guard stands by at its post");
            Check(Forgotten.Contains(samIdentity), "and the plugin forgot the old body");
            yield return 130;
            Check(Body("Sam Second") == null, "no player is near, so it stays without a body");
            Mark();
            Station.Grid.RazeBlock(TestStation.PanelCell);
            foreach (var w in WaitFor("Sam Second's post on", 400))
                yield return w;
            Check(Logged("Sam Second's post on") && Logged("is gone; back in reserve."), "tearing down a standby guard's post sends it to reserve");
            Check(GameLogLines("[Hired Hands] ERROR").Count == 0 && GameLogLines("Hook failed").Count == 0, "the mod logged no errors");
        }
    }
}
