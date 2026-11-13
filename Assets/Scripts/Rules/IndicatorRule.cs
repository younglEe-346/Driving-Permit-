using UnityEngine;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// Indicators.
    /// Junction: the heading change between entering and leaving the zone tells whether the
    /// car turned left or right; the indicator shown when the car STARTED turning
    /// (heading changed by turnStartDeg) must match. Roundabout: the right indicator must be
    /// on when leaving. After any zone, an indicator still on after leftOnGraceSeconds
    /// (outside a zone) is a fault. All indicator faults are Minor.
    /// </summary>
    public sealed class IndicatorRule : RuleBase
    {
        public const string RuleName = "Indicator";
        public override string Name => RuleName;

        readonly float turnAngleDeg;
        readonly float turnStartDeg;
        readonly float leftOnGraceSeconds;

        bool inZone;
        ZoneKind kind;
        float entryHeading;
        bool turnStarted;
        TurnSignal indicatorAtTurnStart;

        bool watchingLeftOn;
        float exitTime;

        public IndicatorRule(float turnAngleDeg = 45f, float turnStartDeg = 15f, float leftOnGraceSeconds = 3f)
        {
            this.turnAngleDeg = turnAngleDeg;
            this.turnStartDeg = turnStartDeg;
            this.leftOnGraceSeconds = leftOnGraceSeconds;
        }

        public void ZoneEntered(ZoneKind zoneKind, in DrivingSnapshot car)
        {
            inZone = true;
            kind = zoneKind;
            entryHeading = car.HeadingDeg;
            turnStarted = false;
            indicatorAtTurnStart = TurnSignal.Off;
            watchingLeftOn = false;
        }

        public override void Check(in DrivingSnapshot car)
        {
            if (inZone && !turnStarted &&
                Mathf.Abs(Mathf.DeltaAngle(entryHeading, car.HeadingDeg)) >= turnStartDeg)
            {
                turnStarted = true;
                indicatorAtTurnStart = car.Indicator;
            }

            if (!watchingLeftOn || inZone) return;

            if (car.Indicator == TurnSignal.Off)
            {
                watchingLeftOn = false;
            }
            else if (car.Time - exitTime >= leftOnGraceSeconds)
            {
                watchingLeftOn = false;
                Raise(Severity.Minor, $"{car.Indicator} indicator left on after the turn", car);
            }
        }

        public void ZoneExited(in DrivingSnapshot car)
        {
            if (!inZone) return;
            inZone = false;

            if (kind == ZoneKind.Junction)
            {
                float delta = Mathf.DeltaAngle(entryHeading, car.HeadingDeg);
                TurnSignal turn = delta >= turnAngleDeg ? TurnSignal.Right
                                : delta <= -turnAngleDeg ? TurnSignal.Left
                                : TurnSignal.Off;

                if (turn != TurnSignal.Off)
                {
                    TurnSignal shown = turnStarted ? indicatorAtTurnStart : car.Indicator;
                    string dir = turn == TurnSignal.Left ? "left" : "right";
                    if (shown == TurnSignal.Off)
                        Raise(Severity.Minor, $"Turned {dir} without indicating", car);
                    else if (shown != turn)
                        Raise(Severity.Minor, $"Turned {dir} with the wrong indicator", car);
                }
            }
            else if (car.Indicator != TurnSignal.Right)
            {
                Raise(Severity.Minor, "Left the roundabout without the right indicator", car);
            }

            watchingLeftOn = true;
            exitTime = car.Time;
        }
    }
}
