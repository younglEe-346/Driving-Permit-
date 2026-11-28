namespace DrivingPermit.Rules
{
    /// <summary>
    /// A turn with the indicator on needs a look over that shoulder (cyclists, blind spot) from a
    /// few seconds before the junction until just after it. The first miss is only a reminder
    /// (a note on the report); after that a miss is a Minor fault, at most <see cref="MaxFaults"/>
    /// per exam, so one habit can not fail the exam on its own. Pure C#: tested without Play.
    /// </summary>
    public sealed class ShoulderCheckRule : RuleBase
    {
        public const string RuleName = "Shoulder check";
        public override string Name => RuleName;

        public const float BeforeSeconds = 7f;
        public const float AfterSeconds = 1.5f;
        public const int MaxFaults = 2;

        readonly LookHistory looks;
        TurnSignal pendingSide;
        float pendingTime;
        bool pending;

        public int Misses { get; private set; }
        public int FaultsGiven { get; private set; }
        /// <summary>Raised on the first miss: a friendly reminder instead of a fault.</summary>
        public event System.Action<string> Reminder;

        public ShoulderCheckRule(LookHistory looks) { this.looks = looks; }

        /// <summary>The car entered a junction with this indicator on.</summary>
        public void TurnStarted(TurnSignal side, in DrivingSnapshot car)
        {
            if (side == TurnSignal.Off) return;
            if (pending) Judge(car);
            if (looks.LookedWithin(side, car.Time, BeforeSeconds)) return;
            pending = true;
            pendingSide = side;
            pendingTime = car.Time;
        }

        public override void Check(in DrivingSnapshot car)
        {
            if (!pending) return;
            if (looks.LookedWithin(pendingSide, car.Time, car.Time - pendingTime)) { pending = false; return; }
            if (car.Time - pendingTime >= AfterSeconds) Judge(car);
        }

        void Judge(in DrivingSnapshot car)
        {
            pending = false;
            Misses++;
            string side = pendingSide == TurnSignal.Left ? "left" : "right";
            if (Misses == 1) { Reminder?.Invoke($"Reminder: look over your {side} shoulder before you turn"); return; }
            if (FaultsGiven >= MaxFaults) return;
            FaultsGiven++;
            Raise(Severity.Minor, $"Turned {side} without looking over the {side} shoulder", car);
        }
    }
}
