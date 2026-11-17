using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Tyre friction sounds, driven only by what the wheels do (<see cref="TyreSlipSound"/>):
/// a screech loop for sideways sliding and a low scrub loop for locked or spinning wheels.
/// Volume follows the amount of slip past the grip limit; pitch rises with slip and speed.
/// Cheap: 2 looping AudioSources that always play; only volume and pitch change (no allocation).
/// </summary>
[DisallowMultipleComponent]
public class TyreAudio : MonoBehaviour
{
    [Header("References")]
    [SerializeField] CarState car;
    [Tooltip("All the vehicle's WheelColliders.")]
    [SerializeField] WheelCollider[] wheels;
    [Tooltip("Loop: tyre screech (tyre_skid.wav).")]
    [SerializeField] AudioSource skidSource;
    [Tooltip("Loop: rubber scrub (tyre_scrub.wav).")]
    [SerializeField] AudioSource scrubSource;

    [Header("Slip thresholds (WheelHit values)")]
    [Tooltip("Sideways slip where the screech starts. Keep near the sideways friction 'Extremum Slip'.")]
    [SerializeField] float sideSlipStart = 0.12f;
    [SerializeField] float sideSlipFull = 0.45f;
    [Tooltip("Rolling slip where the scrub starts. Above the ABS limit (0.3), so ABS stops stay quiet.")]
    [SerializeField] float forwardSlipStart = 0.4f;
    [SerializeField] float forwardSlipFull = 0.95f;
    [Tooltip("Silent at or below this speed (km/h); full loudness from fullKmh.")]
    [SerializeField] float silentKmh = 4f;
    [SerializeField] float fullKmh = 30f;

    [Header("Mix")]
    [SerializeField, Range(0f, 1f)] float skidVolume = 0.55f;
    [SerializeField, Range(0f, 1f)] float scrubVolume = 0.5f;
    [Tooltip("Pitch of the screech at the threshold (x) and at full slip (y).")]
    [SerializeField] Vector2 skidPitch = new Vector2(0.92f, 1.12f);
    [Tooltip("Pitch of the scrub at standstill (x) and at 100 km/h (y).")]
    [SerializeField] Vector2 scrubPitch = new Vector2(0.75f, 1.25f);
    [Tooltip("How fast the sound follows new slip (per second): fast attack...")]
    [SerializeField] float attack = 25f;
    [Tooltip("...and a softer release, so it does not stutter.")]
    [SerializeField] float release = 8f;

    TyreSlipSound model;
    float skidTarget, scrubTarget, skid, scrub;

    /// <summary>Smoothed screech level, 0..1 (HUD).</summary>
    public float Skid => skid;
    /// <summary>Smoothed scrub level, 0..1 (HUD).</summary>
    public float Scrub => scrub;
    /// <summary>Unsmoothed screech level from the last physics step (tests).</summary>
    public float SkidTarget => skidTarget;
    /// <summary>Unsmoothed scrub level from the last physics step (tests).</summary>
    public float ScrubTarget => scrubTarget;

    void Awake()
    {
        bool ok = Guard.Assigned(this, car, nameof(car))
                & Guard.Assigned(this, skidSource, nameof(skidSource))
                & Guard.Assigned(this, scrubSource, nameof(scrubSource));
        if (ok) ok = Guard.Assigned(this, skidSource.clip, "skidSource.clip")
                   & Guard.Assigned(this, scrubSource.clip, "scrubSource.clip");
        if (wheels == null || wheels.Length == 0)
        {
            Debug.LogError($"[TyreAudio] on '{name}': field 'wheels' is empty in the Inspector.", this);
            ok = false;
        }
        if (!ok) { enabled = false; return; }

        model = new TyreSlipSound(sideSlipStart, sideSlipFull, forwardSlipStart, forwardSlipFull, silentKmh, fullKmh);
        foreach (AudioSource s in new[] { skidSource, scrubSource })
        {
            s.loop = true;
            s.playOnAwake = false;
            s.volume = 0f;
        }
    }

    void OnEnable()
    {
        if (model == null) return;     // Awake found a missing reference
        skidSource.Play();
        scrubSource.timeSamples = scrubSource.clip.samples / 3;   // the two loops never pulse together
        scrubSource.Play();
    }

    void OnDisable()
    {
        if (skidSource != null) skidSource.Stop();
        if (scrubSource != null) scrubSource.Stop();
    }

    // Physics step: read every tyre (same result at 30 or 144 fps).
    void FixedUpdate()
    {
        float speed = car.SpeedKmh;
        float maxSkid = 0f, sumSkid = 0f, maxScrub = 0f, sumScrub = 0f;
        foreach (WheelCollider w in wheels)
        {
            if (w == null || !w.GetGroundHit(out WheelHit hit)) continue;   // in the air: silent
            TyreSlipSound.Level l = model.Wheel(hit.sidewaysSlip, hit.forwardSlip, speed);
            maxSkid = Mathf.Max(maxSkid, l.Skid);
            sumSkid += l.Skid;
            maxScrub = Mathf.Max(maxScrub, l.Scrub);
            sumScrub += l.Scrub;
        }
        TyreSlipSound.Level all = TyreSlipSound.Mix(maxSkid, sumSkid, maxScrub, sumScrub, wheels.Length);
        skidTarget = all.Skid;
        scrubTarget = all.Scrub;
    }

    // Frame: smooth (fast attack, slower release; frame-rate independent) and apply.
    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        skid = Smooth(skid, skidTarget, dt);
        scrub = Smooth(scrub, scrubTarget, dt);

        float mute = Time.timeScale <= 0f ? 0f : 1f;          // report screen: silence
        skidSource.volume = skidVolume * skid * mute;
        scrubSource.volume = scrubVolume * scrub * mute;
        skidSource.pitch = Mathf.Lerp(skidPitch.x, skidPitch.y, skid);
        scrubSource.pitch = Mathf.Lerp(scrubPitch.x, scrubPitch.y, Mathf.Clamp01(car.SpeedKmh / 100f));
    }

    float Smooth(float current, float target, float dt)
    {
        float rate = target > current ? attack : release;
        return Mathf.Lerp(current, target, 1f - Mathf.Exp(-rate * dt));
    }
}
