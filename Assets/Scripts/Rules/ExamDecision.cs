namespace DrivingPermit.Rules
{
    /// <summary>Pass or fail, the counts, and a human-readable reason.</summary>
    public readonly struct ExamDecision
    {
        public readonly bool Passed;
        public readonly int MinorCount;
        public readonly int SeriousCount;
        public readonly string Reason;

        public ExamDecision(bool passed, int minorCount, int seriousCount, string reason)
        {
            Passed = passed;
            MinorCount = minorCount;
            SeriousCount = seriousCount;
            Reason = reason;
        }
    }
}
