using DrivingPermit.Rules;
using NUnit.Framework;

namespace DrivingPermit.Tests
{
    public class ScoringTests
    {
        [Test]
        public void Exam_stars_follow_the_faults()
        {
            Assert.AreEqual(3, Scoring.ExamStars(true, 0, 0), "clean pass");
            Assert.AreEqual(2, Scoring.ExamStars(true, 2, 0), "pass with two minors");
            Assert.AreEqual(1, Scoring.ExamStars(true, 4, 0), "pass with four minors");
            Assert.AreEqual(0, Scoring.ExamStars(false, 5, 0), "too many minors: failed");
            Assert.AreEqual(0, Scoring.ExamStars(false, 0, 1), "a serious fault: failed");
        }

        [Test]
        public void Mission_stars_follow_time_and_faults()
        {
            Assert.AreEqual(3, Scoring.MissionStars(true, 50f, 60f, 0, 0), "in time, clean");
            Assert.AreEqual(2, Scoring.MissionStars(true, 50f, 60f, 1, 0), "in time, one minor");
            Assert.AreEqual(2, Scoring.MissionStars(true, 80f, 60f, 0, 0), "a bit slow");
            Assert.AreEqual(1, Scoring.MissionStars(true, 100f, 60f, 0, 0), "very slow");
            Assert.AreEqual(1, Scoring.MissionStars(true, 30f, 60f, 0, 1), "fast but a serious fault");
            Assert.AreEqual(0, Scoring.MissionStars(false, 30f, 60f, 0, 0), "not done");
        }

        [Test]
        public void Fuel_use_grows_with_the_engine_load()
        {
            float idle = Scoring.FuelUsed(0f, 0f, 3600f);
            float cruise = Scoring.FuelUsed(0.3f, 50f, 3600f);
            float full = Scoring.FuelUsed(1f, 90f, 3600f);
            Assert.AreEqual(0.8f, idle, 0.01f, "idle: 0.8 L an hour");
            Assert.Greater(cruise, idle);
            Assert.Greater(full, cruise);
            Assert.AreEqual(0f, Scoring.FuelUsed(1f, 50f, 0f), "no time, no fuel");
        }
    }
}
