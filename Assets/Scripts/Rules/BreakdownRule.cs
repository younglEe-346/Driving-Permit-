using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// A flat tyre: stop safely within <see cref="StopSeconds"/> and switch the hazard lights on
    /// (before stopping or within <see cref="HazardSeconds"/> after). Either missed is one Minor
    /// fault for that breakdown. Pure C#: tested without Play.
    /// </summary>
    public sealed class BreakdownRule : RuleBase
    {
        public const string RuleName = "Breakdown";
        public override string Name => RuleName;

        public const float StopSeconds = 25f;
        public const float HazardSeconds = 8f;

        float since, stoppedFor;
        bool active, stopped, hazardsUsed, given;

        public bool Active => active;
        public bool Handled => active && stopped && hazardsUsed;

        public void Start() { active = true; since = 0f; stoppedFor = 0f; stopped = false; hazardsUsed = false; given = false; }
        public void End() => active = false;

        public void Track(bool hazards, float dt, in DrivingSnapshot car)
        {
            if (!active || dt <= 0f) return;
            since += dt;
            if (hazards) hazardsUsed = true;
            if (car.IsStopped) { stopped = true; stoppedFor += dt; }
            if (given) return;
            if (!stopped && since > StopSeconds)
            {
                given = true;
                Raise(Severity.Minor, "Kept driving on a flat tyre instead of stopping", car);
            }
            else if (stopped && !hazardsUsed && stoppedFor > HazardSeconds)
            {
                given = true;
                Raise(Severity.Minor, "Broke down without the hazard lights on", car);
            }
        }
    }
}
