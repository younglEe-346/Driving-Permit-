using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// The car's engine sound: idle and under load, pitch follows the rpm. Tyre sounds live in
/// TyreAudio (driven by wheel slip only). Cheap on purpose: two looping AudioSources that are
/// always playing, and only their pitch and volume change. No clips start or stop while driving, so nothing is allocated.
/// The horn stays in Horn.cs (one job per script).
/// </summary>
[DisallowMultipleComponent]
public class CarAudio : MonoBehaviour
{
    [Header("References")]
    [SerializeField] CarState car;
    [SerializeField] CarController controller;

    [Header("Audio sources (each loops one clip)")]
    [SerializeField] AudioSource engineIdle;
    [SerializeField] AudioSource engineLoad;

    [Header("Engine")]
    [Tooltip("The rpm the engine clips were recorded at: pitch = rpm / clipRpm.")]
    [SerializeField] float clipRpm = 1500f;
    [SerializeField] float idleRpm = 850f;
    [SerializeField] float shiftUpRpm = 3400f;
    [SerializeField] float afterShiftRpm = 1700f;
    [SerializeField] float launchRpm = 900f;
    [Tooltip("Top speed of each pretend gear, km/h, increasing.")]
    [SerializeField] float[] gearTopKmh = { 18f, 35f, 55f, 80f, 120f, 200f };
    [SerializeField, Range(0f, 1f)] float idleVolume = 0.35f;
    [SerializeField, Range(0f, 1f)] float loadVolume = 0.6f;
    [Tooltip("How fast the rpm follows its target (per second). Higher = snappier.")]
    [SerializeField] float rpmResponse = 6f;
    [Tooltip("How fast idle and load sounds cross-fade when you press or lift the throttle.")]
    [SerializeField] float loadResponse = 5f;

    const float MinPitch = 0.3f;
    const float MaxPitch = 3f;

    EngineSoundModel engine;
    float rpm;
    float load;

    /// <summary>Current (smoothed) engine rpm: for a rev counter or the debug HUD.</summary>
    public float Rpm => rpm;
    public int Gear => engine != null ? engine.GearFor(car.SpeedKmh) : 1;

    void Awake()
    {
        bool ok = Guard.Assigned(this, car, nameof(car))
                & Guard.Assigned(this, controller, nameof(controller))
                & Guard.Assigned(this, engineIdle, nameof(engineIdle))
                & Guard.Assigned(this, engineLoad, nameof(engineLoad));
        if (ok)
            ok = Guard.Assigned(this, engineIdle.clip, "engineIdle.clip")
               & Guard.Assigned(this, engineLoad.clip, "engineLoad.clip");
        if (!ok) { enabled = false; return; }

        engine = new EngineSoundModel(idleRpm, shiftUpRpm, afterShiftRpm, launchRpm, gearTopKmh);
        rpm = idleRpm;
        foreach (AudioSource s in new[] { engineIdle, engineLoad })
        {
            s.loop = true;
            s.playOnAwake = false;
            s.volume = 0f;
        }
    }

    void OnEnable()
    {
        if (engine == null) return;     // Awake found a missing reference
        engineIdle.Play();
        // Start the second loop half-way so the two engine clips never pulse in step.
        engineLoad.timeSamples = engineLoad.clip.samples / 2;
        engineLoad.Play();
    }

    void OnDisable()
    {
        if (engineIdle != null) engineIdle.Stop();
        if (engineLoad != null) engineLoad.Stop();
    }

    // Frame: smooth and apply. Exponential smoothing is frame-rate independent.
    void Update()
    {
        bool paused = Time.timeScale <= 0f;     // report screen: silence the car
        float dt = Time.unscaledDeltaTime;

        float targetRpm = engine.Rpm(car.SpeedKmh, controller.EngineLoad);
        rpm = Mathf.Lerp(rpm, targetRpm, 1f - Mathf.Exp(-rpmResponse * dt));
        load = Mathf.Lerp(load, controller.EngineLoad, 1f - Mathf.Exp(-loadResponse * dt));

        float pitch = Mathf.Clamp(rpm / clipRpm, MinPitch, MaxPitch);
        engineIdle.pitch = pitch;
        engineLoad.pitch = pitch;

        // Louder as the rpm rises; the load clip fades in while the throttle is pressed.
        float rev = Mathf.InverseLerp(idleRpm, shiftUpRpm, rpm);
        float body = Mathf.Lerp(0.8f, 1.15f, rev);
        float mute = paused ? 0f : 1f;
        engineIdle.volume = idleVolume * body * (1f - 0.7f * load) * mute;
        engineLoad.volume = loadVolume * body * Mathf.Lerp(0.15f, 1f, load) * mute;
    }
}
