using System.Collections.Generic;
using DrivingPermit.Rules;
using NUnit.Framework;

namespace DrivingPermit.Tests
{
    public class ZebraYieldTests
    {
        const float CarX = 2f;        // right-hand lane of an 8 m road
        const float Half = 0.95f;     // half a car's width

        static Severity? Judge(params ZebraWalker[] w) => ZebraYield.Judge(CarX, Half, w, out _);

        [Test]
        public void A_pedestrian_in_your_path_is_serious()
        {
            Assert.AreEqual(Severity.Serious, Judge(new ZebraWalker(2.5f, 1.4f)), "right in front of the car");
            Assert.AreEqual(Severity.Serious, Judge(new ZebraWalker(-0.2f, 0f)), "standing just beside the lane");
            Assert.AreEqual(Severity.Serious, Judge(new ZebraWalker(-1.5f, 1.4f)), "3 m away and walking into the lane");
        }

        [Test]
        public void A_pedestrian_coming_from_the_far_side_is_minor()
        {
            Assert.AreEqual(Severity.Minor, Judge(new ZebraWalker(-4f, 1.4f)), "just off the far kerb, heading your way");
            ZebraYield.Judge(CarX, Half, new[] { new ZebraWalker(-4f, 1.4f) }, out string why);
            StringAssert.Contains("towards your lane", why);
        }

        [Test]
        public void A_pedestrian_past_your_lane_or_walking_away_is_fine()
        {
            Assert.IsNull(Judge(new ZebraWalker(4.8f, 1.4f)), "crossed your lane, almost on the pavement");
            Assert.IsNull(Judge(new ZebraWalker(-2f, -1.4f)), "on the other half, walking away from you");
            Assert.IsNull(Judge(new ZebraWalker(-4.2f, 0f)), "standing at the far kerb");
            Assert.IsNull(Judge(), "nobody");
        }

        [Test]
        public void The_worst_walker_decides()
        {
            Assert.AreEqual(Severity.Serious, Judge(new ZebraWalker(5f, 1.4f), new ZebraWalker(-4f, 1.4f), new ZebraWalker(2f, 0f)));
        }

        [Test]
        public void Pedestrians_step_out_only_when_the_car_can_stop()
        {
            Assert.IsTrue(ZebraYield.MayStepOut(false, 10f, 0f, false), "car waiting at the line: go");
            Assert.IsTrue(ZebraYield.MayStepOut(false, 3f, -5f, false), "car driving away: go");
            Assert.IsTrue(ZebraYield.MayStepOut(false, 80f, 13.9f, false), "car 80 m away at 50 km/h: 5.8 s, it can stop");
            Assert.IsFalse(ZebraYield.MayStepOut(false, 30f, 13.9f, false), "car 30 m away at 50 km/h: too close to stop");
            Assert.IsFalse(ZebraYield.MayStepOut(true, 0f, 0f, false), "car on the stripes: wait");
            Assert.IsFalse(ZebraYield.MayStepOut(false, 10f, 0f, true), "the car waited for us: its turn now");
        }

        [Test]
        public void The_rule_reports_the_judgement()
        {
            var rule = new PedestrianRule();
            var faults = new List<Fault>();
            rule.FaultRaised += faults.Add;
            rule.CrossingEntered(CarX, Half, new[] { new ZebraWalker(5f, 1.4f) }, Snap.At(10f, 20f));
            Assert.AreEqual(0, faults.Count, "walked past: no fault");
            rule.CrossingEntered(CarX, Half, new[] { new ZebraWalker(1f, 1.4f) }, Snap.At(10f, 20f));
            Assert.AreEqual(1, faults.Count);
            Assert.AreEqual(Severity.Serious, faults[0].Severity);
        }
    }
}
