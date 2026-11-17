using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// Speed-dependent steering lock: full lock up to <c>lowKmh</c> (parking, tight corners),
    /// a smooth S-curve down to <c>highAngle</c> at <c>highKmh</c> and above (no twitchy lane changes
    /// or rollovers at speed). Pure C#, so it is tested without Play.
    /// </summary>
    public sealed class SteeringLimit
    {
        readonly float lowKmh, highKmh, lowAngle, highAngle;

        public SteeringLimit(float lowKmh, float highKmh, float lowAngle, float highAngle)
        {
            if (highKmh <= lowKmh) throw new ArgumentException("highKmh must be above lowKmh.");
            if (highAngle > lowAngle) throw new ArgumentException("highAngle must not exceed lowAngle.");
            this.lowKmh = lowKmh;
            this.highKmh = highKmh;
            this.lowAngle = lowAngle;
            this.highAngle = highAngle;
        }

        /// <summary>Largest wheel angle (degrees) allowed at this speed (sign of speed ignored).</summary>
        public float MaxAngle(float speedKmh)
        {
            float t = (Math.Abs(speedKmh) - lowKmh) / (highKmh - lowKmh);
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            t = t * t * (3f - 2f * t);                              // smoothstep: no kink at either end
            return lowAngle + (highAngle - lowAngle) * t;
        }
    }
}
