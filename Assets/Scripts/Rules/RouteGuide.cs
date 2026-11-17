using System;
using System.Collections.Generic;

namespace DrivingPermit.Rules
{
    /// <summary>What the driver must do at a route point.</summary>
    public enum Maneuver { None, Straight, Left, Right, Roundabout, Stop, Caution, Park }

    /// <summary>One point of a route on the ground (x, z). <see cref="Maneuver.None"/> points only shape the line.</summary>
    public readonly struct RoutePoint
    {
        public readonly float X, Z;
        public readonly Maneuver Maneuver;
        public readonly string Text;

        public RoutePoint(float x, float z, Maneuver maneuver = Maneuver.None, string text = "")
        {
            X = x;
            Z = z;
            Maneuver = maneuver;
            Text = text ?? "";
        }
    }

    /// <summary>
    /// Turn-by-turn guidance along a fixed route (a polyline). Each update it finds which segment
    /// the car is on (looking only one segment back and 60 m ahead, so a route that crosses
    /// itself never jumps), then reports the next maneuver ahead and the distance to it along the
    /// route. Far from the line it says <see cref="OffRoute"/> and searches the whole route to
    /// re-join. Pure C#: tested without Play.
    /// </summary>
    public sealed class RouteGuide
    {
        readonly RoutePoint[] points;
        readonly float[] segmentLength;
        readonly float reachRadius, offRouteDistance;
        const int LookBack = 1;
        /// <summary>Only segments starting within this many metres ahead (along the route) are candidates.</summary>
        const float LookAheadMetres = 60f;

        public RouteGuide(IReadOnlyList<RoutePoint> route, float reachRadius = 10f, float offRouteDistance = 25f)
        {
            if (route == null || route.Count < 2) throw new ArgumentException("A route needs at least 2 points.");
            points = new RoutePoint[route.Count];
            for (int i = 0; i < route.Count; i++) points[i] = route[i];
            segmentLength = new float[points.Length - 1];
            for (int i = 0; i < segmentLength.Length; i++)
                segmentLength[i] = Distance(points[i].X, points[i].Z, points[i + 1].X, points[i + 1].Z);
            this.reachRadius = reachRadius;
            this.offRouteDistance = offRouteDistance;
            NextManeuverIndex = FindManeuverAfter(0);
        }

        public int Count => points.Length;
        public RoutePoint this[int i] => points[i];

        /// <summary>The car is between point <c>Segment</c> and point <c>Segment + 1</c>.</summary>
        public int Segment { get; private set; }

        /// <summary>Index of the next point with a maneuver (the last point if none is left).</summary>
        public int NextManeuverIndex { get; private set; }

        public RoutePoint NextManeuver => points[NextManeuverIndex];

        /// <summary>Metres along the route from the car to <see cref="NextManeuver"/>.</summary>
        public float DistanceToManeuver { get; private set; }

        /// <summary>Metres along the route from the car to the end.</summary>
        public float RemainingDistance { get; private set; }

        /// <summary>Distance from the car to the route line (m).</summary>
        public float DistanceFromRoute { get; private set; }

        public bool OffRoute { get; private set; }
        public bool Finished { get; private set; }

        public void Update(float x, float z)
        {
            int last = segmentLength.Length - 1;
            int from = Math.Max(0, Segment - LookBack), to = Segment;
            while (to < last && SumLengths(Segment + 1, to + 1) <= LookAheadMetres) to++;
            int best = Nearest(x, z, from, to, out float bestDist, out float bestT);
            if (bestDist > offRouteDistance)
            {
                // Lost: re-join wherever the line is nearest (never behind the start, never past the end).
                best = Nearest(x, z, 0, last, out bestDist, out bestT);
            }
            Segment = best;
            DistanceFromRoute = bestDist;
            OffRoute = bestDist > offRouteDistance;

            RoutePoint end = points[points.Length - 1];
            if (Segment == last && Distance(x, z, end.X, end.Z) <= reachRadius) Finished = true;

            float onSegmentLeft = segmentLength[Segment] * (1f - bestT);
            NextManeuverIndex = FindManeuverAfter(Segment);
            DistanceToManeuver = onSegmentLeft + SumLengths(Segment + 1, NextManeuverIndex);
            RemainingDistance = onSegmentLeft + SumLengths(Segment + 1, points.Length - 1);
            if (Finished) DistanceToManeuver = RemainingDistance = 0f;
        }

        int Nearest(float x, float z, int from, int to, out float bestDist, out float bestT)
        {
            int best = from;
            bestDist = float.MaxValue;
            bestT = 0f;
            for (int i = from; i <= to; i++)
            {
                float d = DistanceToSegment(x, z, i, out float t);
                // Ties go to the later segment: at a corner point the car has moved on.
                if (d <= bestDist + 0.01f) { best = i; bestDist = d; bestT = t; }
            }
            return best;
        }

        /// <summary>First maneuver point at or after the end of segment <paramref name="segment"/>.</summary>
        int FindManeuverAfter(int segment)
        {
            for (int i = segment + 1; i < points.Length; i++)
                if (points[i].Maneuver != Maneuver.None) return i;
            return points.Length - 1;
        }

        /// <summary>Length of the route from point <paramref name="fromPoint"/> to point <paramref name="toPoint"/>.</summary>
        float SumLengths(int fromPoint, int toPoint)
        {
            float sum = 0f;
            for (int i = fromPoint; i < toPoint; i++) sum += segmentLength[i];
            return sum;
        }

        float DistanceToSegment(float x, float z, int i, out float t)
        {
            RoutePoint a = points[i], b = points[i + 1];
            float dx = b.X - a.X, dz = b.Z - a.Z;
            float len2 = dx * dx + dz * dz;
            t = len2 > 1e-6f ? ((x - a.X) * dx + (z - a.Z) * dz) / len2 : 0f;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return Distance(x, z, a.X + dx * t, a.Z + dz * t);
        }

        static float Distance(float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>"350 m", "1.2 km", "now" (under 15 m). Rounded like a satnav: 10 m steps under 1 km.</summary>
        public static string FormatDistance(float metres)
        {
            if (metres < 15f) return "now";
            if (metres >= 1000f) return $"{metres / 1000f:0.0} km";
            return $"{(int)Math.Round(metres / 10.0) * 10} m";
        }
    }
}
