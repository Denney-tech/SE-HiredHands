using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>The medic's and injured crew's rules.</summary>
    public static class CareChecks
    {
        public static void Run()
        {
            Check.Section("Medic and injured crew");

            Check.That(CareRules.IsInjured(0.49) && !CareRules.IsInjured(0.5), "below half health is injured");
            Check.That(CareRules.NeedsMedkit(0.3, false), "an injured patient gets a medkit");
            Check.That(!CareRules.NeedsMedkit(0.3, true), "not while the last one still works");
            Check.That(!CareRules.NeedsMedkit(0.55, false), "a medic stops at the threshold");
            Check.That(CareRules.IsHealed(1.0) && !CareRules.IsHealed(0.9), "a medical room heals all the way");

            var t = new Treatments();
            t.Start(3, 0, 10);
            t.Start(0, 0, 10);
            Check.That(t.IsUnderTreatment(3, 9.9) && !t.IsUnderTreatment(0, 1), "a medkit works for its duration, and nobody (0) is treated");
            Check.That(!t.IsUnderTreatment(3, 10), "then the patient can have another");
        }
    }
}
