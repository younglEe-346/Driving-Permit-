using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// Stars (0 to 3) for a drive, so a run can be compared with the last one.
    /// Exam: failed = 0; passed with no fault = 3; passed with 1 or 2 minor faults = 2; passed = 1.
    /// Mission: not done = 0; a serious fault = 1; done within the target time without a fault = 3;
    /// done within 1.4 x the target time with at most one minor fault = 2; otherwise 1.
    /// Fuel: litres used for a given engine load (free drive only).
    /// Pure C#: tested without Play.
    /// </summary>
    public static class Scoring
    {
        public static int ExamStars(bool passed, int minor, int serious)
        {
            if (!passed || serious > 0) return 0;
            if (minor == 0) return 3;
            return minor <= 2 ? 2 : 1;
        }

        public static int MissionStars(bool done, float seconds, float targetSeconds, int minor, int serious)
        {
            if (!done) return 0;
            if (serious > 0) return 1;
            if (seconds <= targetSeconds && minor == 0) return 3;
            if (seconds <= targetSeconds * 1.4f && minor <= 1) return 2;
            return 1;
        }

        /// <summary>Litres used in <paramref name="dt"/> seconds: idle flow plus a share for the engine load (0..1).</summary>
        public static float FuelUsed(float engineLoad, float speedKmh, float dt, float idleLitresPerHour = 0.8f, float fullLoadLitresPerHour = 14f)
        {
            float load = Math.Clamp(engineLoad, 0f, 1f);
            float perHour = idleLitresPerHour + (fullLoadLitresPerHour - idleLitresPerHour) * load + Math.Abs(speedKmh) * 0.02f;
            return perHour * Math.Max(dt, 0f) / 3600f;
        }
    }
}
