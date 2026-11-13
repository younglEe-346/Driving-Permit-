namespace DrivingPermit.Rules
{
    /// <summary>
    /// Turns a parking verdict into a fault: a failed reverse-parking test is a Minor fault
    /// (the manoeuvre is failed; the exam can still be passed).
    /// </summary>
    public sealed class ParkingTestRule : RuleBase
    {
        public const string RuleName = "ParkingTest";
        public override string Name => RuleName;

        public void Judged(in ParkingResult result, in DrivingSnapshot car)
        {
            if (!result.Passed) Raise(Severity.Minor, "Parking test " + result.Summary, car);
        }
    }
}
