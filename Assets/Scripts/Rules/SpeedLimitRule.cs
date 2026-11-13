namespace DrivingPermit.Rules
{
    /// <summary>
    /// Speeding. One offence = one "episode": it starts when the car goes above
    /// limit + tolerance for longer than the grace time, and only ends when the car is back
    /// at or below the limit. So 55 km/h in a 50 zone for 3 s gives ONE fault, not one per frame.
    /// If, in the same episode, the car goes more than seriousOverKmh above the limit,
    /// one extra Serious fault is raised.
    /// </summary>
    public sealed class SpeedLimitRule : RuleBase
    {
        public const string RuleName = "SpeedLimit";
        public override string Name => RuleName;

        readonly float toleranceKmh;
        readonly float graceSeconds;
        readonly float seriousOverKmh;

        float lastTime = -1f;
        float overSeconds;
        bool minorRaised;
        bool seriousRaised;

        /// <summary>Current limit in km/h; 0 or less means no limit.</summary>
        public float LimitKmh { get; private set; }

        public SpeedLimitRule(float initialLimitKmh = 50f, float toleranceKmh = 2f,
                              float graceSeconds = 1f, float seriousOverKmh = 20f)
        {
            LimitKmh = initialLimitKmh;
            this.toleranceKmh = toleranceKmh;
            this.graceSeconds = graceSeconds;
            this.seriousOverKmh = seriousOverKmh;
        }

        public void SetLimit(float limitKmh) => LimitKmh = limitKmh;

        public override void Check(in DrivingSnapshot car)
        {
            float dt = lastTime < 0f ? 0f : car.Time - lastTime;
            lastTime = car.Time;

            if (LimitKmh <= 0f || car.SpeedKmh <= LimitKmh)
            {
                // Back at or under the limit: the episode is over, re-arm.
                overSeconds = 0f;
                minorRaised = false;
                seriousRaised = false;
                return;
            }

            if (car.SpeedKmh <= LimitKmh + toleranceKmh) return; // inside the tolerance band

            overSeconds += dt;
            if (overSeconds < graceSeconds) return;

            float over = car.SpeedKmh - LimitKmh;
            if (over > seriousOverKmh && !seriousRaised)
            {
                seriousRaised = true;
                minorRaised = true;
                Raise(Severity.Serious, $"{car.SpeedKmh:0} km/h in a {LimitKmh:0} km/h zone (more than {seriousOverKmh:0} over)", car);
            }
            else if (!minorRaised)
            {
                minorRaised = true;
                Raise(Severity.Minor, $"{car.SpeedKmh:0} km/h in a {LimitKmh:0} km/h zone", car);
            }
        }
    }
}
