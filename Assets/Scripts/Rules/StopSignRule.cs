namespace DrivingPermit.Rules
{
    /// <summary>
    /// Stop sign: the car must come to a full stop (CarState "stopped", i.e. under 0.5 km/h)
    /// inside the approach zone, before its nose touches the line.
    /// The approach zone arms the check, so crossing the line from the other side is ignored.
    /// Rolling through (e.g. at 3 km/h) is a Serious fault.
    /// </summary>
    public sealed class StopSignRule : RuleBase
    {
        public const string RuleName = "StopSign";
        public override string Name => RuleName;

        object armedLine;
        bool stoppedBeforeLine;

        public bool IsArmed => armedLine != null;

        /// <summary>The car entered the zone just before the stop line <paramref name="line"/>.</summary>
        public void ApproachEntered(object line)
        {
            armedLine = line;
            stoppedBeforeLine = false;
        }

        /// <summary>The car left the approach zone; if it never crossed the line (backed out), disarm.</summary>
        public void ApproachExited(object line)
        {
            if (ReferenceEquals(armedLine, line)) armedLine = null;
        }

        public override void Check(in DrivingSnapshot car)
        {
            if (armedLine != null && car.IsStopped) stoppedBeforeLine = true;
        }

        /// <summary>The car's nose reached the stop line.</summary>
        public void LineCrossed(object line, in DrivingSnapshot car)
        {
            if (!ReferenceEquals(armedLine, line)) return; // not approached from the sign's side
            armedLine = null;

            if (!stoppedBeforeLine)
                Raise(Severity.Serious, $"Did not stop at the stop sign (crossed the line at {car.SpeedKmh:0.0} km/h)", car);
        }
    }
}
