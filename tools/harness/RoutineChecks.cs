using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>The routine: equal thirds, lunch mid-shift, three watches, greetings and emotes.</summary>
    public static class RoutineChecks
    {
        public static void Run()
        {
            Check.Section("Routine");

            Check.Equal(Routine.Duty, Routine.ActivityAt(0.0, 0), "watch 1 starts the day on duty");
            Check.Equal(Routine.Meal, Routine.ActivityAt((1.0 / 6) + 0.01, 0), "lunch comes in the middle of the shift");
            Check.Equal(Routine.Duty, Routine.ActivityAt(0.34, 0), "and the shift runs on past a third of the day by the lunch");
            Check.Equal(Routine.Lounge, Routine.ActivityAt((1.0 / 3) + (1.0 / 24) + 0.001, 0), "then free time");
            Check.Equal(Routine.Sleep, Routine.ActivityAt(0.7, 0), "and the last third asleep");

            double duty = 0, meal = 0, lounge = 0, sleep = 0;
            const int steps = 24000;
            for (int i = 0; i < steps; i++)
            {
                string a = Routine.ActivityAt((i + 0.5) / steps, 1);
                if (a == Routine.Duty) duty++;
                else if (a == Routine.Meal) meal++;
                else if (a == Routine.Lounge) lounge++;
                else sleep++;
            }

            Check.That(System.Math.Abs((duty / steps) - (1.0 / 3)) < 1e-3, "duty is a full third of the day (" + (duty / steps).ToString("0.0000") + ")");
            Check.That(System.Math.Abs((meal / steps) - (1.0 / 24)) < 1e-3, "lunch 1/24");
            Check.That(System.Math.Abs((lounge / steps) - ((1.0 / 3) - (1.0 / 24))) < 1e-3, "lunch comes out of free time");
            Check.That(System.Math.Abs((sleep / steps) - (1.0 / 3)) < 1e-3, "sleep a third");

            Check.Equal(Routine.Duty, Routine.ActivityAt(1.0 / 3, 1), "watch 2 comes on a third of a day later");
            Check.Equal(Routine.Duty, Routine.ActivityAt(2.0 / 3, 2), "watch 3 two thirds later");
            Check.Equal(Routine.Sleep, Routine.ActivityAt(0.1, 1), "watch 2 sleeps while watch 1 starts");
            Check.Equal(Routine.ActivityAt(0.2, 0), Routine.ActivityAt(0.2, 7), "a bad watch counts as the first");

            bool coveredOutsideLunch = true;
            for (int i = 0; i < 2400; i++)
            {
                double f = (i + 0.5) / 2400;
                int onDuty = 0, atLunch = 0;
                for (int w = 0; w < Routine.Watches; w++)
                {
                    string a = Routine.ActivityAt(f, w);
                    if (a == Routine.Duty) onDuty++;
                    if (a == Routine.Meal) atLunch++;
                }

                if (onDuty == 0 && atLunch == 0)
                    coveredOutsideLunch = false;
            }

            Check.That(coveredOutsideLunch, "with three watches someone is on duty at all times, except during a lunch");

            double next = Routine.NextChange(0.0, 0);
            Check.That(System.Math.Abs(next - (1.0 / 6)) < 1e-9, "the next change after the shift starts is lunch");
            Check.That(Routine.ActivityAt(next - 1e-6, 0) != Routine.ActivityAt(next + 1e-6, 0), "the activity changes there");
            Check.That(System.Math.Abs(Routine.NextChange(0.9, 0) - 0.0) < 1e-9, "after the last change the next is the next day's start");

            Check.That(System.Math.Abs(Routine.DayFraction(3600, 120) - 0.5) < 1e-9, "an hour into a 2-hour day is midday");
            Check.That(System.Math.Abs(Routine.DayFraction(7200 + 60, 120) - (60.0 / 7200)) < 1e-9, "the day wraps");
            Check.Equal(0.0, Routine.DayFraction(100, 0), "no day length: always the start");

            Check.That(RoutineRules.IsKitchen("LargeBlockKitchen") && RoutineRules.IsKitchen("vendingmachine") && RoutineRules.IsKitchen("ModdedKitchenIsland"),
                "kitchens: vanilla ones, any case, and modded ones named so");
            Check.That(!RoutineRules.IsKitchen("LargeBlockCouch") && !RoutineRules.IsKitchen(null), "a couch is no kitchen");

            Check.Equal(160.0, RoutineRules.NextEmoteAt(100, 0, 60, 180), "the earliest emote comes after the minimum");
            Check.Equal(280.0, RoutineRules.NextEmoteAt(100, 1, 60, 180), "the latest after the maximum");
            Check.Equal(160.0, RoutineRules.NextEmoteAt(100, 5, 60, 30), "a bad interval keeps the minimum");

            var book = new GreetBook();
            Check.That(book.CanGreet(7, 0) && !book.CanGreet(0, 0), "a player can be greeted; nobody (0) can't");
            book.Greeted(7, 10);
            Check.That(!book.CanGreet(7, 600) && book.CanGreet(7, 610) && book.CanGreet(8, 20), "each player once per 10 minutes");
        }
    }
}
