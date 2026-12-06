using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>The squad's rules: formation slots, walking with hysteresis, the order after an attack.</summary>
    public static class SquadChecks
    {
        public static void Run()
        {
            Check.Section("Squads");

            double right, back;
            SquadRules.Slot(0, out right, out back);
            Check.That(right < 0 && back > 0, "the first member is behind and to the left");
            double d0 = System.Math.Sqrt((right * right) + (back * back));
            SquadRules.Slot(1, out right, out back);
            Check.That(right > 0 && back > 0, "the second behind and to the right");
            SquadRules.Slot(3, out right, out back);
            double d3 = System.Math.Sqrt((right * right) + (back * back));
            Check.That(d0 >= 4 && d3 <= 8 && d3 > d0, "a squad of four stands 4 to 8 m away, the second rank farther");
            double r2, b2;
            SquadRules.Slot(2, out r2, out b2);
            Check.That(System.Math.Abs(r2) > 2.5 && b2 > 4, "the wedge widens rank by rank");
            SquadRules.Slot(-1, out right, out back);
            Check.That(right < 0 && back == 4, "a bad index counts as the first slot");

            Check.Equal(1, SquadRules.SlotIndex(20, new long[] { 30, 20, 10 }), "slots go by identity, whatever the order");
            Check.Equal(-1, SquadRules.SlotIndex(5, new long[] { 30, 20 }), "a stranger has no slot");

            Check.That(!SquadRules.ShouldWalk(false, 2.9, 3, 1.5) && SquadRules.ShouldWalk(false, 3.1, 3, 1.5), "a member starts walking beyond 3 m");
            Check.That(SquadRules.ShouldWalk(true, 2, 3, 1.5) && !SquadRules.ShouldWalk(true, 1.4, 3, 1.5), "and keeps on until within 1.5 m");

            Check.Equal(SquadOrder.Hold, SquadRules.Effective(SquadOrder.Attack, SquadOrder.Hold, true), "target down: back to holding");
            Check.Equal(SquadOrder.Attack, SquadRules.Effective(SquadOrder.Attack, SquadOrder.Hold, false), "target up: keep attacking");
            Check.Equal(SquadOrder.Follow, SquadRules.Effective(SquadOrder.Attack, SquadOrder.None, true), "with nothing before, follow");
            Check.Equal(SquadOrder.Follow, SquadRules.Effective(SquadOrder.Attack, SquadOrder.Attack, true), "an attack never resumes an attack");
            Check.Equal(SquadOrder.Follow, SquadRules.Effective(SquadOrder.None, SquadOrder.None, false), "no order in a squad means follow");
            Check.Equal(SquadOrder.Regroup, SquadRules.Effective(SquadOrder.Regroup, SquadOrder.None, true), "other orders stand");
        }
    }
}
