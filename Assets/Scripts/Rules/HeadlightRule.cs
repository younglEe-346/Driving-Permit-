using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// After dark the headlights must be on while driving. Dusk gets a grace time
    /// (<see cref="GraceSeconds"/> of driving in the dark with no lights). One Minor fault per
    /// night. Pure C#: tested without Play.
    /// </summary>
    public sealed class HeadlightRule : RuleBase
    {
        public const string RuleName = "Headlights";
        public override string Name => RuleName;

        public const float GraceSeconds = 15f;
        public const float MovingKmh = 5f;

        float darkNoLights;
        bool given;

        public float SecondsWithoutLights => darkNoLights;

        public void Track(bool dark, bool lightsOn, float dt, in DrivingSnapshot car)
        {
            if (!dark) { darkNoLights = 0f; given = false; return; }      // a new night is a new chance
            if (given || dt <= 0f) return;
            if (lightsOn) { darkNoLights = 0f; return; }
            if (Math.Abs(car.SpeedKmh) < MovingKmh) return;
            darkNoLights += dt;
            if (darkNoLights < GraceSeconds) return;
            given = true;
            Raise(Severity.Minor, "Drove in the dark without headlights", car);
        }
    }
}
