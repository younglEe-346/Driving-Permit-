using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// How an AI driver speeds up and slows down: the Intelligent Driver Model (Treiber, 2000), a
    /// standard traffic-simulation model. It accelerates gently to its desired speed on a free road
    /// and keeps a safe, speed-dependent gap to whatever is ahead (a car, a pedestrian, or a stop
    /// line, which is just an obstacle that does not move). It never rear-ends: the closer and
    /// faster it closes in, the harder it brakes. Pure C#: tested without Play.
    /// </summary>
    public sealed class FollowingModel
    {
        readonly float maxAccel, comfortDecel, minGap, timeHeadway, maxDecel;

        /// <param name="maxAccel">m/s² on a free road (a calm driver: about 2).</param>
        /// <param name="comfortDecel">m/s² of normal braking (about 3).</param>
        /// <param name="minGap">Metres left to the obstacle when stopped behind it.</param>
        /// <param name="timeHeadway">Seconds of gap kept when following (about 1.2 to 2).</param>
        /// <param name="maxDecel">Hardest braking allowed, m/s² (an emergency stop: about 8).</param>
        public FollowingModel(float maxAccel = 2f, float comfortDecel = 3f, float minGap = 2.5f,
                              float timeHeadway = 1.4f, float maxDecel = 8f)
        {
            if (maxAccel <= 0f || comfortDecel <= 0f || maxDecel <= 0f) throw new ArgumentException("Accelerations must be > 0.");
            this.maxAccel = maxAccel;
            this.comfortDecel = comfortDecel;
            this.minGap = minGap;
            this.timeHeadway = timeHeadway;
            this.maxDecel = maxDecel;
        }

        public float MinGap => minGap;

        /// <param name="speed">Own speed, m/s (≥ 0).</param>
        /// <param name="desiredSpeed">Speed wanted on a free road, m/s.</param>
        /// <param name="gap">Bumper-to-obstacle distance, m (PositiveInfinity = nothing ahead).</param>
        /// <param name="closingSpeed">Own speed minus the obstacle's speed, m/s (positive = getting closer).</param>
        /// <returns>Acceleration, m/s², between -maxDecel and maxAccel.</returns>
        public float Acceleration(float speed, float desiredSpeed, float gap, float closingSpeed)
        {
            speed = Math.Max(0f, speed);
            float free = desiredSpeed > 0.1f ? 1f - Pow4(speed / desiredSpeed) : -1f;
            float interaction = 0f;
            if (!float.IsPositiveInfinity(gap))
            {
                float wanted = minGap + Math.Max(0f, speed * timeHeadway +
                               speed * closingSpeed / (2f * (float)Math.Sqrt(maxAccel * comfortDecel)));
                float g = Math.Max(gap, 0.05f);
                interaction = (wanted / g) * (wanted / g);
            }
            float a = maxAccel * (free - interaction);
            return a < -maxDecel ? -maxDecel : a > maxAccel ? maxAccel : a;
        }

        /// <summary>Braking distance (m) from <paramref name="speed"/> m/s at comfortable deceleration.</summary>
        public float ComfortStopDistance(float speed) => speed * speed / (2f * comfortDecel);

        /// <summary>
        /// Must the driver stop for this light? Red: yes, unless already over the line.
        /// Amber: yes if it can stop comfortably before the line, otherwise it goes on (like the exam rule).
        /// </summary>
        /// <param name="distanceToLine">Front bumper to the stop line, m (negative = already past it).</param>
        public bool StopsFor(LightColor color, float distanceToLine, float speed)
        {
            if (distanceToLine < -0.5f) return false;
            switch (color)
            {
                case LightColor.Red: return true;
                case LightColor.Amber: return distanceToLine >= ComfortStopDistance(speed) - 1f;
                default: return false;
            }
        }

        static float Pow4(float x) { x *= x; return x * x; }
    }
}
