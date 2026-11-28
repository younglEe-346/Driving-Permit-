using System.Collections.Generic;
using DrivingPermit.Rules;
using NUnit.Framework;
using UnityEngine;

namespace DrivingPermit.Tests
{
    public class ExaminerTests
    {
        static Fault F(Severity s, float t = 1f) => new Fault("Test", s, t, new Vector3(1f, 0f, 2f), "test fault");

        [Test]
        public void One_serious_fault_fails()
        {
            var ex = new Examiner(new ExamPolicy(5));
            ex.Record(F(Severity.Serious));
            Assert.IsFalse(ex.Decide().Passed);
        }

        [Test]
        public void Four_minor_faults_pass_five_fail()
        {
            var ex = new Examiner(new ExamPolicy(5));
            for (int i = 0; i < 4; i++) ex.Record(F(Severity.Minor));
            Assert.IsTrue(ex.Decide().Passed);
            ex.Record(F(Severity.Minor));
            Assert.IsFalse(ex.Decide().Passed);
        }

        [Test]
        public void Examiner_collects_faults_from_rules_through_events()
        {
            var ex = new Examiner(new ExamPolicy());
            var rule = new RedLightRule();
            ex.Listen(rule);
            rule.LineCrossed(LightColor.Red, 1f, Snap.At(12.5f, 40f));
            rule.Track(LightColor.Red, 3f, 40f, Snap.At(12.5f, 40f));   // nose well past the line: through on red

            Assert.AreEqual(1, ex.Faults.Count);
            Assert.AreEqual(RedLightRule.RuleName, ex.Faults[0].Rule);
            Assert.AreEqual(12.5f, ex.Faults[0].Time);
        }

        [Test]
        public void Faults_after_finish_are_ignored()
        {
            var ex = new Examiner(new ExamPolicy());
            var rule = new RedLightRule();
            ex.Listen(rule);
            ExamReport report = ex.Finish(60f);
            rule.LineCrossed(LightColor.Red, 1f, Snap.At(70f, 40f));
            rule.Track(LightColor.Red, 3f, 40f, Snap.At(70f, 40f));
            Assert.AreEqual(0, report.Faults.Count);
            Assert.IsTrue(report.Decision.Passed);
        }

        // Syllabus: the report lists every fault with its time and place.
        [Test]
        public void Report_lists_every_fault_with_time_and_place()
        {
            var ex = new Examiner(new ExamPolicy());
            ex.Record(F(Severity.Minor, 5f));
            ex.Record(F(Severity.Serious, 65.5f));
            string text = ReportFormatter.Format(ex.Finish(90f));

            StringAssert.Contains("FAIL", text);
            StringAssert.Contains("00:05.0", text);
            StringAssert.Contains("01:05.5", text);
            StringAssert.Contains("(x 1, z 2)", text);
        }

        [Test]
        public void Collision_rule_gives_one_fault_per_crash()
        {
            var rule = new CollisionRule(8f, 2f);
            var faults = new List<Fault>();
            rule.FaultRaised += faults.Add;
            object wall = new object();
            rule.Collided(wall, "Wall", 20f, false, Snap.At(1.00f, 20f));
            rule.Collided(wall, "Wall", 15f, false, Snap.At(1.05f, 10f));
            rule.Collided(wall, "Wall", 5f, false, Snap.At(1.10f, 5f));
            Assert.AreEqual(1, faults.Count);
            Assert.AreEqual(Severity.Serious, faults[0].Severity);
        }

        [Test]
        public void Light_touch_is_minor_pedestrian_is_always_serious()
        {
            var rule = new CollisionRule(8f, 2f);
            var faults = new List<Fault>();
            rule.FaultRaised += faults.Add;
            rule.Collided(new object(), "Cone", 3f, false, Snap.At(1f, 3f));
            rule.Collided(new object(), "Pedestrian", 3f, true, Snap.At(2f, 3f));
            Assert.AreEqual(Severity.Minor, faults[0].Severity);
            Assert.AreEqual(Severity.Serious, faults[1].Severity);
        }

        [Test]
        public void Pedestrian_walking_into_a_stopped_car_is_not_a_fault()
        {
            var rule = new CollisionRule(8f, 2f);
            var faults = new List<Fault>();
            rule.FaultRaised += faults.Add;
            rule.Collided(new object(), "Civilian", 0.2f, true, Snap.At(1f, 0.2f));
            Assert.AreEqual(0, faults.Count);
        }

        [Test]
        public void Being_hit_by_another_car_is_not_a_fault()
        {
            var rule = new CollisionRule(8f, 2f);
            var faults = new List<Fault>();
            rule.FaultRaised += faults.Add;
            rule.Collided(new object(), "AI car", 15f, false, Snap.At(1f, 0.2f));                  // standing still
            rule.Collided(new object(), "AI car", 12f, false, Snap.At(5f, 20f), otherAtFault: true); // it drove into us
            Assert.AreEqual(0, faults.Count);
            rule.Collided(new object(), "AI car", 12f, false, Snap.At(9f, 20f));                   // we drove into it
            Assert.AreEqual(1, faults.Count);
            Assert.AreEqual(Severity.Serious, faults[0].Severity);
        }
    }
}
