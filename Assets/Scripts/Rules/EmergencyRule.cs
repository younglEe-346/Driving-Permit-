using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// An ambulance with its siren on is close behind you: slow down and keep right so it can
    /// get past. Staying in its way above <see cref="YieldKmh"/> for more than
    /// <see cref="PatienceSeconds"/> is a Minor fault, once per ambulance.
    /// Pure C#: tested without Play.
    /// </summary>
    public sealed class EmergencyRule : RuleBase
    {
        public const string RuleName = "Emergency vehicle";
        public override string Name => RuleName;

        public const float YieldKmh = 12f;
        public const float PatienceSeconds = 8f;

        float inTheWay;
        bool given;

        public float SecondsInTheWay => inTheWay;
        /// <summary>The fault for this ambulance was given.</summary>
        public bool Given => given;

        /// <summary>A new ambulance: a new chance.</summary>
        public void NewVehicle()
        {
            inTheWay = 0f;
            given = false;
        }

        public void Track(bool closeBehind, float playerKmh, float dt, in DrivingSnapshot car)
        {
            if (given || dt <= 0f) return;
            if (closeBehind && Math.Abs(playerKmh) > YieldKmh) inTheWay += dt;
            else if (!closeBehind) inTheWay = Math.Max(0f, inTheWay - dt);
            if (inTheWay < PatienceSeconds) return;
            given = true;
            Raise(Severity.Minor, $"Did not let the ambulance pass (siren behind you for {inTheWay:0} s)", car);
        }
    }
}
