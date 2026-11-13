namespace DrivingPermit.Rules
{
    /// <summary>
    /// Traffic lights, checked when the car's nose crosses the stop line in the light's direction.
    /// Green: fine. Amber that just started (car too close to stop safely): allowed.
    /// Amber that has been on longer than the grace time: Minor ("should have stopped").
    /// Red: Serious.
    /// </summary>
    public sealed class RedLightRule : RuleBase
    {
        public const string RuleName = "RedLight";
        public override string Name => RuleName;

        readonly float amberGraceSeconds;

        public RedLightRule(float amberGraceSeconds = 2.5f) => this.amberGraceSeconds = amberGraceSeconds;

        public void LineCrossed(LightColor color, float secondsInColor, in DrivingSnapshot car)
        {
            switch (color)
            {
                case LightColor.Red:
                    Raise(Severity.Serious, $"Crossed a red light at {car.SpeedKmh:0} km/h", car);
                    break;
                case LightColor.Amber when secondsInColor > amberGraceSeconds:
                    Raise(Severity.Minor, $"Crossed late on amber ({secondsInColor:0.0} s after it turned amber)", car);
                    break;
            }
        }
    }
}
