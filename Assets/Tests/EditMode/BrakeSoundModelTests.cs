using System.Collections.Generic;
using DrivingPermit.Rules;
using NUnit.Framework;

namespace DrivingPermit.Tests
{
    public class BrakeSoundModelTests
    {
        const float Dt = 0.02f;

        static BrakeSoundModel.Settings Always(bool air = false) =>
            new BrakeSoundModel.Settings(15f, 9f, 4f, 0.6f, 1f, air);

        /// <summary>Brakes from <paramref name="fromKmh"/> to a stop at a steady deceleration; returns the squeal per step.</summary>
        static List<(float speed, float squeal)> Stop(BrakeSoundModel m, float fromKmh, float effort, float kmhPerSecond = 15f)
        {
            var trace = new List<(float, float)>();
            for (float v = fromKmh; v > 0f; v -= kmhPerSecond * Dt)
            {
                m.Step(v, effort, false, false, Dt);
                trace.Add((v, m.Squeal));
            }
            m.Step(0f, 0f, false, false, Dt);     // stopped (the pedal now means reverse)
            trace.Add((0f, m.Squeal));
            return trace;
        }

        [Test]
        public void Squeal_sings_only_in_the_last_metres_of_a_stop()
        {
            var m = new BrakeSoundModel(Always());
            var trace = Stop(m, 50f, 0.5f);
            foreach (var (speed, squeal) in trace)
            {
                if (speed > 9f || speed < 0.6f) Assert.AreEqual(0f, squeal, $"silent at {speed:0.0} km/h");
            }
            float peak = 0f, peakAt = 0f;
            foreach (var (speed, squeal) in trace) if (squeal > peak) { peak = squeal; peakAt = speed; }
            Assert.Greater(peak, 0.55f, "a squealing stop is clearly audible");
            Assert.That(peakAt, Is.InRange(3f, 5f), "loudest around 4 km/h");
            Assert.AreEqual(0f, trace[trace.Count - 1].squeal, "quiet once stopped");
        }

        [Test]
        public void Creeping_stops_and_panic_stops_squeal_less_or_not_at_all()
        {
            // brakes applied only at walking pace: never armed
            var slow = new BrakeSoundModel(Always());
            foreach (var (_, s) in Stop(slow, 8f, 0.5f)) Assert.AreEqual(0f, s);

            // full pedal: a fifth quieter than a moderate stop
            float Peak(float effort)
            {
                float p = 0f;
                foreach (var (_, s) in Stop(new BrakeSoundModel(Always(), seed: 7), 50f, effort)) p = System.Math.Max(p, s);
                return p;
            }
            Assert.AreEqual(0.8f * Peak(0.5f), Peak(1f), 1e-4f);
        }

        [Test]
        public void Not_every_stop_squeals_and_the_rate_follows_the_chance()
        {
            var m = new BrakeSoundModel(new BrakeSoundModel.Settings(15f, 9f, 4f, 0.6f, 0.45f, false), seed: 3);
            int squealing = 0;
            for (int i = 0; i < 400; i++)
            {
                float peak = 0f;
                foreach (var (_, s) in Stop(m, 40f, 0.5f)) peak = System.Math.Max(peak, s);
                if (peak > 0f) squealing++;
            }
            Assert.That(squealing / 400f, Is.InRange(0.37f, 0.53f));
        }

        [Test]
        public void Abs_sound_bridges_the_gaps_between_pulses_and_stops_with_the_brake()
        {
            var m = new BrakeSoundModel(Always());
            // ABS active one step in four (a pulse every 80 ms)
            for (int i = 0; i < 40; i++)
            {
                m.Step(60f - i, 1f, false, i % 4 == 0, Dt);
                Assert.AreEqual(1f, m.Abs, $"step {i}: continuous while ABS works");
                Assert.AreEqual(0f, m.Squeal, "no squeal while ABS works");
            }
            m.Step(20f, 0f, false, false, Dt);
            Assert.AreEqual(0f, m.Abs, "brake released: ABS sound stops at once");
        }

        [Test]
        public void Air_brakes_hiss_when_the_pedal_comes_up_louder_after_a_harder_stop()
        {
            var truck = new BrakeSoundModel(Always(air: true));
            BrakeSoundModel.Events Release(float effort, float seconds)
            {
                for (float t = 0f; t < seconds; t += Dt) Assert.AreEqual(BrakeSoundModel.Events.None, truck.Step(30f, effort, false, false, Dt));
                return truck.Step(30f, 0f, false, false, Dt);
            }
            Assert.AreEqual(BrakeSoundModel.Events.None, Release(0.6f, 0.1f), "a tap does not exhaust audibly");
            Assert.AreEqual(BrakeSoundModel.Events.AirRelease, Release(0.3f, 1f));
            float soft = truck.ReleaseStrength;
            Assert.AreEqual(BrakeSoundModel.Events.AirRelease, Release(1f, 1f));
            Assert.Greater(truck.ReleaseStrength, soft);
            Assert.AreEqual(BrakeSoundModel.Events.None, truck.Step(30f, 0f, false, false, Dt), "only once per release");

            var car = new BrakeSoundModel(Always(air: false));
            for (int i = 0; i < 50; i++) car.Step(30f, 1f, false, false, Dt);
            Assert.AreEqual(BrakeSoundModel.Events.None, car.Step(30f, 0f, false, false, Dt), "hydraulic brakes do not hiss");
        }

        [Test]
        public void Parking_brake_sounds_only_when_stopped()
        {
            var m = new BrakeSoundModel(Always(air: true));
            Assert.AreEqual(BrakeSoundModel.Events.None, m.Step(40f, 0f, true, false, Dt), "handbrake turn: no parking sound");
            Assert.AreEqual(BrakeSoundModel.Events.None, m.Step(40f, 0f, false, false, Dt));
            Assert.AreEqual(BrakeSoundModel.Events.ParkSet, m.Step(0.2f, 0f, true, false, Dt));
            Assert.AreEqual(BrakeSoundModel.Events.None, m.Step(0.2f, 0f, true, false, Dt), "held: once");
            Assert.AreEqual(BrakeSoundModel.Events.ParkRelease, m.Step(0.2f, 0f, false, false, Dt));
        }

        [Test]
        public void Settings_reject_a_squeal_window_upside_down()
        {
            Assert.Throws<System.ArgumentException>(() => new BrakeSoundModel.Settings(15f, 3f, 4f, 0.6f, 1f, false));
        }
    }
}
