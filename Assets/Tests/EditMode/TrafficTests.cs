using DrivingPermit.Rules;
using NUnit.Framework;

namespace DrivingPermit.Tests
{
    public class TrafficTests
    {
        static readonly FollowingModel Driver = new FollowingModel(2f, 3f, 2.5f, 1.4f, 8f);
        const float Dt = 0.02f;

        /// <summary>Drive at <paramref name="v"/> towards a still obstacle <paramref name="gap"/> m ahead; returns the final gap.</summary>
        static float ApproachStill(float v, float desired, float gap, out float finalSpeed, out float hardest)
        {
            hardest = 0f;
            for (int i = 0; i < 3000; i++)          // 60 s
            {
                float a = Driver.Acceleration(v, desired, gap, v);
                hardest = System.Math.Min(hardest, a);
                v = System.Math.Max(0f, v + a * Dt);
                gap -= v * Dt;
            }
            finalSpeed = v;
            return gap;
        }

        [Test]
        public void Free_road_accelerates_gently_up_to_the_desired_speed()
        {
            float v = 0f;
            Assert.AreEqual(2f, Driver.Acceleration(0f, 13.9f, float.PositiveInfinity, 0f), 0.01f);
            for (int i = 0; i < 3000; i++) v += Driver.Acceleration(v, 13.9f, float.PositiveInfinity, 0f) * Dt;
            Assert.AreEqual(13.9f, v, 0.4f, "settles at 50 km/h");
        }

        [Test]
        public void Stops_behind_a_stopped_car_without_touching_it()
        {
            float gap = ApproachStill(13.9f, 13.9f, 80f, out float v, out float hardest);
            Assert.Less(v, 0.05f, "stopped");
            Assert.That(gap, Is.InRange(1.5f, 4f), "about minGap left");
            Assert.Greater(hardest, -5f, "80 m is plenty: no emergency braking");
        }

        [Test]
        public void Emergency_braking_when_an_obstacle_appears_close()
        {
            float gap = ApproachStill(13.9f, 13.9f, 18f, out float v, out float hardest);
            Assert.Greater(gap, 0f, "still no collision");
            Assert.LessOrEqual(hardest, -6f, "brakes hard");
        }

        [Test]
        public void Follows_a_slower_car_at_a_safe_time_gap()
        {
            float v = 13.9f, lead = 8.3f, gap = 60f;   // 50 km/h behind a car at 30 km/h
            for (int i = 0; i < 5000; i++)
            {
                v = System.Math.Max(0f, v + Driver.Acceleration(v, 13.9f, gap, v - lead) * Dt);
                gap += (lead - v) * Dt;
            }
            Assert.AreEqual(lead, v, 0.3f, "matches the leader's speed");
            Assert.That(gap, Is.InRange(2.5f + 8.3f * 1.2f, 2.5f + 8.3f * 2.2f), "about minGap + speed x headway");
        }

        [Test]
        public void Red_means_stop_green_means_go()
        {
            Assert.IsTrue(Driver.StopsFor(LightColor.Red, 30f, 13.9f));
            Assert.IsFalse(Driver.StopsFor(LightColor.Green, 30f, 13.9f));
            Assert.IsFalse(Driver.StopsFor(LightColor.Red, -2f, 13.9f), "already over the line: clear the junction");
        }

        [Test]
        public void Amber_stops_only_when_it_can_stop_comfortably()
        {
            // 50 km/h needs about 32 m at 3 m/s².
            Assert.IsTrue(Driver.StopsFor(LightColor.Amber, 45f, 13.9f));
            Assert.IsFalse(Driver.StopsFor(LightColor.Amber, 10f, 13.9f), "too close: go on");
        }

        [Test]
        public void Junction_holds_one_car_at_a_time()
        {
            var j = new JunctionReservations();
            object a = new object(), b = new object();
            Assert.IsTrue(j.TryEnter(3, a));
            Assert.IsTrue(j.TryEnter(3, a), "already mine");
            Assert.IsFalse(j.TryEnter(3, b), "taken");
            Assert.IsTrue(j.TryEnter(4, b), "another junction is free");
            j.Leave(3, b);
            Assert.IsFalse(j.IsFree(3), "only the owner frees it");
            j.Leave(3, a);
            Assert.IsTrue(j.TryEnter(3, b));
            j.LeaveAll(b);
            Assert.AreEqual(0, j.Count);
        }

        [Test]
        public void Lane_path_samples_points_and_headings_by_distance()
        {
            var lane = new LanePath(new[] { 0f, 0f, 10f }, new[] { 0f, 10f, 10f });   // north 10 m, then east 10 m
            Assert.AreEqual(20f, lane.Length, 0.001f);
            lane.Sample(5f, out float x, out float z, out float dx, out float dz);
            Assert.AreEqual(0f, x, 0.001f);
            Assert.AreEqual(5f, z, 0.001f);
            Assert.AreEqual(1f, dz, 0.001f);
            lane.Sample(15f, out x, out z, out dx, out dz);
            Assert.AreEqual(5f, x, 0.001f);
            Assert.AreEqual(10f, z, 0.001f);
            Assert.AreEqual(1f, dx, 0.001f);
            lane.Sample(99f, out x, out z, out _, out _);
            Assert.AreEqual(10f, x, 0.001f, "clamped to the end");
        }
    }
}
