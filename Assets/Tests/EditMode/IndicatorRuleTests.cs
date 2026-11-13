using System.Collections.Generic;
using DrivingPermit.Rules;
using NUnit.Framework;

namespace DrivingPermit.Tests
{
    public class IndicatorRuleTests
    {
        IndicatorRule rule;
        List<Fault> faults;
        float t;

        [SetUp]
        public void SetUp()
        {
            rule = new IndicatorRule(turnAngleDeg: 45f, turnStartDeg: 15f, leftOnGraceSeconds: 3f);
            faults = new List<Fault>();
            rule.FaultRaised += faults.Add;
            t = 0f;
        }

        /// <summary>Drive through a junction zone, turning by totalDeg, with the given indicator.</summary>
        void Junction(float totalDeg, TurnSignal during, ZoneKind kind = ZoneKind.Junction)
        {
            rule.ZoneEntered(kind, Snap.At(t, 20f, 0f, during));
            const int steps = 300;
            for (int i = 1; i <= steps; i++)
            {
                t += 0.01f;
                rule.Check(Snap.At(t, 20f, totalDeg * i / steps, during));
            }
            rule.ZoneExited(Snap.At(t, 20f, totalDeg, during));
        }

        void DriveOn(float seconds, TurnSignal indicator, float heading)
        {
            for (float end = t + seconds; t < end; t += 0.01f) rule.Check(Snap.At(t, 30f, heading, indicator));
        }

        [Test]
        public void Right_turn_with_right_indicator_then_off_is_fine()
        {
            Junction(90f, TurnSignal.Right);
            DriveOn(1f, TurnSignal.Right, 90f);
            DriveOn(5f, TurnSignal.Off, 90f);
            Assert.AreEqual(0, faults.Count);
        }

        // Syllabus: turning without an indicator is a fault...
        [Test]
        public void Left_turn_without_indicator_is_a_fault()
        {
            Junction(-90f, TurnSignal.Off);
            DriveOn(5f, TurnSignal.Off, -90f);
            Assert.AreEqual(1, faults.Count);
            StringAssert.Contains("without indicating", faults[0].Description);
        }

        // ...and so is an indicator left on after the turn.
        [Test]
        public void Indicator_left_on_after_the_turn_is_a_fault()
        {
            Junction(90f, TurnSignal.Right);
            DriveOn(5f, TurnSignal.Right, 90f);
            Assert.AreEqual(1, faults.Count);
            StringAssert.Contains("left on", faults[0].Description);
        }

        [Test]
        public void Wrong_indicator_is_a_fault()
        {
            Junction(90f, TurnSignal.Left);
            DriveOn(5f, TurnSignal.Off, 90f);
            Assert.AreEqual(1, faults.Count);
            StringAssert.Contains("wrong", faults[0].Description);
        }

        [Test]
        public void Going_straight_without_indicator_is_fine()
        {
            Junction(5f, TurnSignal.Off);
            DriveOn(5f, TurnSignal.Off, 5f);
            Assert.AreEqual(0, faults.Count);
        }

        [Test]
        public void Leaving_roundabout_without_right_indicator_is_a_fault()
        {
            Junction(90f, TurnSignal.Off, ZoneKind.Roundabout);
            Assert.AreEqual(1, faults.Count);
        }
    }
}
