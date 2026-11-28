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
    [SerializeField] VehicleDrive controller;

    [Header("Audio sources (each loops one clip)")]
    [SerializeField] AudioSource engineIdle;
    [SerializeField] AudioSource engineLoad;

    [Header("Optional: a second pair recorded at a higher rpm (truck)")]
    [Tooltip("With these, the low pair plays near clipRpm and the high pair near highClipRpm, cross-faded by rpm, so neither is pitched far from where it was recorded.")]
    [SerializeField] AudioSource engineIdleHigh;
    [SerializeField] AudioSource engineLoadHigh;
    [SerializeField] float highClipRpm = 1600f;

    [Header("Optional: turbo whistle (truck)")]
    [SerializeField] AudioSource turbo;
    [SerializeField, Range(0f, 1f)] float turboVolume = 0.12f;
    [Tooltip("Turbo pitch at no boost (x) and full boost (y).")]
    [SerializeField] Vector2 turboPitch = new Vector2(0.55f, 1.15f);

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
    float boost;
    bool twoPairs;

    /// <summary>The vehicle this engine sound belongs to.</summary>
    public VehicleDrive Drive => controller;
    /// <summary>Current (smoothed) engine rpm: for a rev counter or the debug HUD.</summary>
    public float Rpm => rpm;
    public int Gear => engine != null ? engine.GearFor(car.SpeedKmh) : 1;
    /// <summary>Turbo boost, 0..1 (0 without a turbo).</summary>
    public float Boost => turbo != null ? boost : 0f;
    /// <summary>Share of the high-rpm pair in the mix, 0..1 (0 with one pair).</summary>
    public float HighMix => twoPairs ? HighWeight(rpm) : 0f;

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
        twoPairs = engineIdleHigh != null && engineLoadHigh != null && engineIdleHigh.clip != null
                && engineLoadHigh.clip != null && highClipRpm > clipRpm;
        foreach (AudioSource s in Sources())
        {
            s.loop = true;
            s.playOnAwake = false;
            s.volume = 0f;
        }
    }

    System.Collections.Generic.IEnumerable<AudioSource> Sources()
    {
        yield return engineIdle;
        yield return engineLoad;
        if (twoPairs) { yield return engineIdleHigh; yield return engineLoadHigh; }
        if (turbo != null && turbo.clip != null) yield return turbo;
    }

    float HighWeight(float r)
    {
        // on a log scale: half-way is where both clips are pitched equally far (sqrt 2 up / down)
        float t = Mathf.InverseLerp(Mathf.Log(clipRpm), Mathf.Log(highClipRpm), Mathf.Log(Mathf.Max(r, 1f)));
        return t * t * (3f - 2f * t);
    }

    void OnEnable()
    {
        if (engine == null) return;     // Awake found a missing reference
        engineIdle.Play();
        // Start the second loop half-way so the two engine clips never pulse in step.
        engineLoad.timeSamples = engineLoad.clip.samples / 2;
        engineLoad.Play();
        if (twoPairs)
        {
            engineIdleHigh.timeSamples = engineIdleHigh.clip.samples / 4;
            engineIdleHigh.Play();
            engineLoadHigh.timeSamples = engineLoadHigh.clip.samples * 3 / 4;
            engineLoadHigh.Play();
        }
        if (turbo != null && turbo.clip != null) turbo.Play();
    }

    void OnDisable()
    {
        foreach (AudioSource s in new[] { engineIdle, engineLoad, engineIdleHigh, engineLoadHigh, turbo })
            if (s != null) s.Stop();
    }

    // Frame: smooth and apply. Exponential smoothing is frame-rate independent.
    void Update()
    {
        bool paused = Time.timeScale <= 0f;     // report screen: silence the car
        float dt = Time.unscaledDeltaTime;

        float targetRpm = engine.Rpm(car.SpeedKmh, controller.EngineLoad);
        if (controller is CarController cc && cc.Gearbox != null) targetRpm = cc.Gearbox.Running ? cc.Gearbox.Rpm : 0f;   // manual: the real engine speed
        rpm = Mathf.Lerp(rpm, targetRpm, 1f - Mathf.Exp(-rpmResponse * dt));
        load = Mathf.Lerp(load, controller.EngineLoad, 1f - Mathf.Exp(-loadResponse * dt));

        float pitch = Mathf.Clamp(rpm / clipRpm, MinPitch, MaxPitch);
        engineIdle.pitch = pitch;
        engineLoad.pitch = pitch;

        // Louder as the rpm rises; the load clip fades in while the throttle is pressed.
        float rev = Mathf.InverseLerp(idleRpm, shiftUpRpm, rpm);
        float body = Mathf.Lerp(0.8f, 1.15f, rev);
        bool stalled = controller is CarController c2 && c2.Gearbox != null && !c2.Gearbox.Running;
        float mute = paused || stalled ? 0f : 1f;
        float idleGain = idleVolume * body * (1f - 0.7f * load) * mute;
        float loadGain = loadVolume * body * Mathf.Lerp(0.15f, 1f, load) * mute;

        // Two pairs: equal-power cross-fade by rpm, each pitched from its own recording rpm.
        float low = 1f, high = 0f;
        if (twoPairs)
        {
            float w = HighWeight(rpm);
            low = Mathf.Cos(w * Mathf.PI * 0.5f);
            high = Mathf.Sin(w * Mathf.PI * 0.5f);
            float highPitch = Mathf.Clamp(rpm / highClipRpm, MinPitch, MaxPitch);
            engineIdleHigh.pitch = highPitch;
            engineLoadHigh.pitch = highPitch;
            engineIdleHigh.volume = idleGain * high;
            engineLoadHigh.volume = loadGain * high;
        }
        engineIdle.volume = idleGain * low;
        engineLoad.volume = loadGain * low;

        // Turbo: spools up slowly with load at high rpm, runs down faster when the throttle lifts.
        if (turbo != null && turbo.clip != null)
        {
            float target = load * Mathf.SmoothStep(0.15f, 1f, rev);
            boost = Mathf.Lerp(boost, target, 1f - Mathf.Exp(-(target > boost ? 1.4f : 2.5f) * dt));
            turbo.pitch = Mathf.Lerp(turboPitch.x, turboPitch.y, boost);
            turbo.volume = turboVolume * boost * Mathf.Sqrt(boost) * mute;
        }
    }
}
