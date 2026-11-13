using DrivingPermit.Rules;
using NUnit.Framework;
using UnityEngine;

namespace DrivingPermit.Tests
{
    /// <summary>Syllabus: the parking test passes and fails correctly on 3 hand-placed positions.</summary>
    public class ParkingJudgeTests
    {
        static readonly Vector2 BayCenter = new Vector2(-80f, -18f);
        static readonly Vector2 BayOut = Vector2.up;            // the aisle is to the north
        static readonly Vector2 BaySize = new Vector2(3f, 5.5f);
        static readonly Vector2 CarSize = new Vector2(2.2f, 4f);

        static ParkingResult Judge(Vector2 carOffset, float yawDeg, bool cones = false)
        {
            float r = yawDeg * Mathf.Deg2Rad;
            var forward = new Vector2(Mathf.Sin(r), Mathf.Cos(r)); // yaw 0 = north
            var s = new ParkingSituation(BayCenter, BayOut, BaySize, BayCenter + carOffset, forward, CarSize, cones);
            return ParkingJudge.Judge(s, 10f);
        }

        [Test]
        public void Position_A_centred_straight_reversed_in_passes()
        {
            ParkingResult r = Judge(Vector2.zero, 3f);
            Assert.IsTrue(r.Passed, r.Summary);
        }

        [Test]
        public void Position_B_angled_15_degrees_fails()
        {
            ParkingResult r = Judge(Vector2.zero, 15f);
            Assert.IsFalse(r.Passed);
            Assert.IsFalse(r.Straight);
        }

        [Test]
        public void Position_C_half_out_of_the_bay_fails()
        {
            ParkingResult r = Judge(new Vector2(0f, 2.5f), 0f);
            Assert.IsFalse(r.Passed);
            Assert.IsFalse(r.Inside);
        }

        [Test]
        public void Driving_in_forwards_fails()
        {
            ParkingResult r = Judge(Vector2.zero, 180f);
            Assert.IsFalse(r.Passed);
            StringAssert.Contains("forwards", r.Summary);
        }

        [Test]
        public void Touching_a_cone_fails()
        {
            ParkingResult r = Judge(Vector2.zero, 0f, cones: true);
            Assert.IsFalse(r.Passed);
        }

        [Test]
        public void Exactly_10_degrees_still_passes()
        {
            Assert.IsTrue(Judge(Vector2.zero, 10f).Passed);
        }
    }
}
