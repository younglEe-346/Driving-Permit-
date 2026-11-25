using DrivingPermit.Rules;
using NUnit.Framework;

namespace DrivingPermit.Tests
{
    public class BikeLeanTests
    {
        const float Dt = 0.02f;

        static BikeLean Run(float input, float kmh, float seconds, BikeLean m = null)
        {
            m ??= new BikeLean();
            for (float t = 0f; t < seconds; t += Dt) m.Step(input, kmh, Dt);
            return m;
        }

        [Test]
        public void Lean_comes_first_and_settles_on_the_target_without_overshoot()
        {
            var m = new BikeLean();
            float peak = 0f;
            for (float t = 0f; t < 2f; t += Dt)
            {
                m.Step(1f, 50f, Dt);
                peak = System.Math.Max(peak, m.Lean);
                Assert.LessOrEqual(m.LeanRate, 90f + 1e-3f, "roll rate limited");
            }
            Assert.AreEqual(42f, m.Lean, 0.5f, "full input at 50 km/h: full lean");
            Assert.LessOrEqual(peak, 42f + 0.5f, "no overshoot");
        }

        [Test]
        public void Rolling_into_a_lean_takes_a_moment()
        {
            var m = Run(1f, 50f, 0.1f);
            Assert.Less(m.Lean, 10f, "a bike has roll inertia: not leaned over after 0.1 s");
            Run(1f, 50f, 0.6f, m);
            Assert.Greater(m.Lean, 30f, "but well over after 0.7 s");
        }

        [Test]
        public void Turn_radius_matches_a_balanced_turn()
        {
            var m = new BikeLean(wheelbase: 1.42f);
            foreach (float kmh in new[] { 20f, 40f, 70f })
            {
                float lean = 30f;
                float v = kmh / 3.6f;
                float steer = m.SteerForLean(lean, kmh);
                // kinematic radius L / tan(delta) must equal v^2 / (g tan(lean))
                double radius = 1.42 / System.Math.Tan(steer * System.Math.PI / 180.0);
                double balanced = v * v / (9.81 * System.Math.Tan(lean * System.Math.PI / 180.0));
                Assert.AreEqual(balanced, radius, balanced * 0.01, $"{kmh} km/h");
            }
            Assert.Less(m.SteerForLean(40f, 70f), 3f, "at speed a big lean needs only a few degrees of bar");
        }

        [Test]
        public void Walking_pace_steers_directly_without_leaning()
        {
            var m = Run(1f, 4f, 1f);
            Assert.AreEqual(0f, m.Lean, 0.01f);
            Assert.AreEqual(30f, m.Steer, 0.01f, "full lock");
            Assert.AreEqual(m.Steer, m.BarAngle, 1e-4f, "no countersteer at walking pace");
        }

        [Test]
        public void Bars_push_the_other_way_to_start_a_lean()
        {
            var m = Run(0f, 50f, 0.5f);
            float minBar = 0f;
            for (int i = 0; i < 10; i++)
            {
                m.Step(1f, 50f, Dt);
                minBar = System.Math.Min(minBar, m.BarAngle);
            }
            Assert.Less(minBar, -1f, "countersteer: bars go left to lean right");
            Run(1f, 50f, 2f, m);
            Assert.Greater(m.BarAngle, 0f, "settled in the turn: bars point into it");
        }

        [Test]
        public void Stopping_brings_the_bike_upright()
        {
            var m = Run(1f, 40f, 2f);
            Assert.Greater(m.Lean, 25f);
            Run(1f, 0f, 2f, m);
            Assert.AreEqual(0f, m.Lean, 0.5f, "upright when stopped, whatever the input");
        }
    }
}
