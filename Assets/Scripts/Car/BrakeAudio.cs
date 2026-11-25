using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// A vehicle's brake sounds (<see cref="BrakeSoundModel"/> decides, this plays):
/// squeal at the end of a stop, ABS buzz (or air chuffing), and one-shots for the air-brake valve
/// and the parking brake (car: ratchet, truck: air blast). Tyre slip sounds stay in <see cref="TyreAudio"/>.
/// Cheap: two loops that always play at volume 0 when quiet, one one-shot source; no allocation.
/// </summary>
[DisallowMultipleComponent]
public class BrakeAudio : MonoBehaviour
{
    public enum Kind { Car, Truck, Motorcycle }

    [Header("References")]
    [SerializeField] CarState car;
    [SerializeField] VehicleDrive drive;
    [Tooltip("Loop: brake squeal (brake_squeal.wav).")]
    [SerializeField] AudioSource squealSource;
    [Tooltip("Loop: ABS modulator (abs_buzz.wav, truck: abs_air.wav).")]
    [SerializeField] AudioSource absSource;
    [Tooltip("Plays the one-shots below.")]
    [SerializeField] AudioSource oneShots;

    [Header("One-shots (optional)")]
    [Tooltip("Air brakes: valve exhaust when the pedal comes up (air_release.wav).")]
    [SerializeField] AudioClip airRelease;
    [Tooltip("Parking brake set while stopped (car: handbrake_ratchet.wav, truck: air_park.wav).")]
    [SerializeField] AudioClip parkSet;
    [Tooltip("Parking brake released while stopped.")]
    [SerializeField] AudioClip parkRelease;

    [Header("Vehicle")]
    [SerializeField] Kind kind = Kind.Car;
    [SerializeField] int seed = 1;

    [Header("Mix")]
    [SerializeField, Range(0f, 1f)] float squealVolume = 0.16f;
    [Tooltip("Squeal pitch: the clip is a 2.9 kHz disc squeal; a truck drum sings lower.")]
    [SerializeField] float squealPitch = 1f;
    [Tooltip("Each stop's squeal is up to this fraction higher or lower.")]
    [SerializeField] float squealPitchSpread = 0.06f;
    [SerializeField, Range(0f, 1f)] float absVolume = 0.32f;
    [SerializeField] float absPitch = 1f;
    [SerializeField, Range(0f, 1f)] float airReleaseVolume = 0.5f;
    [SerializeField, Range(0f, 1f)] float parkVolume = 0.6f;
    [SerializeField, Range(0f, 1f)] float parkReleaseVolume = 0.35f;

    BrakeSoundModel model;
    BrakeSoundModel.Events pending;
    float squeal, abs;

    /// <summary>The vehicle these brakes belong to.</summary>
    public VehicleDrive Drive => drive;
    /// <summary>Smoothed squeal level, 0..1 (tests, debug).</summary>
    public float Squeal => squeal;
    /// <summary>Smoothed ABS level, 0..1 (tests, debug).</summary>
    public float Abs => abs;
    /// <summary>One-shots played since the start (tests).</summary>
    public int OneShotsPlayed { get; private set; }
    /// <summary>The last one-shot played (tests).</summary>
    public AudioClip LastOneShot { get; private set; }

    void Awake()
    {
        bool ok = Guard.Assigned(this, car, nameof(car))
                & Guard.Assigned(this, drive, nameof(drive))
                & Guard.Assigned(this, squealSource, nameof(squealSource))
                & Guard.Assigned(this, absSource, nameof(absSource))
                & Guard.Assigned(this, oneShots, nameof(oneShots));
        if (ok) ok = Guard.Assigned(this, squealSource.clip, "squealSource.clip")
                   & Guard.Assigned(this, absSource.clip, "absSource.clip");
        if (!ok) { enabled = false; return; }

        BrakeSoundModel.Settings settings = kind == Kind.Truck ? BrakeSoundModel.Settings.Truck
                                          : kind == Kind.Motorcycle ? BrakeSoundModel.Settings.Motorcycle
                                          : BrakeSoundModel.Settings.Car;
        model = new BrakeSoundModel(settings, seed);
        foreach (AudioSource s in new[] { squealSource, absSource })
        {
            s.loop = true;
            s.playOnAwake = false;
            s.volume = 0f;
        }
        oneShots.loop = false;
        oneShots.playOnAwake = false;
    }

    void OnEnable()
    {
        if (model == null) return;
        squealSource.Play();
        absSource.Play();
    }

    void OnDisable()
    {
        if (squealSource != null) squealSource.Stop();
        if (absSource != null) absSource.Stop();
        pending = BrakeSoundModel.Events.None;
    }

    // Physics step: same decisions at 30 or 144 fps.
    void FixedUpdate()
    {
        pending |= model.Step(car.SpeedKmh, drive.BrakeEffort, drive.Handbrake, drive.AbsActive, Time.fixedDeltaTime);
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        bool paused = Time.timeScale <= 0f;
        float mute = paused ? 0f : 1f;

        // squeal rises over ~80 ms and dies a little slower (the pad lets go); ABS is quick both ways
        squeal = Mathf.Lerp(squeal, model.Squeal, 1f - Mathf.Exp(-(model.Squeal > squeal ? 12f : 8f) * dt));
        abs = Mathf.Lerp(abs, model.Abs, 1f - Mathf.Exp(-30f * dt));
        squealSource.volume = squealVolume * squeal * mute;
        squealSource.pitch = squealPitch * (1f + squealPitchSpread * model.SquealPitch) * Mathf.Lerp(0.97f, 1.03f, squeal);
        absSource.volume = absVolume * abs * mute;
        absSource.pitch = absPitch;

        if (pending == BrakeSoundModel.Events.None) return;
        BrakeSoundModel.Events ev = pending;
        pending = BrakeSoundModel.Events.None;
        if (paused) return;
        if ((ev & BrakeSoundModel.Events.AirRelease) != 0) Play(airRelease, airReleaseVolume * model.ReleaseStrength);
        if ((ev & BrakeSoundModel.Events.ParkSet) != 0) Play(parkSet, parkVolume);
        if ((ev & BrakeSoundModel.Events.ParkRelease) != 0) Play(parkRelease, parkReleaseVolume);
    }

    void Play(AudioClip clip, float volume)
    {
        if (clip == null || volume <= 0f) return;
        oneShots.PlayOneShot(clip, volume);
        OneShotsPlayed++;
        LastOneShot = clip;
    }
}
