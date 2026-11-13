using System.Collections.Generic;
using DrivingPermit.Rules;
using NUnit.Framework;

namespace DrivingPermit.Tests
{
    public class SpeedLimitRuleTests
    {
        static List<Fault> Drive(SpeedLimitRule rule, float speedKmh, float seconds, float step, ref float t)
        {
            var faults = new List<Fault>();
            rule.FaultRaised += faults.Add;
            for (float end = t + seconds; t < end; t += step) rule.Check(Snap.At(t, speedKmh));
            rule.FaultRaised -= faults.Add;
            return faults;
        }

        // Syllabus testing point: 55 km/h in a 50 zone for 3 s gives ONE fault, at any rate.
        [TestCase(0.01f)]      // physics step (100 Hz)
        [TestCase(1f / 30f)]   // 30 fps
        [TestCase(1f / 144f)]  // 144 fps
        public void Speeding_55_in_50_for_3s_gives_exactly_one_fault(float step)
        {
            var rule = new SpeedLimitRule(50f);
            float t = 0f;
            List<Fault> faults = Drive(rule, 55f, 3f, step, ref t);

            Assert.AreEqual(1, faults.Count);
            Assert.AreEqual(Severity.Minor, faults[0].Severity);
            Assert.AreEqual(SpeedLimitRule.RuleName, faults[0].Rule);
        }

        [Test]
        public void At_the_limit_is_not_a_fault()
        {
            var rule = new SpeedLimitRule(50f);
            float t = 0f;
            Assert.AreEqual(0, Drive(rule, 50f, 5f, 0.01f, ref t).Count);
        }

        [Test]
        public void Short_spike_under_grace_time_is_not_a_fault()
        {
            var rule = new SpeedLimitRule(50f, graceSeconds: 1f);
            float t = 0f;
            Assert.AreEqual(0, Drive(rule, 56f, 0.5f, 0.01f, ref t).Count);
        }

        [Test]
        public void Two_separate_episodes_give_two_faults()
        {
            var rule = new SpeedLimitRule(50f);
            float t = 0f;
            int count = Drive(rule, 56f, 2f, 0.01f, ref t).Count;
            count += Drive(rule, 45f, 1f, 0.01f, ref t).Count;
            count += Drive(rule, 56f, 2f, 0.01f, ref t).Count;
            Assert.AreEqual(2, count);
        }

        [Test]
        public void Way_over_the_limit_is_serious()
        {
            var rule = new SpeedLimitRule(30f);
            float t = 0f;
            List<Fault> faults = Drive(rule, 60f, 3f, 0.01f, ref t);
            Assert.AreEqual(1, faults.Count);
            Assert.AreEqual(Severity.Serious, faults[0].Severity);
        }

        [Test]
        public void Zone_tracker_uses_latest_zone_and_keeps_last_limit_between_zones()
        {
            var zones = new SpeedZoneTracker(50f);
            Assert.AreEqual(50f, zones.CurrentLimitKmh);
            object a = new object(), b = new object();
            zones.Enter(a, 30f);
            zones.Enter(b, 60f);
            Assert.AreEqual(60f, zones.CurrentLimitKmh);
            zones.Exit(b);
            Assert.AreEqual(30f, zones.CurrentLimitKmh);
            zones.Exit(a);
            Assert.AreEqual(30f, zones.CurrentLimitKmh); // limit holds until the next sign
        }
    }
}
