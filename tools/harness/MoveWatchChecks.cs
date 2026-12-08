using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>The movement rule: crew are teleported only when stuck or left behind.</summary>
    public static class MoveWatchChecks
    {
        public static void Run()
        {
            Check.Section("Move watch (teleport only when stuck or left behind)");

            var w = new MoveWatch();
            bool any = false;
            for (int i = 0; i <= 120; i++)
                any |= w.Update(i * 0.5, Goal(1, 60 - i * 0.45)) != MoveDecision.None;
            Check.That(!any, "walking with steady progress is never stuck");

            w = new MoveWatch();
            w.Update(0, Goal(1, 30));
            Check.Equal(MoveDecision.None, w.Update(19.9, Goal(1, 29.7)), "no progress for 19.9 s is not yet stuck");
            Check.Equal(MoveDecision.Stuck, w.Update(20, Goal(1, 29.7)), "no progress for 20 s is stuck");

            w = new MoveWatch();
            w.Update(0, Goal(1, 30));
            w.Update(10, Goal(1, 30.2));
            Check.Equal(MoveDecision.None, w.Update(19, Goal(2, 30)), "a new goal restarts the clock");
            Check.Equal(MoveDecision.None, w.Update(35, Goal(2, 30)), "16 s on the new goal is not stuck");
            Check.Equal(MoveDecision.Stuck, w.Update(39, Goal(2, 30)), "20 s on the new goal is");

            w = new MoveWatch();
            w.Update(0, Goal(1, 30));
            w.Update(10, Goal(1, 29.6));
            Check.Equal(MoveDecision.Stuck, w.Update(20, Goal(1, 29.6)), "creeping less than 0.5 m is no progress");

            w = new MoveWatch();
            var seated = Goal(1, 30);
            seated.Seated = true;
            seated.HasHome = true;
            seated.HomeDistance = 5000;
            Check.Equal(MoveDecision.None, w.Update(0, seated), "seated: not left behind");
            Check.Equal(MoveDecision.None, w.Update(60, seated), "seated: never stuck");

            w = new MoveWatch();
            w.Update(0, Goal(1, 2.4));
            Check.Equal(MoveDecision.None, w.Update(60, Goal(1, 2.4)), "standing within 2.5 m of the goal is arrived, not stuck");

            w = new MoveWatch();
            Check.Equal(MoveDecision.None, w.Update(0, new MoveSample()), "no goal, no home: nothing to do");
            Check.Equal(MoveDecision.None, w.Update(0, Home(100)), "exactly 100 m from home is not left behind");
            Check.Equal(MoveDecision.LeftBehind, w.Update(0, Home(100.5)), "more than 100 m from home is left behind");
            w.Teleported(0);
            Check.Equal(MoveDecision.None, w.Update(29, Home(5000)), "no second teleport within 30 s");
            Check.Equal(MoveDecision.LeftBehind, w.Update(30, Home(5000)), "after 30 s it may be fetched again");

            w = new MoveWatch();
            w.Update(0, Goal(1, 30));
            Check.Equal(MoveDecision.Stuck, w.Update(20, Goal(1, 30)), "stuck at 20 s");
            w.Teleported(20);
            Check.Equal(MoveDecision.None, w.Update(45, Goal(1, 30)), "after a teleport the stuck clock starts again");
            Check.Equal(MoveDecision.None, w.Update(60, Goal(1, 30)), "15 s without progress after it is not stuck");
            Check.Equal(MoveDecision.Stuck, w.Update(65, Goal(1, 30)), "20 s without progress after it is");

            // Waiting at an airlock door (Phase 16) restarts the stuck clock but starts no teleport cooldown.
            w = new MoveWatch();
            w.Update(0, Goal(1, 30));
            w.Paused(10);
            w.Update(11, Goal(1, 30));
            Check.Equal(MoveDecision.None, w.Update(30, Goal(1, 30)), "19 s after a door wait is not stuck");
            Check.Equal(MoveDecision.Stuck, w.Update(31, Goal(1, 30)), "20 s after a door wait is");
            w = new MoveWatch();
            w.Paused(10);
            Check.Equal(MoveDecision.LeftBehind, w.Update(11, Home(5000)), "a door wait doesn't hold back a left-behind fetch");
        }

        private static MoveSample Goal(long key, double distance)
        {
            return new MoveSample { HasGoal = true, GoalKey = key, GoalDistance = distance };
        }

        private static MoveSample Home(double distance)
        {
            return new MoveSample { HasHome = true, HomeDistance = distance };
        }
    }
}
