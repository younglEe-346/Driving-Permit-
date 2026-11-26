using System;
using System.Collections.Generic;

namespace DrivingPermit.Rules
{
    /// <summary>A walker on a zebra crossing, in the crossing's frame: x across the road (m), vx its speed along x (m/s).</summary>
    public readonly struct ZebraWalker
    {
        public readonly float X;
        public readonly float Vx;
        public ZebraWalker(float x, float vx) { X = x; Vx = vx; }
    }

    /// <summary>
    /// Zebra crossing judgement, for the examiner and for the pedestrians. Pure C#: tested without Play.
    /// <para>Examiner, when the car drives onto the crossing. A pedestrian only matters if they are in,
    /// or heading into, the car's path:</para>
    /// <list type="bullet">
    /// <item>within <see cref="PathMargin"/> of the car's sides, or walking towards it and less than
    /// <see cref="ConflictGap"/> away: Serious (they had to stop or jump back);</item>
    /// <item>further away but walking towards the car's side: Minor (the driver should have waited);</item>
    /// <item>walking away, already past the car's side, or standing at the far kerb: no fault.</item>
    /// </list>
    /// <para>Pedestrian at the kerb: steps out only if the car could stop for them comfortably
    /// (or is waiting already), never while the car is on the crossing.</para>
    /// </summary>
    public static class ZebraYield
    {
        /// <summary>Clear space a pedestrian needs either side of the car (m).</summary>
        public const float PathMargin = 1.5f;
        /// <summary>A pedestrian walking towards the car closer than this (m) is in conflict.</summary>
        public const float ConflictGap = 4f;
        /// <summary>Walking slower than this (m/s) counts as standing.</summary>
        public const float StandingSpeed = 0.2f;
        /// <summary>A car arriving sooner than this (s) could not stop comfortably: wait for it.</summary>
        public const float UnsafeArrivalSeconds = 4f;

        /// <summary>Fault for driving onto the crossing with these walkers on it; null = none.</summary>
        public static Severity? Judge(float carX, float carHalfWidth, IReadOnlyList<ZebraWalker> walkers, out string why)
        {
            Severity? worst = null;
            why = null;
            if (walkers == null) return null;
            foreach (ZebraWalker w in walkers)
            {
                float gap = Math.Abs(w.X - carX) - carHalfWidth;
                bool towards = Math.Abs(w.Vx) > StandingSpeed && w.Vx * (carX - w.X) > 0f;
                if (gap < PathMargin || (towards && gap < ConflictGap))
                {
                    why = "Did not give way to a pedestrian on the zebra crossing";
                    return Severity.Serious;
                }
                if (towards && worst == null)
                {
                    worst = Severity.Minor;
                    why = "Drove onto the zebra crossing while a pedestrian was walking towards your lane";
                }
            }
            return worst;
        }

        /// <summary>
        /// May a pedestrian at the kerb step out? <paramref name="carOnCrossing"/>: the car is on the stripes.
        /// <paramref name="carDistance"/>: from the car to the crossing along the road (m);
        /// <paramref name="carClosingSpeed"/>: how fast it gets closer (m/s, 0 or less = stopped / going away).
        /// <paramref name="carHasTurn"/>: the car waited for the last pedestrian and now gets to go.
        /// </summary>
        public static bool MayStepOut(bool carOnCrossing, float carDistance, float carClosingSpeed, bool carHasTurn)
        {
            if (carOnCrossing || carHasTurn) return false;
            if (carClosingSpeed <= 1f) return true;                     // stopped, waiting, or going away
            return carDistance / carClosingSpeed > UnsafeArrivalSeconds;
        }
    }
}
