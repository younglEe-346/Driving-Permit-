using System;
using DrivingPermit.Rules;
using NUnit.Framework;

namespace DrivingPermit.Tests
{
    /// <summary>The pretend gearbox behind the engine sound.</summary>
    public class EngineSoundModelTests
    {
        static readonly float[] Gears = { 18f, 35f, 55f, 80f, 120f, 200f };
        static EngineSoundModel Model() => new EngineSoundModel(850f, 3400f, 1700f, 900f, Gears);

        [Test]
        public void Stopped_without_throttle_is_idle()
        {
            Assert.AreEqual(850f, Model().Rpm(0f, 0f), 0.01f);
        }

        [Test]
        public void Throttle_at_standstill_revs_up_for_pulling_away()
        {
            Assert.AreEqual(850f + 900f, Model().Rpm(0f, 1f), 0.01f);
        }

        [Test]
        public void Rpm_rises_inside_a_gear_and_drops_after_changing_up()
        {
            EngineSoundModel m = Model();
            float topOfSecond = m.Rpm(34.9f, 0f);
            float startOfThird = m.Rpm(35.1f, 0f);
            Assert.AreEqual(2, m.GearFor(34.9f));
            Assert.AreEqual(3, m.GearFor(35.1f));
            Assert.Greater(topOfSecond, 3300f);
            Assert.Less(startOfThird, 1800f);
        }

        [Test]
        public void Rpm_never_passes_the_shift_point_even_above_top_gear()
        {
            EngineSoundModel m = Model();
            for (float kmh = 0f; kmh <= 260f; kmh += 0.5f)
                Assert.LessOrEqual(m.Rpm(kmh, 1f), 3400f + 0.01f, $"at {kmh} km/h");
            Assert.AreEqual(6, m.GearFor(260f));
        }

        [Test]
        public void Reverse_uses_first_gear()
        {
            EngineSoundModel m = Model();
            Assert.AreEqual(1, m.GearFor(-10f));
            Assert.AreEqual(m.Rpm(10f, 0f), m.Rpm(-10f, 0f), 0.01f);
        }

        [Test]
        public void Gears_out_of_order_fail_loudly()
        {
            Assert.Throws<ArgumentException>(() => new EngineSoundModel(850f, 3400f, 1700f, 900f, new[] { 30f, 20f }));
        }
    }
}
