using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// Time of day for the day/night cycle. Plain C#: the sun maths is tested without Play.
    /// Hours run 0..24. The sun rises at <see cref="Sunrise"/> and sets at <see cref="Sunset"/>.
    /// </summary>
    public sealed class DayClock
    {
        public const float Sunrise = 6.5f;
        public const float Sunset = 19.5f;
        const float MaxElevationDeg = 62f;
        const float NightDepthDeg = 30f;

        readonly double hoursPerSecond;
        double hours; // double: thousands of tiny steps per minute would drift in float

        public float Hours => (float)hours;

        /// <param name="startHour">Hour at the start, 0..24.</param>
        /// <param name="realMinutesPerDay">Real minutes for a full 24 h day (0 = time stands still).</param>
        public DayClock(float startHour, float realMinutesPerDay)
        {
            if (realMinutesPerDay < 0f) throw new ArgumentException("realMinutesPerDay must be >= 0.");
            hoursPerSecond = realMinutesPerDay > 0f ? 24.0 / (realMinutesPerDay * 60.0) : 0.0;
            hours = WrapD(startHour);
        }

        public void Advance(float deltaSeconds) => hours = WrapD(hours + deltaSeconds * hoursPerSecond);

        public void Skip(float h) => hours = WrapD(hours + h);

        /// <summary>Sun height above the horizon in degrees (negative at night).</summary>
        public float SunElevationDeg
        {
            get
            {
                float dayLength = Sunset - Sunrise;
                if (Hours >= Sunrise && Hours <= Sunset)
                    return MaxElevationDeg * (float)Math.Sin(Math.PI * (Hours - Sunrise) / dayLength);
                float sinceSunset = Wrap(Hours - Sunset);
                return -NightDepthDeg * (float)Math.Sin(Math.PI * sinceSunset / (24f - dayLength));
            }
        }

        /// <summary>Compass direction of the sun: 90 = east at sunrise, 180 = south, 270 = west.</summary>
        public float SunAzimuthDeg
        {
            get
            {
                float dayLength = Sunset - Sunrise;
                if (Hours >= Sunrise && Hours <= Sunset)
                    return 90f + 180f * (Hours - Sunrise) / dayLength;
                return 270f + 180f * Wrap(Hours - Sunset) / (24f - dayLength);
            }
        }

        /// <summary>0 = full night, 1 = full day, with twilight between -6 and +8 degrees of sun.</summary>
        public float Daylight01
        {
            get
            {
                float t = (SunElevationDeg + 6f) / 14f;
                t = t < 0f ? 0f : t > 1f ? 1f : t;
                return t * t * (3f - 2f * t);
            }
        }

        /// <summary>Street lamps and lit windows are on while this is true.</summary>
        public bool IsNight => Daylight01 < 0.35f;

        static double WrapD(double h)
        {
            h %= 24.0;
            return h < 0.0 ? h + 24.0 : h;
        }

        static float Wrap(float h)
        {
            h %= 24f;
            return h < 0f ? h + 24f : h;
        }
    }
}
