using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// One rule of the highway code. Each rule watches one thing and raises a Fault when it
    /// is broken. The examiner only listens; it never knows how a rule works.
    /// </summary>
    public interface IRule
    {
        string Name { get; }

        /// <summary>Raised once per offence (never once per frame).</summary>
        event Action<Fault> FaultRaised;

        /// <summary>Called every physics step with the car's current state.</summary>
        void Check(in DrivingSnapshot car);
    }
}
