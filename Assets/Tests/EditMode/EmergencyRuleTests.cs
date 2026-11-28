using System.Collections.Generic;
using DrivingPermit.Rules;
using NUnit.Framework;

namespace DrivingPermit.Tests
{
    public class EmergencyRuleTests
    {
        static List<Fault> Watch(EmergencyRule rule)
        {
            var faults = new List<Fault>();
            rule.FaultRaised += faults.Add;
            return faults;
        }

        [Test]
        public void Staying_in_the_ambulances_way_is_one_minor_fault()
        {
            var rule = new EmergencyRule();
            var faults = Watch(rule);
            for (int i = 0; i < 100; i++) rule.Track(true, 40f, 0.1f, Snap.At(i * 0.1f, 40f));   // 10 s at 40 km/h
            Assert.AreEqual(1, faults.Count, "one fault, not one per frame");
            Assert.AreEqual(Severity.Minor, faults[0].Severity);
            Assert.AreEqual(EmergencyRule.RuleName, faults[0].Rule);
        }

        [Test]
        public void Slowing_down_for_it_is_fine()
        {
            var rule = new EmergencyRule();
            var faults = Watch(rule);
            for (int i = 0; i < 30; i++) rule.Track(true, 40f, 0.1f, Snap.At(i * 0.1f, 40f));   // 3 s to react
            for (int i = 0; i < 200; i++) rule.Track(true, 5f, 0.1f, Snap.At(3f + i * 0.1f, 5f)); // then crawl
            Assert.AreEqual(0, faults.Count);
            Assert.Less(rule.SecondsInTheWay, EmergencyRule.PatienceSeconds);
        }

        [Test]
        public void A_new_ambulance_is_a_new_chance()
        {
            var rule = new EmergencyRule();
            var faults = Watch(rule);
            for (int i = 0; i < 100; i++) rule.Track(true, 40f, 0.1f, Snap.At(i * 0.1f, 40f));
            for (int i = 0; i < 100; i++) rule.Track(true, 40f, 0.1f, Snap.At(10f + i * 0.1f, 40f));
            Assert.AreEqual(1, faults.Count, "same ambulance: once only");
            rule.NewVehicle();
            for (int i = 0; i < 100; i++) rule.Track(true, 40f, 0.1f, Snap.At(20f + i * 0.1f, 40f));
            Assert.AreEqual(2, faults.Count);
        }

        [Test]
        public void An_ambulance_far_away_does_not_count()
        {
            var rule = new EmergencyRule();
            var faults = Watch(rule);
            for (int i = 0; i < 300; i++) rule.Track(false, 50f, 0.1f, Snap.At(i * 0.1f, 50f));
            Assert.AreEqual(0, faults.Count);
        }
    }
}
