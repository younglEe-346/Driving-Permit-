namespace DrivingPermit.Rules
{
    /// <summary>
    /// Traffic lights, checked when the car's nose reaches the stop line in the light's direction.
    /// <list type="bullet">
    /// <item>Green: fine. Amber that just started (car too close to stop safely): allowed.
    /// Amber on longer than the grace time: Minor ("should have stopped").</item>
    /// <item>Red: the car is watched (<see cref="Track"/>). Only going on past the line
    /// (nose more than <see cref="PassedMetres"/> over it) is Serious. Stopping with the nose a little
    /// over the line is Minor ("stopped over the line"). Stopping on the line, or the light turning
    /// green first, is fine.</item>
    /// </list>
    /// </summary>
    public sealed class RedLightRule : RuleBase
    {
        public const string RuleName = "RedLight";
        public override string Name => RuleName;

        /// <summary>Nose this far over the line on red = the car went through.</summary>
        public const float PassedMetres = 2.5f;
        /// <summary>Stopped with the nose more than this over the line = Minor.</summary>
        public const float OverLineMetres = 0.5f;

        readonly float amberGraceSeconds;
        bool watching;
        bool overLineGiven;

        public RedLightRule(float amberGraceSeconds = 2.5f) => this.amberGraceSeconds = amberGraceSeconds;

        /// <summary>True while a car that reached the line on red is being watched.</summary>
        public bool Watching => watching;

        public void LineCrossed(LightColor color, float secondsInColor, in DrivingSnapshot car)
        {
            switch (color)
            {
                case LightColor.Red:
                    watching = true;
                    overLineGiven = false;
                    break;
                case LightColor.Amber when secondsInColor > amberGraceSeconds:
                    Raise(Severity.Minor, $"Crossed late on amber ({secondsInColor:0.0} s after it turned amber)", car);
                    break;
            }
        }

        /// <summary>
        /// Every physics step after the nose reached the line on red. <paramref name="nosePastMetres"/>:
        /// how far the nose is over the line (negative = behind it).
        /// </summary>
        public void Track(LightColor color, float nosePastMetres, float speedKmh, in DrivingSnapshot car)
        {
            if (!watching) return;
            if (color == LightColor.Green || nosePastMetres < -1f) { watching = false; return; }   // green, or backed off
            if (nosePastMetres > PassedMetres)
            {
                watching = false;
                Raise(Severity.Serious, $"Crossed a red light at {speedKmh:0} km/h", car);
                return;
            }
            if (speedKmh < 1f && nosePastMetres > OverLineMetres && !overLineGiven)
            {
                overLineGiven = true;
                Raise(Severity.Minor, $"Stopped {nosePastMetres:0.0} m over the stop line at a red light", car);
            }
        }
    }
}
