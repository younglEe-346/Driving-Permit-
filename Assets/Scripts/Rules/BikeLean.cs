using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// How a motorcycle turns: the rider leans it, and the lean sets the turn, not the other way round.
    /// <list type="bullet">
    /// <item>The steering input asks for a lean angle (more lean allowed the faster you go).</item>
    /// <item>The bike rolls towards it with inertia: a critically damped spring, rate limited.</item>
    /// <item>A balanced turn at lean θ and speed v has radius v² / (g·tan θ); a bike of wheelbase L
    /// turns that radius with the front wheel at δ = atan(L·g·tan θ / v²). So at speed a big lean
    /// needs only a few degrees of steering.</item>
    /// <item>At walking pace there is no lean: the bars are turned directly (feet-down manoeuvring).</item>
    /// <item>To start a lean, a rider first pushes the bars the other way (countersteer): the visual
    /// bar angle shows it, in proportion to the roll rate.</item>
    /// </list>
    /// Pure C#: tested without Play. Angles in degrees, + = right.
    /// </summary>
    public sealed class BikeLean
    {
        const float G = 9.81f;
        const float Deg = 180f / (float)Math.PI;

        readonly float maxLeanDeg, wheelbase, directSteerDeg, noLeanKmh, fullLeanKmh, rollOmega, maxRollRate, countersteer;

        /// <param name="maxLeanDeg">Most lean the rider uses (full input at speed).</param>
        /// <param name="wheelbase">Axle to axle, metres.</param>
        /// <param name="directSteerDeg">Bar angle at full input at walking pace.</param>
        /// <param name="noLeanKmh">Below this speed: no lean, direct steering.</param>
        /// <param name="fullLeanKmh">From this speed the full lean is allowed.</param>
        /// <param name="rollOmega">How fast the bike rolls into the lean (1/s).</param>
        /// <param name="maxRollRate">Fastest roll, degrees per second.</param>
        /// <param name="countersteer">Visual bar push against the turn, degrees per (degree/second) of roll.</param>
        public BikeLean(float maxLeanDeg = 42f, float wheelbase = 1.42f, float directSteerDeg = 30f,
                        float noLeanKmh = 6f, float fullLeanKmh = 35f, float rollOmega = 7f,
                        float maxRollRate = 90f, float countersteer = 0.06f)
        {
            if (fullLeanKmh <= noLeanKmh) throw new ArgumentException("fullLeanKmh must be above noLeanKmh.");
            if (wheelbase <= 0f) throw new ArgumentException("wheelbase must be positive.");
            this.maxLeanDeg = maxLeanDeg;
            this.wheelbase = wheelbase;
            this.directSteerDeg = directSteerDeg;
            this.noLeanKmh = noLeanKmh;
            this.fullLeanKmh = fullLeanKmh;
            this.rollOmega = rollOmega;
            this.maxRollRate = maxRollRate;
            this.countersteer = countersteer;
        }

        /// <summary>Lean angle now (+ = top to the right).</summary>
        public float Lean { get; private set; }
        /// <summary>Roll rate, degrees per second.</summary>
        public float LeanRate { get; private set; }
        /// <summary>Front wheel angle for the physics.</summary>
        public float Steer { get; private set; }
        /// <summary>Handlebar angle to show: Steer plus the countersteer push.</summary>
        public float BarAngle { get; private set; }

        /// <summary>Lean the rider asks for with this input at this speed.</summary>
        public float TargetLean(float input, float speedKmh)
        {
            float ramp = Smooth(Ramp(Math.Abs(speedKmh), noLeanKmh, fullLeanKmh));
            return Math.Clamp(input, -1f, 1f) * maxLeanDeg * ramp;
        }

        /// <summary>Front-wheel angle of a balanced turn at this lean and speed.</summary>
        public float SteerForLean(float leanDeg, float speedKmh)
        {
            float v = Math.Max(Math.Abs(speedKmh) / 3.6f, 1.5f);
            return (float)Math.Atan(wheelbase * G * Math.Tan(leanDeg / Deg) / (v * v)) * Deg;
        }

        public void Step(float input, float speedKmh, float dt)
        {
            if (dt <= 0f) return;
            float target = TargetLean(input, speedKmh);
            float accel = rollOmega * rollOmega * (target - Lean) - 2f * rollOmega * LeanRate;
            LeanRate = Math.Clamp(LeanRate + accel * dt, -maxRollRate, maxRollRate);
            Lean = Math.Clamp(Lean + LeanRate * dt, -maxLeanDeg, maxLeanDeg);

            float w = Ramp(Math.Abs(speedKmh), noLeanKmh, noLeanKmh + 10f);    // direct -> lean steering
            float direct = Math.Clamp(input, -1f, 1f) * directSteerDeg;
            Steer = direct + (SteerForLean(Lean, speedKmh) - direct) * w;
            BarAngle = Steer - countersteer * LeanRate * w;
        }

        public void Reset()
        {
            Lean = LeanRate = Steer = BarAngle = 0f;
        }

        static float Ramp(float x, float a, float b) => Math.Clamp((x - a) / (b - a), 0f, 1f);
        static float Smooth(float t) => t * t * (3f - 2f * t);
    }
}
