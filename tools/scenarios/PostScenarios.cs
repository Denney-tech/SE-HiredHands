using System.Collections.Generic;
using Sandbox.Game.Entities;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// Posts and beds, on foot: on Duty the bot walks to its post (the button panel) and reports "at-post"; on Sleep it
    /// walks to its bed and lies down; back on Duty it gets up and returns. No teleport: no jump over 1 m between samples.
    /// </summary>
    public sealed class WalksToPostAndBed : StationScenario
    {
        public override int MaxFrames => 6000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUp(new Vector3D(5000, 0, 0), new Vector3I(0, 1, -3)))
                yield return w;
            if (!Ready)
                yield break;

            Assign("Duty");
            foreach (var w in Walk(() => Has("at-post"), 1500))
                yield return w;
            Check(Has("at-post") && DistanceToPanel() < 3.5, "on Duty it walked to its post (" + DistanceToPanel().ToString("0.0") + " m from the panel, frame " + Frame + ")");

            Assign("Sleep");
            foreach (var w in Walk(() => Character.Parent == Station.Bed, 1500))
                yield return w;
            if (!Check(Character.Parent == Station.Bed, "on Sleep it walked to its bed and lay down (frame " + Frame + ")"))
            {
                Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName)));
                Log("bot " + Vector3D.Distance(Character.PositionComp.GetPosition(), ((MyCockpit)Station.Bed).GetDetectorPosition()).ToString("0.00") + " m from the bed's detector");
            }

            yield return 120;
            Check(Character.Parent == Station.Bed, "it stays in bed while the activity is Sleep");

            Assign("Duty");
            foreach (var w in Walk(() => Has("at-post"), 1500))
                yield return w;
            Check(Character.Parent == null, "back on Duty it got out of bed");
            Check(Has("at-post"), "and returned to its post (frame " + Frame + ")");
            Check(LargestStep < 1.0, "it moved on foot: largest jump between samples " + LargestStep.ToString("0.00") + " m");
            Check(!Has("teleported"), "it was never teleported");
        }
    }

    /// <summary>
    /// The stuck rule: the bot is walled into one cell, so its post can't be reached. It is moved next to the post only
    /// after 20 s without progress, never earlier, and then reports "at-post".
    /// </summary>
    public sealed class StuckCrewIsMovedToItsPost : StationScenario
    {
        public override int MaxFrames => 4000;

        public override IEnumerable<int> Run()
        {
            var cell = new Vector3I(2, 1, -2);
            foreach (var w in SetUp(new Vector3D(5000, 0, 200), cell, cell))
                yield return w;
            if (!Ready)
                yield break;

            Assign("Duty");
            int assignedAt = Frame;
            foreach (var w in Walk(() => Has("teleported"), 2400))
                yield return w;
            var moved = Find("teleported");
            if (!Check(moved != null, "the walled-in bot was teleported"))
            {
                var target = Bot.AgentLogic.AiTarget;
                var at = Character.PositionComp.GetPosition();
                Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName)));
                Log("AI target: has " + target.HasTarget() + ", type " + target.TargetType + ", goal " +
                    (target.HasTarget() ? Vector3D.Distance(target.GetTargetPosition(at), Station.Panel.PositionComp.WorldAABB.Center).ToString("0.0") + " m from the panel, " +
                    Vector3D.Distance(target.GetTargetPosition(at), at).ToString("0.0") + " m from the bot" : "none"));
                Log("bot " + DistanceToPanel().ToString("0.0") + " m from the panel, seated " + (Character.Parent != null));
                yield break;
            }
            double seconds = (Frame - assignedAt) / 60.0;
            Check(moved.Detail == "Stuck", "because it was stuck (" + moved.Detail + ")");
            Check(seconds >= 19.5, "only after 20 s without progress (" + seconds.ToString("0.0") + " s)");
            Check(DistanceToPanel() < 5, "it landed next to its post (" + DistanceToPanel().ToString("0.0") + " m from the panel)");

            foreach (var w in Walk(() => Has("at-post"), 900))
                yield return w;
            Check(Has("at-post"), "then it reached its post on foot");
            Check(Events.FindAll(e => e.EventName == "teleported").Count == 1, "it was teleported once");
        }
    }

    /// <summary>
    /// The left-behind rule: the bot stands at its post when its station jumps 500 m away without it. It is fetched
    /// back next to its post, and nothing else teleports it.
    /// </summary>
    public sealed class LeftBehindCrewIsFetched : StationScenario
    {
        public override int MaxFrames => 4000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUp(new Vector3D(5000, 0, 400), new Vector3I(0, 1, -3)))
                yield return w;
            if (!Ready)
                yield break;

            Assign("Duty");
            foreach (var w in Walk(() => Has("at-post"), 1500))
                yield return w;
            if (!Check(Has("at-post"), "it walked to its post first"))
                yield break;
            Events.Clear();

            var jumped = Station.Grid.WorldMatrix;
            jumped.Translation += new Vector3D(500, 0, 0);
            Station.Grid.Teleport(jumped);
            ResetSampling();
            Log("the station jumped 500 m; the bot is " + DistanceToPanel().ToString("0") + " m from its post");

            foreach (var w in Walk(() => Has("teleported"), 300))
                yield return w;
            var moved = Find("teleported");
            if (!Check(moved != null, "the bot left behind was fetched (frame " + Frame + ")"))
                yield break;
            Check(moved.Detail == "LeftBehind", "because it was left behind (" + moved.Detail + ")");
            Check(DistanceToPanel() < 5, "it landed next to its post (" + DistanceToPanel().ToString("0.0") + " m from the panel)");

            foreach (var w in Walk(() => Has("at-post"), 900))
                yield return w;
            Check(Has("at-post"), "then it walked back to its post");
            yield return 300;
            Check(Events.FindAll(e => e.EventName == "teleported").Count == 1, "it was teleported once");
        }
    }
}
