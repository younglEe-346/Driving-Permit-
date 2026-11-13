using System;
using System.Collections.Generic;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// The virtual examiner. It only collects faults from the rules it listens to and
    /// decides: one Serious fault, or MinorFaultsToFail Minor faults, means FAIL.
    /// It never checks a rule itself.
    /// </summary>
    public sealed class Examiner
    {
        readonly ExamPolicy policy;
        readonly List<Fault> faults = new List<Fault>();
        readonly List<string> notes = new List<string>();
        readonly List<IRule> rules = new List<IRule>();

        public IReadOnlyList<Fault> Faults => faults;
        public IReadOnlyList<string> Notes => notes;
        public bool IsFinished { get; private set; }
        public int MinorCount { get; private set; }
        public int SeriousCount { get; private set; }

        public event Action<Fault> FaultRecorded;

        public Examiner(ExamPolicy policy) => this.policy = policy ?? new ExamPolicy();

        public void Listen(IRule rule)
        {
            if (rule == null || rules.Contains(rule)) return;
            rules.Add(rule);
            rule.FaultRaised += Record;
        }

        public void StopListening(IRule rule)
        {
            if (rules.Remove(rule)) rule.FaultRaised -= Record;
        }

        public void Record(Fault fault)
        {
            if (IsFinished || fault == null) return;
            faults.Add(fault);
            if (fault.Severity == Severity.Serious) SeriousCount++;
            else MinorCount++;
            FaultRecorded?.Invoke(fault);
        }

        public void AddNote(string note)
        {
            if (!IsFinished && !string.IsNullOrEmpty(note)) notes.Add(note);
        }

        public ExamDecision Decide()
        {
            if (SeriousCount > 0)
                return new ExamDecision(false, MinorCount, SeriousCount, $"{SeriousCount} serious fault(s)");
            if (MinorCount >= policy.MinorFaultsToFail)
                return new ExamDecision(false, MinorCount, SeriousCount,
                    $"{MinorCount} minor faults (fail at {policy.MinorFaultsToFail})");
            return new ExamDecision(true, MinorCount, SeriousCount,
                $"no serious fault, {MinorCount} minor fault(s) (fail at {policy.MinorFaultsToFail})");
        }

        /// <summary>Ends the exam: later faults are ignored. Returns the frozen report.</summary>
        public ExamReport Finish(float durationSeconds)
        {
            if (!IsFinished)
            {
                IsFinished = true;
                foreach (IRule r in rules) r.FaultRaised -= Record;
                rules.Clear();
            }
            return new ExamReport(faults.ToArray(), notes.ToArray(), Decide(), durationSeconds);
        }
    }
}
