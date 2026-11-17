using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// ABS for one wheel. While braking, if the tyre's rolling slip goes past <c>slipLimit</c>
    /// (the wheel is about to lock), the brake is released to <c>releaseFraction</c> for
    /// <c>releaseSeconds</c>, then applied fully again: a pulse. A rolling front wheel keeps steering;
    /// a locked one only slides. Below <c>minKmh</c> ABS stays out so the car can stop and hold.
    /// </summary>
    public sealed class AbsChannel
    {
        readonly float slipLimit, releaseSeconds, releaseFraction, minKmh;
        float releaseLeft;

        public AbsChannel(float slipLimit = 0.3f, float releaseSeconds = 0.06f,
                          float releaseFraction = 0.3f, float minKmh = 6f)
        {
            if (slipLimit <= 0f) throw new ArgumentException("slipLimit must be > 0.");
            if (releaseFraction < 0f || releaseFraction > 1f) throw new ArgumentException("releaseFraction must be 0..1.");
            this.slipLimit = slipLimit;
            this.releaseSeconds = releaseSeconds;
            this.releaseFraction = releaseFraction;
            this.minKmh = minKmh;
        }

        /// <summary>True while the brake is released (one ABS pulse in progress).</summary>
        public bool Active => releaseLeft > 0f;

        /// <summary>How many times ABS has released this wheel.</summary>
        public int Pulses { get; private set; }

        /// <param name="requested">Brake torque the driver asks for (N·m).</param>
        /// <param name="slip">Tyre slip in the rolling direction (WheelHit.forwardSlip); the sign is ignored.</param>
        /// <param name="speedKmh">Car speed.</param>
        /// <param name="dt">Physics step (s).</param>
        /// <returns>Brake torque to apply this step.</returns>
        public float Torque(float requested, float slip, float speedKmh, float dt)
        {
            if (requested <= 0f || Math.Abs(speedKmh) < minKmh)
            {
                releaseLeft = 0f;
                return requested;
            }
            if (releaseLeft > 0f)
            {
                releaseLeft -= dt;
                return requested * releaseFraction;
            }
            if (Math.Abs(slip) > slipLimit)
            {
                releaseLeft = releaseSeconds - dt;
                Pulses++;
                return requested * releaseFraction;
            }
            return requested;
        }
    }
}
