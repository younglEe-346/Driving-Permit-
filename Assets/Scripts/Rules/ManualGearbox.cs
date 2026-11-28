using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// A five-speed manual gearbox with a clutch and an engine that can stall. Pure C#:
    /// the car controller feeds it speed and pedals each physics step and puts
    /// <see cref="WheelTorque"/> on the driven wheels. Tested without Play.
    ///
    /// Engine speed: free-revs with the throttle when the clutch is down (or in neutral) and is
    /// tied to the wheels as the clutch comes up. If the clutch is fully up and the engine is
    /// dragged below <see cref="StallRpm"/> (pulling away in 3rd, letting the clutch up too fast,
    /// stopping in gear) the engine stalls. Press the clutch fully to restart.
    /// </summary>
    public sealed class ManualGearbox
    {
        public const int Reverse = -1, Neutral = 0, TopGear = 5;
        public const float IdleRpm = 850f, StallRpm = 480f, RedlineRpm = 6400f;
        public const float FinalDrive = 3.9f, Efficiency = 0.9f;
        public const float RestartSeconds = 0.9f;

        static readonly float[] Ratios = { 3.4f, 3.6f, 2.1f, 1.45f, 1.05f, 0.82f };   // [0] = reverse

        readonly float peakTorque, wheelRadius;
        float rpm = IdleRpm, crank;

        public int Gear { get; private set; } = Neutral;
        public float Rpm => rpm;
        public bool Running { get; private set; } = true;
        public int Stalls { get; private set; }
        /// <summary>Torque for all driven wheels together, N·m (negative = backwards / engine braking).</summary>
        public float WheelTorque { get; private set; }
        public bool Restarting => crank > 0f;

        public event Action Stalled;
        public event Action Started;

        /// <param name="peakTorque">Engine peak torque, N·m (a small car: about 150).</param>
        public ManualGearbox(float peakTorque, float wheelRadius)
        {
            this.peakTorque = peakTorque;
            this.wheelRadius = Math.Max(0.1f, wheelRadius);
        }

        public static string GearName(int g) => g == Reverse ? "R" : g == Neutral ? "N" : g.ToString();
        public static float Ratio(int g) => g == Neutral ? 0f : g == Reverse ? -Ratios[0] : Ratios[g];

        /// <summary>Change gear. Without the clutch down the gear does not go in (returns false).</summary>
        public bool Shift(int delta, float clutch)
        {
            if (clutch < 0.6f) return false;
            Gear = Math.Max(Reverse, Math.Min(TopGear, Gear + delta));
            return true;
        }

        public void SetGear(int g) => Gear = Math.Max(Reverse, Math.Min(TopGear, g));

        /// <param name="forwardMs">Car speed along its nose, m/s (negative backwards).</param>
        /// <param name="throttle">0..1</param>
        /// <param name="clutch">Pedal, 0 = up (engaged), 1 = fully down.</param>
        public void Step(float forwardMs, float throttle, float clutch, float dt)
        {
            if (dt <= 0f) return;
            throttle = Clamp01(throttle);
            float engage = 1f - Clamp01(clutch);
            if (Gear == Neutral) engage = 0f;

            if (!Running)
            {
                WheelTorque = 0f;
                rpm = Math.Max(0f, rpm - 3000f * dt);
                if (clutch > 0.9f) { crank += dt; if (crank >= RestartSeconds) { Running = true; crank = 0f; rpm = IdleRpm; Started?.Invoke(); } }
                else crank = 0f;
                if (!Running) return;
            }

            float ratio = Ratio(Gear) * FinalDrive;
            float wheelRpm = forwardMs / (2f * (float)Math.PI * wheelRadius) * 60f;
            float coupled = wheelRpm * ratio;                   // engine speed if the clutch were fully up
            float free = IdleRpm + throttle * (RedlineRpm - IdleRpm);
            // free-revving: the engine moves quickly towards its own target
            float target = engage <= 0.01f ? free : Lerp(free, Math.Max(0f, coupled), engage * engage);
            // with some gas on, the engine fights back against a slipping clutch (a learner can pull
            // away on a slow clutch); with no gas, letting the clutch up at a stop stalls it
            if (throttle > 0.1f && engage > 0.01f) target = Math.Max(target, 500f + 900f * throttle);
            float rate = engage <= 0.01f ? 9f : 14f;
            rpm += (target - rpm) * Math.Min(1f, rate * dt);

            if (engage > 0.85f && rpm < StallRpm)
            {
                Running = false;
                Stalls++;
                WheelTorque = 0f;
                Stalled?.Invoke();
                return;
            }

            // engine torque: a flat-ish curve, nothing past the redline, braking when off the throttle
            float curve = rpm < 1200f ? 0.75f : rpm < 4500f ? 1f : Math.Max(0f, 1f - (rpm - 4500f) / (RedlineRpm - 4500f) * 0.6f);
            float idleHold = rpm < IdleRpm ? (IdleRpm - rpm) / IdleRpm * 0.6f : 0f;        // the idle control keeps it alive
            float engine = peakTorque * curve * Math.Max(throttle, idleHold);
            if (rpm >= RedlineRpm) engine = 0f;
            if (throttle < 0.02f && rpm > IdleRpm * 1.2f) engine -= peakTorque * 0.18f * (rpm / RedlineRpm);
            // a slipping clutch passes torque in proportion to how far it is up
            WheelTorque = engine * engage * ratio * Efficiency;
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
}
