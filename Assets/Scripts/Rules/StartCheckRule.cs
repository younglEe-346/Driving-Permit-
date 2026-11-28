using System.Collections.Generic;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// Before pulling away the first time: seatbelt on, left indicator, a look over the left
    /// shoulder. Anything missed is ONE Minor fault that lists what was missed (never one per
    /// item). Later, driving without the belt is one more Minor, once.
    /// Pure C#: tested without Play.
    /// </summary>
    public sealed class StartCheckRule : RuleBase
    {
        public const string RuleName = "Start check";
        public override string Name => RuleName;

        /// <summary>The car counts as "pulling away" above this speed.</summary>
        public const float PullAwayKmh = 4f;
        /// <summary>The indicator or the look may come this many seconds before pulling away.</summary>
        public const float WindowSeconds = 8f;
        public const float BeltSpeedKmh = 10f;

        readonly LookHistory looks;
        float lastLeftIndicator = float.NegativeInfinity;
        bool judged, beltGiven;

        public bool Judged => judged;
        public bool Belt { get; set; }

        public StartCheckRule(LookHistory looks) { this.looks = looks; }

        public override void Check(in DrivingSnapshot car)
        {
            if (car.Indicator == TurnSignal.Left) lastLeftIndicator = car.Time;
            if (!judged)
            {
                if (car.SpeedKmh < PullAwayKmh) return;
                judged = true;
                var missed = new List<string>();
                if (!Belt) missed.Add("seatbelt");
                if (car.Time - lastLeftIndicator > WindowSeconds) missed.Add("left indicator");
                if (!looks.LookedWithin(TurnSignal.Left, car.Time, WindowSeconds)) missed.Add("look over the left shoulder");
                if (missed.Count == 0) return;
                if (!Belt) beltGiven = true;          // already counted here
                Raise(Severity.Minor, "Pulled away without: " + string.Join(", ", missed), car);
                return;
            }
            if (!beltGiven && !Belt && car.SpeedKmh > BeltSpeedKmh)
            {
                beltGiven = true;
                Raise(Severity.Minor, "Drove without the seatbelt", car);
            }
        }
    }
}
