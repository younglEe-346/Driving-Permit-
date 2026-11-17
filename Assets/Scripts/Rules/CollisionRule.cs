using System.Collections.Generic;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// Collisions. A light touch (below seriousImpactKmh) is Minor; a real impact, or any
    /// contact with a pedestrian, is Serious. The same object can only give one fault per
    /// cooldown, so one crash with several contact points is one fault.
    /// Being hit is not a fault: nothing counts while the car stands still, nor when the other
    /// road user drove into the car (an AI car from behind).
    /// </summary>
    public sealed class CollisionRule : RuleBase
    {
        public const string RuleName = "Collision";
        public override string Name => RuleName;

        readonly float seriousImpactKmh;
        readonly float cooldownSeconds;
        readonly Dictionary<object, float> lastHit = new Dictionary<object, float>();

        public CollisionRule(float seriousImpactKmh = 8f, float cooldownSeconds = 2f)
        {
            this.seriousImpactKmh = seriousImpactKmh;
            this.cooldownSeconds = cooldownSeconds;
        }

        public void Collided(object other, string otherName, float impactKmh, bool alwaysSerious, in DrivingSnapshot car,
                             bool otherAtFault = false)
        {
            // Someone walking or driving into a car that is standing still is not the driver's fault.
            if (car.IsStopped || otherAtFault) return;
            if (lastHit.TryGetValue(other, out float t) && car.Time - t < cooldownSeconds) return;
            lastHit[other] = car.Time;

            bool serious = alwaysSerious || impactKmh >= seriousImpactKmh;
            Raise(serious ? Severity.Serious : Severity.Minor,
                  $"{(serious ? "Hit" : "Touched")} {otherName} at {impactKmh:0} km/h", car);
        }
    }
}
