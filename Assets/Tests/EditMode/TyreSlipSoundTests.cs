using DrivingPermit.Rules;
using NUnit.Framework;

namespace DrivingPermit.Tests
{
    public class TyreSlipSoundTests
    {
        static readonly TyreSlipSound Model = new TyreSlipSound(0.2f, 0.6f, 0.4f, 0.95f, 4f, 30f);

        [Test]
        public void Gripping_tyres_are_silent()
        {
            TyreSlipSound.Level l = Model.Wheel(0.1f, 0.15f, 80f);
            Assert.AreEqual(0f, l.Skid);
            Assert.AreEqual(0f, l.Scrub);
        }

        [Test]
        public void Sideways_slide_screeches_and_grows_with_slip()
        {
            float a = Model.Wheel(0.3f, 0f, 60f).Skid;
            float b = Model.Wheel(0.5f, 0f, 60f).Skid;
            Assert.Greater(a, 0f);
            Assert.Greater(b, a, "more slip, louder");
            Assert.AreEqual(1f, Model.Wheel(0.9f, 0f, 60f).Skid, 0.001f, "full at sideFull and above");
        }

        [Test]
        public void Slide_direction_does_not_matter()
        {
            Assert.AreEqual(Model.Wheel(0.4f, 0f, 60f).Skid, Model.Wheel(-0.4f, 0f, 60f).Skid);
        }

        [Test]
        public void Locked_wheel_scrubs_more_than_it_screeches()
        {
            TyreSlipSound.Level l = Model.Wheel(0f, 1f, 50f);
            Assert.AreEqual(1f, l.Scrub, 0.001f);
            Assert.AreEqual(0.6f, l.Skid, 0.001f);
        }

        [Test]
        public void Abs_level_slip_stays_quiet()
        {
            // ABS keeps the rolling slip under about 0.3: below the scrub threshold.
            Assert.AreEqual(0f, Model.Wheel(0f, 0.3f, 60f).Scrub);
        }

        [Test]
        public void Wheel_spin_on_throttle_scrubs()
        {
            Assert.Greater(Model.Wheel(0f, -0.8f, 20f).Scrub, 0.3f);
        }

        [Test]
        public void Silent_at_walking_speed_and_fades_in_with_speed()
        {
            Assert.AreEqual(0f, Model.Wheel(0.9f, 1f, 3f).Skid);
            float slow = Model.Wheel(0.9f, 0f, 15f).Skid;
            float fast = Model.Wheel(0.9f, 0f, 40f).Skid;
            Assert.Greater(slow, 0f);
            Assert.Greater(fast, slow);
        }

        [Test]
        public void Mix_is_led_by_the_loudest_tyre_and_capped()
        {
            TyreSlipSound.Level one = TyreSlipSound.Mix(1f, 1f, 0f, 0f, 4);
            TyreSlipSound.Level all = TyreSlipSound.Mix(1f, 4f, 0f, 0f, 4);
            Assert.AreEqual(0.8125f, one.Skid, 0.001f);
            Assert.AreEqual(1f, all.Skid, 0.001f);
            Assert.AreEqual(0f, TyreSlipSound.Mix(0f, 0f, 0f, 0f, 0).Skid);
        }
    }
}
