using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// Turns tyre slip into sound levels, from the physics only (never from which key is pressed).
    /// <para><b>Skid</b> (screech): the tyre slides sideways past its grip peak, or a wheel locks.</para>
    /// <para><b>Scrub</b> (low grind): a wheel turns much slower or faster than the road (locked
    /// under braking, or spinning on throttle).</para>
    /// Below a slip threshold a tyre is silent; the level rises to 1 at a "full" slip. Both fade out
    /// at walking speed, where a real tyre cannot screech. Pure C#: tested without Play.
    /// </summary>
    public sealed class TyreSlipSound
    {
        public readonly struct Level
        {
            public readonly float Skid, Scrub;
            public Level(float skid, float scrub) { Skid = skid; Scrub = scrub; }
        }

        readonly float sideStart, sideFull, forwardStart, forwardFull, silentKmh, fullKmh;

        /// <param name="sideStart">Sideways slip where the screech starts (about the friction curve's extremum).</param>
        /// <param name="sideFull">Sideways slip where it is at full volume.</param>
        /// <param name="forwardStart">Rolling slip where scrub starts (ABS keeps it under about 0.3).</param>
        /// <param name="forwardFull">Rolling slip where it is at full volume (1 = locked).</param>
        /// <param name="silentKmh">Silent at or below this speed.</param>
        /// <param name="fullKmh">Full loudness from this speed.</param>
        public TyreSlipSound(float sideStart = 0.2f, float sideFull = 0.6f,
                             float forwardStart = 0.4f, float forwardFull = 0.95f,
                             float silentKmh = 4f, float fullKmh = 30f)
        {
            if (sideFull <= sideStart || forwardFull <= forwardStart || fullKmh <= silentKmh)
                throw new ArgumentException("Each 'full' value must be above its 'start' value.");
            this.sideStart = sideStart;
            this.sideFull = sideFull;
            this.forwardStart = forwardStart;
            this.forwardFull = forwardFull;
            this.silentKmh = silentKmh;
            this.fullKmh = fullKmh;
        }

        /// <summary>One tyre. Slip signs are ignored (left/right, braking/accelerating).</summary>
        public Level Wheel(float sidewaysSlip, float forwardSlip, float speedKmh)
        {
            float speed = Ramp(Math.Abs(speedKmh), silentKmh, fullKmh);
            float side = Ramp(Math.Abs(sidewaysSlip), sideStart, sideFull);
            float fwd = Ramp(Math.Abs(forwardSlip), forwardStart, forwardFull);
            // A locked wheel also screeches a little; a sliding one also grinds a little.
            float skid = Math.Max(side, 0.6f * fwd) * speed;
            float scrub = Math.Max(fwd, 0.35f * side) * speed;
            return new Level(skid, scrub);
        }

        /// <summary>Whole vehicle: mostly the loudest tyre, a bit more when several slide.</summary>
        public static Level Mix(float maxSkid, float sumSkid, float maxScrub, float sumScrub, int wheels)
        {
            if (wheels <= 0) return new Level(0f, 0f);
            float skid = 0.75f * maxSkid + 0.25f * sumSkid / wheels;
            float scrub = 0.75f * maxScrub + 0.25f * sumScrub / wheels;
            return new Level(Math.Min(1f, skid), Math.Min(1f, scrub));
        }

        static float Ramp(float v, float start, float full)
        {
            float t = (v - start) / (full - start);
            return t < 0f ? 0f : t > 1f ? 1f : t;
        }
    }
}
