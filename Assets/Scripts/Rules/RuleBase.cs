using System;

namespace DrivingPermit.Rules
{
    /// <summary>Shared plumbing for rules: the event and a helper to raise a fault.</summary>
    public abstract class RuleBase : IRule
    {
        public abstract string Name { get; }
        public event Action<Fault> FaultRaised;

        /// <summary>Default: event-driven rules have nothing to do each step.</summary>
        public virtual void Check(in DrivingSnapshot car) { }

        protected void Raise(Severity severity, string description, in DrivingSnapshot car)
        {
            FaultRaised?.Invoke(new Fault(Name, severity, car.Time, car.Position, description));
        }
    }
}
