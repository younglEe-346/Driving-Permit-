using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// Traffic-light state machine: Green -> Amber -> Red -> Green, with fixed durations.
    /// Advance it with the frame's delta time (frame-rate proof: the colour depends only on
    /// the total time elapsed, not on the number of frames).
    /// </summary>
    public sealed class TrafficLightCycle
    {
        readonly float green, amber, red;
        float cycleTime;

        public LightColor Color { get; private set; }
        /// <summary>Seconds since the current colour came on.</summary>
        public float TimeInColor { get; private set; }
        public float Period => green + amber + red;

        public event Action<LightColor> ColorChanged;

        public TrafficLightCycle(float greenSeconds, float amberSeconds, float redSeconds, float startOffsetSeconds = 0f)
        {
            if (greenSeconds <= 0f || amberSeconds <= 0f || redSeconds <= 0f)
                throw new ArgumentException("Every phase must last more than 0 s.");
            green = greenSeconds;
            amber = amberSeconds;
            red = redSeconds;
            cycleTime = Mod(startOffsetSeconds, Period);
            Color = ColorAt(cycleTime, out float inColor);
            TimeInColor = inColor;
        }

        public void Advance(float deltaSeconds)
        {
            cycleTime = Mod(cycleTime + deltaSeconds, Period);
            LightColor c = ColorAt(cycleTime, out float inColor);
            TimeInColor = inColor;
            if (c == Color) return;
            Color = c;
            ColorChanged?.Invoke(c);
        }

        LightColor ColorAt(float t, out float inColor)
        {
            if (t < green) { inColor = t; return LightColor.Green; }
            if (t < green + amber) { inColor = t - green; return LightColor.Amber; }
            inColor = t - green - amber;
            return LightColor.Red;
        }

        static float Mod(float x, float m) => ((x % m) + m) % m;
    }
}
