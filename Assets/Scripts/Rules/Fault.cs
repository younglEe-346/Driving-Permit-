using UnityEngine;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// One fault noted by the examiner: which rule, how serious, when (seconds since the
    /// exam started) and where (world position of the car).
    /// </summary>
    public sealed class Fault
    {
        public string Rule { get; }
        public Severity Severity { get; }
        public float Time { get; }
        public Vector3 Position { get; }
        public string Description { get; }

        public Fault(string rule, Severity severity, float time, Vector3 position, string description)
        {
            Rule = rule;
            Severity = severity;
            Time = time;
            Position = position;
            Description = description;
        }

        public override string ToString() => $"[{Severity}] {Rule} at {Time:0.0}s: {Description}";
    }
}
