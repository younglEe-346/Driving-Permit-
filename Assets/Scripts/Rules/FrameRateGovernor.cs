using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// Watches real frame times and says when the graphics should go down or up a tier.
    /// <list type="bullet">
    /// <item>The frame time is smoothed (1 s time constant); single hitches (loading, a GC) are capped at 0.25 s.</item>
    /// <item>The first seconds are ignored: the town is still loading.</item>
    /// <item>Down: below <see cref="DownFps"/> for <see cref="DownSeconds"/> in a row.</item>
    /// <item>Up: above <see cref="UpFps"/> for <see cref="UpSeconds"/> in a row (much longer: going up and
    /// straight back down would be worse than staying).</item>
    /// <item>After any change, a cooldown lets the new settings show their real frame rate.</item>
    /// <item>A frame-rate lock (30 fps) is not slowness: the down limit is 80% of the lock, and with a
    /// lock below the up limit there is no headroom to measure, so it never goes up.</item>
    /// </list>
    /// Pure C#: tested without Play.
    /// </summary>
    public sealed class FrameRateGovernor
    {
        public readonly float DownFps;
        public readonly float UpFps;
        public readonly float WarmupSeconds;
        public readonly float DownSeconds;
        public readonly float UpSeconds;
        public readonly float CooldownSeconds;

        const float Smoothing = 1f;
        const float MaxFrame = 0.25f;

        float avgFrame;
        float age;
        float below;
        float above;
        float cooldown;

        public FrameRateGovernor(float downFps = 40f, float upFps = 100f, float warmupSeconds = 3f,
                                 float downSeconds = 3f, float upSeconds = 10f, float cooldownSeconds = 4f)
        {
            DownFps = downFps;
            UpFps = upFps;
            WarmupSeconds = warmupSeconds;
            DownSeconds = downSeconds;
            UpSeconds = upSeconds;
            CooldownSeconds = cooldownSeconds;
        }

        /// <summary>Smoothed frames per second (0 before the first frame).</summary>
        public float AverageFps => avgFrame > 0f ? 1f / avgFrame : 0f;

        /// <summary>
        /// One rendered frame. <paramref name="targetFps"/> = Application.targetFrameRate (0 or less = none).
        /// Returns -1 to go down a tier, +1 to go up, 0 to stay.
        /// </summary>
        public int Step(float frameSeconds, int targetFps)
        {
            if (frameSeconds <= 0f) return 0;
            float dt = Math.Min(frameSeconds, MaxFrame);
            avgFrame = avgFrame <= 0f ? dt : avgFrame + (dt - avgFrame) * (1f - (float)Math.Exp(-dt / Smoothing));
            age += dt;
            if (age < WarmupSeconds) return 0;
            if (cooldown > 0f)
            {
                cooldown -= dt;
                return 0;
            }

            float fps = AverageFps;
            float down = targetFps > 0 ? Math.Min(DownFps, 0.8f * targetFps) : DownFps;
            bool canGoUp = targetFps <= 0 || targetFps > UpFps * 1.1f;

            below = fps < down ? below + dt : 0f;
            above = canGoUp && fps > UpFps ? above + dt : 0f;

            if (below >= DownSeconds) { Changed(); return -1; }
            if (above >= UpSeconds) { Changed(); return +1; }
            return 0;
        }

        /// <summary>The settings changed (by the governor or by hand): wait before judging again.</summary>
        public void Changed()
        {
            below = 0f;
            above = 0f;
            cooldown = CooldownSeconds;
        }
    }
}
