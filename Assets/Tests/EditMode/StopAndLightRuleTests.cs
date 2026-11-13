using System.Collections.Generic;
using DrivingPermit.Rules;
using NUnit.Framework;

namespace DrivingPermit.Tests
{
    public class StopSignRuleTests
    {
        readonly object line = new object();

        List<Fault> Approach(float minSpeedKmh)
        {
            var rule = new StopSignRule();
            var faults = new List<Fault>();
            rule.FaultRaised += faults.Add;

            rule.ApproachEntered(line);
            float t = 0f;
            for (float v = 30f; v >= minSpeedKmh; v -= 1f, t += 0.1f) rule.Check(Snap.At(t, v));
            rule.Check(Snap.At(t, minSpeedKmh));
            rule.LineCrossed(line, Snap.At(t + 0.1f, minSpeedKmh));
            return faults;
        }

        // Syllabus: rolling through at 3 km/h is a fault; a full stop before the line is not.
        [Test]
        public void Rolling_through_at_3_kmh_is_a_serious_fault()
        {
            List<Fault> faults = Approach(3f);
            Assert.AreEqual(1, faults.Count);
            Assert.AreEqual(Severity.Serious, faults[0].Severity);
        }

        [Test]
        public void Full_stop_before_the_line_is_not_a_fault()
        {
            Assert.AreEqual(0, Approach(0f).Count);
        }

        [Test]
        public void Crossing_the_line_from_the_other_side_is_ignored()
        {
            var rule = new StopSignRule();
            var faults = new List<Fault>();
            rule.FaultRaised += faults.Add;
            rule.LineCrossed(line, Snap.At(1f, 40f));
            Assert.AreEqual(0, faults.Count);
        }
    }

    public class RedLightRuleTests
    {
        static List<Fault> Cross(LightColor color, float secondsInColor)
        {
            var rule = new RedLightRule(2.5f);
            var faults = new List<Fault>();
            rule.FaultRaised += faults.Add;
            rule.LineCrossed(color, secondsInColor, Snap.At(10f, 40f));
            return faults;
        }

        [Test] public void Green_is_fine() => Assert.AreEqual(0, Cross(LightColor.Green, 3f).Count);

        // Syllabus: entering on amber close to the line is allowed.
        [Test] public void Fresh_amber_is_allowed() => Assert.AreEqual(0, Cross(LightColor.Amber, 0.8f).Count);

        [Test]
        public void Late_amber_is_minor()
        {
            List<Fault> f = Cross(LightColor.Amber, 2.9f);
            Assert.AreEqual(1, f.Count);
            Assert.AreEqual(Severity.Minor, f[0].Severity);
        }

        // Syllabus: entering on red is a serious fault.
        [Test]
        public void Red_is_serious()
        {
            List<Fault> f = Cross(LightColor.Red, 0.1f);
            Assert.AreEqual(1, f.Count);
            Assert.AreEqual(Severity.Serious, f[0].Severity);
        }
    }

    public class TrafficLightCycleTests
    {
        [Test]
        public void Cycles_green_amber_red_green()
        {
            var cycle = new TrafficLightCycle(10f, 3f, 13f);
            var seen = new List<LightColor> { cycle.Color };
            cycle.ColorChanged += seen.Add;
            for (int i = 0; i < 2700; i++) cycle.Advance(0.01f); // 27 s
            CollectionAssert.AreEqual(new[] { LightColor.Green, LightColor.Amber, LightColor.Red, LightColor.Green }, seen);
        }

        [Test]
        public void Colour_depends_on_time_not_on_frame_rate()
        {
            var slow = new TrafficLightCycle(10f, 3f, 13f);
            var fast = new TrafficLightCycle(10f, 3f, 13f);
            for (int i = 0; i < 30 * 12; i++) slow.Advance(1f / 30f);
            for (int i = 0; i < 144 * 12; i++) fast.Advance(1f / 144f);
            Assert.AreEqual(LightColor.Amber, slow.Color);
            Assert.AreEqual(slow.Color, fast.Color);
            Assert.AreEqual(slow.TimeInColor, fast.TimeInColor, 0.05f);
        }

        [Test]
        public void Start_offset_shifts_the_phase()
        {
            var cycle = new TrafficLightCycle(10f, 3f, 13f, startOffsetSeconds: 13f);
            Assert.AreEqual(LightColor.Red, cycle.Color);
        }
    }
}
