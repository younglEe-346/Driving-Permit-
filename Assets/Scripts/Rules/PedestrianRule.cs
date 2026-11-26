using System.Collections.Generic;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// Zebra crossing: driving onto the crossing when a pedestrian is in, or heading into, the car's
    /// path. See <see cref="ZebraYield.Judge"/> for what is Serious, Minor or fine.
    /// </summary>
    public sealed class PedestrianRule : RuleBase
    {
        public const string RuleName = "Pedestrian";
        public override string Name => RuleName;

        /// <param name="carX">The car's centre across the road, in the crossing's frame (m).</param>
        /// <param name="carHalfWidth">Half the vehicle's width (m).</param>
        public void CrossingEntered(float carX, float carHalfWidth, IReadOnlyList<ZebraWalker> walkers, in DrivingSnapshot car)
        {
            Severity? s = ZebraYield.Judge(carX, carHalfWidth, walkers, out string why);
            if (s.HasValue) Raise(s.Value, why, car);
        }
    }
}
