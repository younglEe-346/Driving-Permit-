using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// A pretend gearbox for the engine sound. The car has no real gears (WheelColliders take a
    /// torque), so this picks a gear from the speed and works out the engine rpm, giving the
    /// familiar "rev up, change gear, rpm drops" pattern. Plain C#: tested without Play.
    /// </summary>
    public sealed class EngineSoundModel
    {
        readonly float idleRpm;
        readonly float shiftUpRpm;
        readonly float afterShiftRpm;
        readonly float launchRpm;
        readonly float[] gearTopKmh;

        /// <param name="idleRpm">Rpm when stopped with no throttle (about 850).</param>
        /// <param name="shiftUpRpm">Rpm at the top of each gear, where it changes up.</param>
        /// <param name="afterShiftRpm">Rpm at the bottom of gears 2 and higher, just after a change.</param>
        /// <param name="launchRpm">Extra rpm from the throttle when pulling away (clutch slip).</param>
        /// <param name="gearTopKmh">Top speed of each gear, in increasing order.</param>
        public EngineSoundModel(float idleRpm, float shiftUpRpm, float afterShiftRpm, float launchRpm, float[] gearTopKmh)
        {
            if (gearTopKmh == null || gearTopKmh.Length == 0)
                throw new ArgumentException("Give at least one gear.");
            for (int i = 0; i < gearTopKmh.Length; i++)
            {
                float low = i == 0 ? 0f : gearTopKmh[i - 1];
                if (gearTopKmh[i] <= low)
                    throw new ArgumentException("Gear top speeds must go up: " + string.Join(", ", gearTopKmh));
            }
            if (!(idleRpm > 0f && afterShiftRpm >= idleRpm && shiftUpRpm > afterShiftRpm))
                throw new ArgumentException("Need 0 < idleRpm <= afterShiftRpm < shiftUpRpm.");

            this.idleRpm = idleRpm;
            this.shiftUpRpm = shiftUpRpm;
            this.afterShiftRpm = afterShiftRpm;
            this.launchRpm = Math.Max(0f, launchRpm);
            this.gearTopKmh = (float[])gearTopKmh.Clone();
        }

        public int GearCount => gearTopKmh.Length;

        /// <summary>Gear 1..GearCount for this speed (reverse uses gear 1).</summary>
        public int GearFor(float speedKmh)
        {
            float s = Math.Abs(speedKmh);
            for (int i = 0; i < gearTopKmh.Length; i++)
                if (s <= gearTopKmh[i]) return i + 1;
            return gearTopKmh.Length;
        }

        /// <summary>Engine rpm for this speed and throttle (0..1).</summary>
        public float Rpm(float speedKmh, float throttle)
        {
            float s = Math.Abs(speedKmh);
            int gear = GearFor(s);
            float low = gear == 1 ? 0f : gearTopKmh[gear - 2];
            float high = gearTopKmh[gear - 1];
            float t = Clamp01((s - low) / (high - low));
            float bottom = gear == 1 ? idleRpm : afterShiftRpm;
            float rpm = bottom + (shiftUpRpm - bottom) * t;

            // Pulling away: the clutch slips, so the throttle lifts the rpm above "speed only".
            float launch = idleRpm + launchRpm * Clamp01(throttle);
            return Math.Max(rpm, launch);
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
