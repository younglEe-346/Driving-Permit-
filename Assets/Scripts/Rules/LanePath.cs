using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// A lane as a polyline on the ground (x, z): its length and the point and heading at any
    /// distance along it. AI cars drive along it by distance, so their speed is exact whatever the
    /// shape. Pure C#: tested without Play.
    /// </summary>
    public sealed class LanePath
    {
        readonly float[] xs, zs, cumulative;

        public LanePath(float[] xs, float[] zs)
        {
            if (xs == null || zs == null || xs.Length != zs.Length || xs.Length < 2)
                throw new ArgumentException("A lane needs at least 2 points (same number of x and z).");
            this.xs = (float[])xs.Clone();
            this.zs = (float[])zs.Clone();
            cumulative = new float[xs.Length];
            for (int i = 1; i < xs.Length; i++)
            {
                float dx = xs[i] - xs[i - 1], dz = zs[i] - zs[i - 1];
                cumulative[i] = cumulative[i - 1] + (float)Math.Sqrt(dx * dx + dz * dz);
            }
            Length = cumulative[xs.Length - 1];
        }

        public float Length { get; }
        public int PointCount => xs.Length;
        public float X(int i) => xs[i];
        public float Z(int i) => zs[i];

        /// <summary>Point and unit direction at <paramref name="s"/> metres along the lane (clamped to the ends).</summary>
        public void Sample(float s, out float x, out float z, out float dirX, out float dirZ)
        {
            s = s < 0f ? 0f : s > Length ? Length : s;
            int i = Array.BinarySearch(cumulative, s);
            if (i < 0) i = ~i;                          // first point at or beyond s
            if (i == 0) i = 1;
            float seg = cumulative[i] - cumulative[i - 1];
            float t = seg > 1e-6f ? (s - cumulative[i - 1]) / seg : 0f;
            float dx = xs[i] - xs[i - 1], dz = zs[i] - zs[i - 1];
            x = xs[i - 1] + dx * t;
            z = zs[i - 1] + dz * t;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            dirX = len > 1e-6f ? dx / len : 0f;
            dirZ = len > 1e-6f ? dz / len : 1f;
        }
    }
}
