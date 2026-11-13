namespace DrivingPermit.Rules
{
    /// <summary>
    /// Zebra crossing: driving onto the crossing while a pedestrian is on it is Serious.
    /// </summary>
    public sealed class PedestrianRule : RuleBase
    {
        public const string RuleName = "Pedestrian";
        public override string Name => RuleName;

        public void CrossingEntered(bool pedestrianOnCrossing, in DrivingSnapshot car)
        {
            if (pedestrianOnCrossing)
                Raise(Severity.Serious, "Did not give way to a pedestrian on the zebra crossing", car);
        }
    }
}
