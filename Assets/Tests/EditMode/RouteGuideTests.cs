using DrivingPermit.Rules;
using NUnit.Framework;

namespace DrivingPermit.Tests
{
    public class RouteGuideTests
    {
        // North 100 m, right turn, east 100 m, then a left turn, north 50 m to the end.
        static RouteGuide LRoute() => new RouteGuide(new[]
        {
            new RoutePoint(0f, 0f),
            new RoutePoint(0f, 100f, Maneuver.Right, "Turn right"),
            new RoutePoint(100f, 100f, Maneuver.Left, "Turn left"),
            new RoutePoint(100f, 150f, Maneuver.Park, "Park"),
        }, reachRadius: 8f, offRouteDistance: 25f);

        [Test]
        public void Start_shows_the_first_turn_and_its_distance()
        {
            RouteGuide g = LRoute();
            g.Update(0f, 0f);
            Assert.AreEqual(Maneuver.Right, g.NextManeuver.Maneuver);
            Assert.AreEqual(100f, g.DistanceToManeuver, 0.01f);
            Assert.AreEqual(250f, g.RemainingDistance, 0.01f);
            Assert.IsFalse(g.OffRoute);
        }

        [Test]
        public void Distance_counts_down_while_driving_in_the_lane()
        {
            RouteGuide g = LRoute();
            g.Update(2f, 60f);                          // 2 m to the side (own lane)
            Assert.AreEqual(40f, g.DistanceToManeuver, 0.01f);
            Assert.AreEqual(2f, g.DistanceFromRoute, 0.01f);
        }

        [Test]
        public void After_the_turn_the_next_maneuver_is_shown()
        {
            RouteGuide g = LRoute();
            g.Update(0f, 50f);
            g.Update(0f, 99f);
            g.Update(30f, 101f);
            Assert.AreEqual(1, g.Segment);
            Assert.AreEqual(Maneuver.Left, g.NextManeuver.Maneuver);
            Assert.AreEqual(70f, g.DistanceToManeuver, 0.01f);
        }

        [Test]
        public void Far_from_the_line_is_off_route_and_rejoins_later()
        {
            RouteGuide g = LRoute();
            g.Update(0f, 50f);
            g.Update(-40f, 50f);
            Assert.IsTrue(g.OffRoute);
            g.Update(-3f, 70f);
            Assert.IsFalse(g.OffRoute);
            Assert.AreEqual(Maneuver.Right, g.NextManeuver.Maneuver);
        }

        [Test]
        public void Reaching_the_end_finishes_the_route()
        {
            RouteGuide g = LRoute();
            g.Update(0f, 100f);
            g.Update(100f, 100f);
            g.Update(100f, 140f);
            Assert.IsFalse(g.Finished, "10 m away: not yet");
            g.Update(101f, 146f);
            Assert.IsTrue(g.Finished);
            Assert.AreEqual(0f, g.RemainingDistance);
            Assert.AreEqual(Maneuver.Park, g.NextManeuver.Maneuver);
        }

        [Test]
        public void A_route_crossing_itself_does_not_jump_ahead()
        {
            // Goes north through (0, 50), loops round and later crosses (0, 50) again going west.
            var g = new RouteGuide(new[]
            {
                new RoutePoint(0f, 0f),
                new RoutePoint(0f, 100f, Maneuver.Right, "Right 1"),
                new RoutePoint(50f, 100f, Maneuver.Right, "Right 2"),
                new RoutePoint(50f, 50f, Maneuver.Right, "Right 3"),
                new RoutePoint(-50f, 50f, Maneuver.Park, "End"),
            });
            g.Update(0f, 10f);
            g.Update(0f, 30f);
            g.Update(1f, 50f);                          // the crossing point, first time
            Assert.AreEqual(0, g.Segment, "still on the first leg");
            Assert.AreEqual("Right 1", g.NextManeuver.Text);
        }

        [Test]
        public void Distances_read_like_a_satnav()
        {
            Assert.AreEqual("now", RouteGuide.FormatDistance(9f));
            Assert.AreEqual("40 m", RouteGuide.FormatDistance(37f));
            Assert.AreEqual("350 m", RouteGuide.FormatDistance(351f));
            Assert.AreEqual("1.2 km", RouteGuide.FormatDistance(1234f));
        }

        [Test]
        public void A_route_needs_two_points()
        {
            Assert.Throws<System.ArgumentException>(() => new RouteGuide(new[] { new RoutePoint(0f, 0f) }));
        }
    }
}
