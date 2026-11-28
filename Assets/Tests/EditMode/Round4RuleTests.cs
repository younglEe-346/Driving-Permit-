using System.Collections.Generic;
using DrivingPermit.Rules;
using NUnit.Framework;
using UnityEngine;

namespace DrivingPermit.Tests
{
    public class Round4RuleTests
    {
        static List<Fault> Watch(RuleBase rule)
        {
            var faults = new List<Fault>();
            rule.FaultRaised += faults.Add;
            return faults;
        }

        static DrivingSnapshot At(float t, float kmh, Vector3 pos, TurnSignal ind = TurnSignal.Off)
            => new DrivingSnapshot(t, pos, 0f, kmh, kmh, kmh < 0.5f, ind);

        // ---------------------------------------------------------------- start check

        [Test]
        public void Start_check_done_right_is_no_fault()
        {
            var looks = new LookHistory();
            var rule = new StartCheckRule(looks) { Belt = true };
            var faults = Watch(rule);
            for (int i = 0; i < 30; i++) { looks.Track(i == 10 ? -70f : 0f, i * 0.1f); rule.Check(Snap.At(i * 0.1f, 0f, 0f, TurnSignal.Left)); }
            for (int i = 30; i < 80; i++) rule.Check(Snap.At(i * 0.1f, 20f));
            Assert.IsTrue(rule.Judged);
            Assert.AreEqual(0, faults.Count);
        }

        [Test]
        public void Start_check_missing_everything_is_one_minor_listing_all()
        {
            var rule = new StartCheckRule(new LookHistory());
            var faults = Watch(rule);
            for (int i = 0; i < 200; i++) rule.Check(Snap.At(i * 0.1f, i < 10 ? 0f : 30f));
            Assert.AreEqual(1, faults.Count, "one fault, not one per item, and the belt is not counted twice");
            Assert.AreEqual(Severity.Minor, faults[0].Severity);
            StringAssert.Contains("seatbelt", faults[0].Description);
            StringAssert.Contains("indicator", faults[0].Description);
            StringAssert.Contains("shoulder", faults[0].Description);
        }

        [Test]
        public void Taking_the_belt_off_later_is_one_more_minor()
        {
            var looks = new LookHistory();
            looks.Track(-80f, 0f);
            var rule = new StartCheckRule(looks) { Belt = true };
            var faults = Watch(rule);
            rule.Check(Snap.At(0.5f, 0f, 0f, TurnSignal.Left));
            rule.Check(Snap.At(1f, 10f));
            Assert.AreEqual(0, faults.Count);
            rule.Belt = false;
            for (int i = 0; i < 50; i++) rule.Check(Snap.At(2f + i * 0.1f, 40f));
            Assert.AreEqual(1, faults.Count);
            StringAssert.Contains("seatbelt", faults[0].Description);
        }

        // ---------------------------------------------------------------- shoulder check

        [Test]
        public void Shoulder_check_first_miss_is_a_reminder_then_minor_capped()
        {
            var looks = new LookHistory();
            var rule = new ShoulderCheckRule(looks);
            var faults = Watch(rule);
            int reminders = 0;
            rule.Reminder += _ => reminders++;
            float t = 0f;
            for (int turn = 0; turn < 5; turn++)
            {
                rule.TurnStarted(TurnSignal.Left, Snap.At(t, 25f));
                for (int i = 0; i < 30; i++) { t += 0.1f; rule.Check(Snap.At(t, 25f)); }
                t += 20f;
            }
            Assert.AreEqual(1, reminders, "first miss: a reminder only");
            Assert.AreEqual(ShoulderCheckRule.MaxFaults, faults.Count, "then Minor, capped");
            Assert.AreEqual(Severity.Minor, faults[0].Severity);
        }

        [Test]
        public void Looking_before_or_just_after_the_turn_counts()
        {
            var looks = new LookHistory();
            var rule = new ShoulderCheckRule(looks);
            var faults = Watch(rule);
            int reminders = 0;
            rule.Reminder += _ => reminders++;
            looks.Track(70f, 4f);                                         // right look at t=4
            rule.TurnStarted(TurnSignal.Right, Snap.At(8f, 20f));        // 4 s later: fine
            rule.TurnStarted(TurnSignal.Left, Snap.At(30f, 20f));        // no look yet...
            looks.Track(-65f, 30.6f);                                     // ...but just after: fine
            for (int i = 0; i < 30; i++) rule.Check(Snap.At(30.1f + i * 0.1f, 20f));
            Assert.AreEqual(0, reminders);
            Assert.AreEqual(0, faults.Count);
        }

        [Test]
        public void Looking_the_wrong_way_does_not_count()
        {
            var looks = new LookHistory();
            looks.Track(80f, 1f);                                         // looked right
            Assert.IsFalse(looks.LookedWithin(TurnSignal.Left, 2f, 7f));
            Assert.IsTrue(looks.LookedWithin(TurnSignal.Right, 2f, 7f));
            looks.Track(-30f, 1.5f);                                      // a small glance is not a shoulder check
            Assert.IsFalse(looks.LookedWithin(TurnSignal.Left, 2f, 7f));
        }

        // ---------------------------------------------------------------- headlights

        [Test]
        public void Headlights_off_after_dark_is_one_minor_after_the_grace()
        {
            var rule = new HeadlightRule();
            var faults = Watch(rule);
            for (int i = 0; i < 100; i++) rule.Track(true, false, 0.1f, Snap.At(i * 0.1f, 40f));     // 10 s
            Assert.AreEqual(0, faults.Count, "dusk grace");
            for (int i = 0; i < 300; i++) rule.Track(true, false, 0.1f, Snap.At(10f + i * 0.1f, 40f));
            Assert.AreEqual(1, faults.Count, "once per night");
            for (int i = 0; i < 10; i++) rule.Track(false, false, 0.1f, Snap.At(50f + i * 0.1f, 40f));  // day again
            for (int i = 0; i < 300; i++) rule.Track(true, false, 0.1f, Snap.At(60f + i * 0.1f, 40f));
            Assert.AreEqual(2, faults.Count, "a new night");
        }

        [Test]
        public void Headlights_on_or_parked_is_fine()
        {
            var rule = new HeadlightRule();
            var faults = Watch(rule);
            for (int i = 0; i < 400; i++) rule.Track(true, true, 0.1f, Snap.At(i * 0.1f, 40f));
            for (int i = 0; i < 400; i++) rule.Track(true, false, 0.1f, Snap.At(40f + i * 0.1f, 0f));
            Assert.AreEqual(0, faults.Count);
        }

        // ---------------------------------------------------------------- breakdown

        [Test]
        public void Breakdown_stop_and_hazards_is_fine()
        {
            var rule = new BreakdownRule();
            var faults = Watch(rule);
            rule.Start();
            for (int i = 0; i < 50; i++) rule.Track(i > 20, 0.1f, Snap.At(i * 0.1f, 40f - i));   // slows down, hazards on
            for (int i = 0; i < 200; i++) rule.Track(true, 0.1f, Snap.At(5f + i * 0.1f, 0f));
            Assert.IsTrue(rule.Handled);
            Assert.AreEqual(0, faults.Count);
        }

        [Test]
        public void Breakdown_without_hazards_or_without_stopping_is_one_minor()
        {
            var noHazards = new BreakdownRule();
            var f1 = Watch(noHazards);
            noHazards.Start();
            for (int i = 0; i < 300; i++) noHazards.Track(false, 0.1f, Snap.At(i * 0.1f, 0f));
            Assert.AreEqual(1, f1.Count);
            StringAssert.Contains("hazard", f1[0].Description);

            var noStop = new BreakdownRule();
            var f2 = Watch(noStop);
            noStop.Start();
            for (int i = 0; i < 600; i++) noStop.Track(true, 0.1f, Snap.At(i * 0.1f, 50f));
            Assert.AreEqual(1, f2.Count);
            StringAssert.Contains("flat tyre", f2[0].Description);
        }

        // ---------------------------------------------------------------- hill start

        [Test]
        public void Hill_start_small_roll_is_fine_bigger_is_minor_huge_is_serious()
        {
            Assert.AreEqual(0, HillRun(0.3f).Count);
            var minor = HillRun(1.2f);
            Assert.AreEqual(1, minor.Count);
            Assert.AreEqual(Severity.Minor, minor[0].Severity);
            var serious = HillRun(3.5f);
            Assert.AreEqual(1, serious.Count);
            Assert.AreEqual(Severity.Serious, serious[0].Severity);
        }

        static List<Fault> HillRun(float rollBack)
        {
            var rule = new HillStartRule();
            var faults = Watch(rule);
            Vector3 up = Vector3.forward;
            float t = 0f;
            rule.Track(true, up, At(t, 0f, Vector3.zero));                                         // stopped on the hill
            for (int i = 1; i <= 10; i++) rule.Track(true, up, At(t += 0.1f, 2f, -up * rollBack * i / 10f));
            for (int i = 1; i <= 40; i++) rule.Track(true, up, At(t += 0.1f, 5f, -up * rollBack + up * (rollBack + 4f) * i / 40f));
            Assert.IsFalse(rule.Tracking, "finished once clear of the stop point");
            return faults;
        }

        // ---------------------------------------------------------------- gearbox

        [Test]
        public void Gearbox_needs_the_clutch_to_change_gear()
        {
            var g = new ManualGearbox(150f, 0.33f);
            Assert.IsFalse(g.Shift(+1, 0f));
            Assert.AreEqual(ManualGearbox.Neutral, g.Gear);
            Assert.IsTrue(g.Shift(+1, 1f));
            Assert.AreEqual(1, g.Gear);
            Assert.IsTrue(g.Shift(-2, 1f));
            Assert.AreEqual(ManualGearbox.Reverse, g.Gear);
        }

        [Test]
        public void Dropping_the_clutch_at_a_standstill_stalls_and_the_clutch_restarts()
        {
            var g = new ManualGearbox(150f, 0.33f);
            g.Shift(+1, 1f);
            int stalls = 0;
            g.Stalled += () => stalls++;
            for (int i = 0; i < 50; i++) g.Step(0f, 0f, 0f, 0.02f);       // clutch up at once, car held still
            Assert.IsFalse(g.Running);
            Assert.AreEqual(1, stalls);
            Assert.AreEqual(0f, g.WheelTorque);
            for (int i = 0; i < 60; i++) g.Step(0f, 0f, 1f, 0.02f);       // clutch down 1.2 s
            Assert.IsTrue(g.Running);
        }

        [Test]
        public void Gentle_clutch_with_some_throttle_pulls_away_in_first()
        {
            var g = new ManualGearbox(150f, 0.33f);
            g.Shift(+1, 1f);
            float speed = 0f, mass = 1300f, r = 0.33f;
            for (int i = 0; i < 400; i++)                                 // 8 s
            {
                float clutch = Mathf.Clamp01(1f - i / 120f);               // up over 2.4 s
                g.Step(speed, 0.35f, clutch, 0.02f);
                speed += g.WheelTorque / r / mass * 0.02f;
            }
            Assert.IsTrue(g.Running, "no stall");
            Assert.Greater(speed * 3.6f, 10f, "moving");
            Assert.Less(g.Rpm, ManualGearbox.RedlineRpm + 1f);
        }

        [Test]
        public void Neutral_free_revs_and_sends_nothing_to_the_wheels()
        {
            var g = new ManualGearbox(150f, 0.33f);
            for (int i = 0; i < 100; i++) g.Step(0f, 1f, 0f, 0.02f);
            Assert.Greater(g.Rpm, 5000f);
            Assert.AreEqual(0f, g.WheelTorque);
        }

        // ---------------------------------------------------------------- badges

        [Test]
        public void Badges_are_earned_once()
        {
            var owned = new HashSet<string>();
            var s = new BadgeStats { Exams = 1, Passes = 1, PassedNow = true, CleanNow = true, CleanPasses = 1, RainNow = true };
            var first = Badges.NewlyEarned(s, owned);
            var ids = first.ConvertAll(b => b.Id);
            CollectionAssert.Contains(ids, "first_pass");
            CollectionAssert.Contains(ids, "clean");
            CollectionAssert.Contains(ids, "rain");
            CollectionAssert.DoesNotContain(ids, "night");
            foreach (var b in first) owned.Add(b.Id);
            Assert.AreEqual(0, Badges.NewlyEarned(s, owned).Count, "no badge twice");
        }

        [Test]
        public void Badge_ids_are_unique()
        {
            var seen = new HashSet<string>();
            foreach (var b in Badges.All) Assert.IsTrue(seen.Add(b.Id), b.Id);
        }
    }
}
