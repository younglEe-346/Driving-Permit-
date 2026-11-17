using DrivingPermit.Rules;
using NUnit.Framework;

namespace DrivingPermit.Tests
{
    public class VehiclePhysicsTests
    {
        static SteeringLimit Car() => new SteeringLimit(10f, 80f, 32f, 6f);

        [Test]
        public void Full_lock_at_parking_speed()
        {
            Assert.AreEqual(32f, Car().MaxAngle(0f), 0.001f);
            Assert.AreEqual(32f, Car().MaxAngle(10f), 0.001f);
            Assert.AreEqual(32f, Car().MaxAngle(-8f), 0.001f, "reversing counts as speed too");
        }

        [Test]
        public void Very_little_lock_at_80_and_above()
        {
            Assert.AreEqual(6f, Car().MaxAngle(80f), 0.001f);
            Assert.AreEqual(6f, Car().MaxAngle(130f), 0.001f);
        }

        [Test]
        public void Lock_shrinks_smoothly_with_speed()
        {
            SteeringLimit s = Car();
            float previous = s.MaxAngle(10f);
            for (float kmh = 11f; kmh <= 80f; kmh += 1f)
            {
                float a = s.MaxAngle(kmh);
                Assert.LessOrEqual(a, previous, $"never grows ({kmh} km/h)");
                Assert.Less(previous - a, 1.2f, $"no jump ({kmh} km/h)");
                previous = a;
            }
            Assert.AreEqual(19f, s.MaxAngle(45f), 0.01f, "half way in speed = half way in angle");
        }

        [Test]
        public void Abs_keeps_full_brake_while_the_tyre_grips()
        {
            var abs = new AbsChannel(0.3f, 0.06f, 0.3f, 6f);
            for (int i = 0; i < 50; i++) Assert.AreEqual(2400f, abs.Torque(2400f, 0.1f, 60f, 0.02f));
            Assert.AreEqual(0, abs.Pulses);
            Assert.IsFalse(abs.Active);
        }

        [Test]
        public void Abs_releases_a_locking_wheel_then_brakes_again()
        {
            var abs = new AbsChannel(0.3f, 0.06f, 0.3f, 6f);
            Assert.AreEqual(720f, abs.Torque(2400f, 0.8f, 60f, 0.02f), 0.01f, "release to 30 %");
            Assert.IsTrue(abs.Active);
            Assert.AreEqual(720f, abs.Torque(2400f, 0.1f, 60f, 0.02f), 0.01f, "still releasing");
            Assert.AreEqual(720f, abs.Torque(2400f, 0.1f, 60f, 0.02f), 0.01f, "60 ms = 3 steps");
            Assert.AreEqual(2400f, abs.Torque(2400f, 0.1f, 60f, 0.02f), 0.01f, "grip back: full brake");
            Assert.AreEqual(1, abs.Pulses);
        }

        [Test]
        public void Abs_slip_sign_does_not_matter()
        {
            var abs = new AbsChannel(0.3f, 0.06f, 0.3f, 6f);
            Assert.Less(abs.Torque(2400f, -0.9f, 60f, 0.02f), 2400f);
        }

        [Test]
        public void Abs_is_off_at_walking_speed_so_the_car_can_stop()
        {
            var abs = new AbsChannel(0.3f, 0.06f, 0.3f, 6f);
            Assert.AreEqual(2400f, abs.Torque(2400f, 1f, 4f, 0.02f));
            Assert.AreEqual(0, abs.Pulses);
        }

        [Test]
        public void Abs_stops_pulsing_when_the_pedal_is_released()
        {
            var abs = new AbsChannel(0.3f, 0.06f, 0.3f, 6f);
            abs.Torque(2400f, 1f, 60f, 0.02f);
            Assert.AreEqual(0f, abs.Torque(0f, 1f, 60f, 0.02f));
            Assert.IsFalse(abs.Active);
        }

        [Test]
        public void Anti_roll_bar_lifts_the_compressed_side_and_pulls_the_other()
        {
            // Right turn: the left (outer) wheel compresses (travel 0.2), the right extends (0.8).
            (float left, float right) = AntiRoll.Forces(0.2f, 0.8f, 6500f);
            Assert.Greater(left, 0f, "outer side pushed up");
            Assert.Less(right, 0f, "inner side pulled down");
            Assert.AreEqual(3900f, left, 0.5f);
            Assert.AreEqual(-left, right, 0.001f, "equal and opposite");
        }

        [Test]
        public void Anti_roll_bar_does_nothing_when_level()
        {
            (float left, float right) = AntiRoll.Forces(0.5f, 0.5f, 6500f);
            Assert.AreEqual(0f, left);
            Assert.AreEqual(0f, right);
        }
    }
}
