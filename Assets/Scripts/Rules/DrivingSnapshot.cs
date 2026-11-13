using UnityEngine;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// What the rules know about the car at one physics step. Built by the Unity side
    /// from CarState; built by hand in EditMode tests.
    /// </summary>
    public readonly struct DrivingSnapshot
    {
        /// <summary>Seconds since the exam started.</summary>
        public readonly float Time;
        public readonly Vector3 Position;
        /// <summary>Yaw in degrees (0 = +Z / north, 90 = +X / east). Turning right increases it.</summary>
        public readonly float HeadingDeg;
        public readonly float SpeedKmh;
        /// <summary>Positive forward, negative in reverse.</summary>
        public readonly float ForwardSpeedKmh;
        public readonly bool IsStopped;
        public readonly TurnSignal Indicator;

        public DrivingSnapshot(float time, Vector3 position, float headingDeg, float speedKmh,
                               float forwardSpeedKmh, bool isStopped, TurnSignal indicator)
        {
            Time = time;
            Position = position;
            HeadingDeg = headingDeg;
            SpeedKmh = speedKmh;
            ForwardSpeedKmh = forwardSpeedKmh;
            IsStopped = isStopped;
            Indicator = indicator;
        }
    }
}
