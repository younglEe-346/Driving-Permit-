using System.Collections.Generic;

namespace DrivingPermit.Rules
{
    /// <summary>Frozen result of an exam: every fault, extra notes, the decision, the duration.</summary>
    public sealed class ExamReport
    {
        public IReadOnlyList<Fault> Faults { get; }
        public IReadOnlyList<string> Notes { get; }
        public ExamDecision Decision { get; }
        public float DurationSeconds { get; }

        public ExamReport(IReadOnlyList<Fault> faults, IReadOnlyList<string> notes, ExamDecision decision, float durationSeconds)
        {
            Faults = faults;
            Notes = notes;
            Decision = decision;
            DurationSeconds = durationSeconds;
        }
    }
}
