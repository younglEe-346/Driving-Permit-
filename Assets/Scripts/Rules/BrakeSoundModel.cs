using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// Decides the brake sounds of one vehicle from what its brakes do (pure C#, tested without Play):
    /// <list type="bullet">
    /// <item><b>Squeal</b>: pads singing on the disc (or drum) at the very end of a stop, with light or
    /// moderate pedal, as real brakes do. Not every stop squeals: each stop rolls <see cref="Settings.SquealChance"/>,
    /// and a squealing stop gets its own loudness and pitch.</item>
    /// <item><b>ABS</b>: the modulator buzzing (or, with air brakes, chuffing) while ABS releases a wheel.
    /// ABS pulses are a few tens of ms, so the level is held a little to sound continuous.</item>
    /// <item><b>Air brakes</b> (truck): the brake valve lets air out when the pedal comes up after a
    /// real brake application (<see cref="Events.AirRelease"/>, louder after a harder stop).</item>
    /// <item><b>Parking brake</b> set or released while stopped (<see cref="Events.ParkSet"/>,
    /// <see cref="Events.ParkRelease"/>): a ratchet on a car, a big air blast on a truck.</item>
    /// </list>
    /// </summary>
    public sealed class BrakeSoundModel
    {
        [Flags]
        public enum Events { None = 0, AirRelease = 1, ParkSet = 2, ParkRelease = 4 }

        public readonly struct Settings
        {
            /// <summary>A stop can only squeal if the brakes were applied above this speed.</summary>
            public readonly float ArmKmh;
            /// <summary>The squeal starts below this speed...</summary>
            public readonly float SquealStartKmh;
            /// <summary>...is loudest at this speed...</summary>
            public readonly float SquealPeakKmh;
            /// <summary>...and is gone at this speed (the wheel has stopped).</summary>
            public readonly float SquealEndKmh;
            /// <summary>Chance that a stop squeals, 0..1.</summary>
            public readonly float SquealChance;
            /// <summary>True for air brakes (release hiss, air parking brake).</summary>
            public readonly bool AirBrakes;

            public Settings(float armKmh, float squealStartKmh, float squealPeakKmh, float squealEndKmh,
                            float squealChance, bool airBrakes)
            {
                if (!(squealStartKmh > squealPeakKmh && squealPeakKmh > squealEndKmh && squealEndKmh >= 0f))
                    throw new ArgumentException("Need squealStartKmh > squealPeakKmh > squealEndKmh >= 0.");
                ArmKmh = armKmh;
                SquealStartKmh = squealStartKmh;
                SquealPeakKmh = squealPeakKmh;
                SquealEndKmh = squealEndKmh;
                SquealChance = Math.Clamp(squealChance, 0f, 1f);
                AirBrakes = airBrakes;
            }

            public static Settings Car => new Settings(15f, 9f, 4f, 0.6f, 0.45f, false);
            public static Settings Truck => new Settings(12f, 14f, 5f, 0.6f, 0.85f, true);
            public static Settings Motorcycle => new Settings(15f, 8f, 3.5f, 0.6f, 0.3f, false);
        }

        /// <summary>Pedal must be held this long for the valve to exhaust audibly on release.</summary>
        public const float AirReleaseMinSeconds = 0.35f;
        /// <summary>The vehicle counts as stopped (parking brake events) below this speed.</summary>
        public const float StoppedKmh = 3f;
        /// <summary>ABS sound is held this long after each release pulse.</summary>
        public const float AbsHoldSeconds = 0.14f;

        readonly Settings settings;
        readonly Random rng;

        bool armed, squealThisStop, handbrakeWas;
        float stopLoudness = 1f, stopPitch, heldSeconds, peakEffort, absTimer;

        public BrakeSoundModel(Settings settings, int seed = 1)
        {
            this.settings = settings;
            rng = new Random(seed);
        }

        /// <summary>Squeal level now, 0..1.</summary>
        public float Squeal { get; private set; }
        /// <summary>Pitch offset of this stop's squeal, -1..1 (the component maps it to a few percent).</summary>
        public float SquealPitch => stopPitch;
        /// <summary>ABS sound level now, 0 or 1 (the component smooths it).</summary>
        public float Abs { get; private set; }
        /// <summary>How loud the last <see cref="Events.AirRelease"/> should be, 0..1.</summary>
        public float ReleaseStrength { get; private set; }

        /// <summary>
        /// One physics step.
        /// </summary>
        /// <param name="speedKmh">Vehicle speed (sign ignored).</param>
        /// <param name="effort">Foot brake actually braking, 0..1 (0 when not braking, also while reversing).</param>
        /// <param name="handbrake">Handbrake / parking brake held.</param>
        /// <param name="absActive">ABS is releasing a wheel this step.</param>
        /// <param name="dt">Step length, seconds.</param>
        public Events Step(float speedKmh, float effort, bool handbrake, bool absActive, float dt)
        {
            float speed = Math.Abs(speedKmh);
            effort = Math.Clamp(effort, 0f, 1f);
            Events ev = Events.None;
            bool braking = effort > 0.05f;

            // --- squeal: armed by braking at speed, decided once per stop
            if (braking && !armed && speed >= settings.ArmKmh)
            {
                armed = true;
                squealThisStop = rng.NextDouble() < settings.SquealChance;
                stopLoudness = 0.6f + 0.4f * (float)rng.NextDouble();
                stopPitch = (float)(rng.NextDouble() * 2.0 - 1.0);
            }
            if (!braking || speed < settings.SquealEndKmh) armed = false;     // brake off, or the wheels have stopped

            Squeal = 0f;
            if (armed && squealThisStop && !absActive)
            {
                float s = speed >= settings.SquealPeakKmh
                    ? Ramp(speed, settings.SquealStartKmh, settings.SquealPeakKmh)
                    : Ramp(speed, settings.SquealEndKmh, settings.SquealPeakKmh);
                // light and moderate pressure sing best; a full pedal (every keyboard stop) a little less
                float p = effort < 0.15f ? Ramp(effort, 0.05f, 0.15f) : effort > 0.8f ? 1f - 0.2f * Ramp(effort, 0.8f, 1f) : 1f;
                Squeal = s * p * stopLoudness;
            }

            // --- ABS, held across the gaps between pulses
            if (absActive && braking) absTimer = AbsHoldSeconds;
            else absTimer = braking ? Math.Max(0f, absTimer - dt) : 0f;
            Abs = absTimer > 0f ? 1f : 0f;

            // --- air brake valve exhausts when the brake comes off after a real application
            if (braking)
            {
                heldSeconds += dt;
                peakEffort = Math.Max(peakEffort, effort);
            }
            else
            {
                if (settings.AirBrakes && heldSeconds >= AirReleaseMinSeconds)
                {
                    ReleaseStrength = 0.4f + 0.6f * peakEffort;
                    ev |= Events.AirRelease;
                }
                heldSeconds = 0f;
                peakEffort = 0f;
            }

            // --- parking brake, only when stopped (a handbrake turn is not "parking")
            if (handbrake != handbrakeWas && speed < StoppedKmh)
                ev |= handbrake ? Events.ParkSet : Events.ParkRelease;
            handbrakeWas = handbrake;

            return ev;
        }

        /// <summary>0 at a, 1 at b, clamped (a may be above b).</summary>
        static float Ramp(float x, float a, float b)
        {
            if (a == b) return x >= b ? 1f : 0f;
            return Math.Clamp((x - a) / (b - a), 0f, 1f);
        }
    }
}
