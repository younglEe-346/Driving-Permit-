using DrivingPermit.Rules;
using NUnit.Framework;

namespace DrivingPermit.Tests
{
    public class DayClockTests
    {
        [Test]
        public void Noon_is_full_day_and_midnight_is_full_night()
        {
            var noon = new DayClock(13f, 24f);
            var midnight = new DayClock(0.5f, 24f);
            Assert.AreEqual(1f, noon.Daylight01, 0.001f);
            Assert.IsFalse(noon.IsNight);
            Assert.AreEqual(0f, midnight.Daylight01, 0.001f);
            Assert.IsTrue(midnight.IsNight);
        }

        [Test]
        public void Sun_rises_in_the_east_and_sets_in_the_west()
        {
            Assert.AreEqual(90f, new DayClock(DayClock.Sunrise, 24f).SunAzimuthDeg, 0.01f);
            Assert.AreEqual(270f, new DayClock(DayClock.Sunset, 24f).SunAzimuthDeg, 0.01f);
            Assert.AreEqual(0f, new DayClock(DayClock.Sunrise, 24f).SunElevationDeg, 0.01f);
            Assert.Less(new DayClock(23f, 24f).SunElevationDeg, 0f);
        }

        [Test]
        public void One_real_minute_is_one_hour_when_the_day_lasts_24_minutes()
        {
            var c = new DayClock(10f, 24f);
            for (int i = 0; i < 3000; i++) c.Advance(0.02f);          // 60 s at 50 Hz
            Assert.AreEqual(11f, c.Hours, 0.001f);
        }

        [Test]
        public void Skip_wraps_past_midnight()
        {
            var c = new DayClock(22f, 0f);
            c.Skip(3f);
            Assert.AreEqual(1f, c.Hours, 0.001f);
        }

        [Test]
        public void Zero_minutes_per_day_freezes_time()
        {
            var c = new DayClock(15f, 0f);
            c.Advance(1000f);
            Assert.AreEqual(15f, c.Hours, 0.001f);
        }

        [Test]
        public void Evening_turns_into_night_after_sunset()
        {
            Assert.IsFalse(new DayClock(18f, 24f).IsNight);
            Assert.IsTrue(new DayClock(20.5f, 24f).IsNight);
        }
    }
}
