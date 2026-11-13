namespace DrivingPermit.Rules
{
    /// <summary>Pass/fail thresholds. One Serious fault always fails.</summary>
    public sealed class ExamPolicy
    {
        /// <summary>This many Minor faults (or more) fails the exam.</summary>
        public int MinorFaultsToFail { get; }

        public ExamPolicy(int minorFaultsToFail = 5)
        {
            MinorFaultsToFail = minorFaultsToFail < 1 ? 1 : minorFaultsToFail;
        }
    }
}
