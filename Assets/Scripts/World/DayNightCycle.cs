using System;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Moves the sun across the sky and fades the sky, ambient light and fog between day and night.
/// One directional light does both jobs: at night it becomes a dim blue moon (no extra lights).
/// F8 (SessionInput.TimeSkipPressed) jumps the clock forward. Raises NightChanged when the
/// street lamps should switch; NightLights listens.
/// </summary>
public class DayNightCycle : MonoBehaviour
{
    [Header("References")]
    [SerializeField] Light sun;
    [SerializeField] SessionInput session;

    [Header("Clock")]
    [Range(0f, 24f)] [SerializeField] float startHour = 11f;
    [Tooltip("Real minutes for a whole 24 h day. 24 = one game hour per real minute. 0 = frozen.")]
    [SerializeField] float realMinutesPerDay = 24f;
    [Tooltip("Hours added by F8.")]
    [SerializeField] float skipHours = 3f;

    [Header("Sun and moon")]
    [SerializeField] float sunIntensity = 2f;
    [SerializeField] Color noonColor = new Color(1f, 0.96f, 0.9f);
    [SerializeField] Color lowSunColor = new Color(1f, 0.55f, 0.3f);
    [SerializeField] float moonIntensity = 0.25f;
    [SerializeField] Color moonColor = new Color(0.55f, 0.65f, 1f);

    [Header("Sky, ambient and fog")]
    [SerializeField] Color daySky = new Color(0.55f, 0.68f, 0.85f);
    [SerializeField] Color dayHorizon = new Color(0.62f, 0.64f, 0.62f);
    [SerializeField] Color dayGround = new Color(0.32f, 0.3f, 0.26f);
    [SerializeField] Color nightSky = new Color(0.05f, 0.07f, 0.14f);
    [SerializeField] Color nightHorizon = new Color(0.06f, 0.07f, 0.1f);
    [SerializeField] Color nightGround = new Color(0.03f, 0.03f, 0.04f);
    [SerializeField] Color dayFog = new Color(0.68f, 0.75f, 0.82f);
    [SerializeField] Color nightFog = new Color(0.04f, 0.05f, 0.09f);
    [SerializeField] float dayExposure = 1.3f;
    [SerializeField] float nightExposure = 0.08f;

    DayClock clock;
    Material sky;
    Material originalSky;
    bool? night;

    /// <summary>0 clear .. 1 rain clouds: softer, greyer light (set by WeatherSystem).</summary>
    public float Overcast { get; set; }

    public float Hours => clock?.Hours ?? startHour;
    public float Daylight => clock?.Daylight01 ?? 1f;
    public bool IsNight => night ?? false;

    /// <summary>true when night falls, false when day breaks. Also raised once at start.</summary>
    public event Action<bool> NightChanged;

    void Awake()
    {
        bool ok = Guard.Assigned(this, sun, nameof(sun))
                & Guard.Assigned(this, session, nameof(session));
        if (!ok) { enabled = false; return; }
        clock = new DayClock(startHour, realMinutesPerDay);

        // Work on a copy of the skybox so Play mode never edits the material asset.
        originalSky = RenderSettings.skybox;
        if (originalSky != null && originalSky.HasProperty("_Exposure"))
        {
            sky = new Material(originalSky);
            RenderSettings.skybox = sky;
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.sun = sun;
    }

    void OnEnable() { if (session != null) session.TimeSkipPressed += SkipForward; }

    void OnDisable()
    {
        if (session != null) session.TimeSkipPressed -= SkipForward;
        if (sky != null) RenderSettings.skybox = originalSky;
    }

    void Start() => Apply();

    void Update()
    {
        clock.Advance(Time.deltaTime);
        Apply();
    }

    static Color Grey(Color c, float k)
    {
        float g = c.grayscale * 0.9f;
        return Color.Lerp(c, new Color(g, g, g * 1.05f, c.a), k * 0.8f);
    }

    public void SkipForward() => Skip(skipHours);

    /// <summary>Jump the clock (also used by tests).</summary>
    public void Skip(float hours)
    {
        clock.Skip(hours);
        Apply();
    }

    void Apply()
    {
        float elevation = clock.SunElevationDeg;
        float day = clock.Daylight01;

        // Above the horizon: the sun. Below: the same light, flipped up as a dim moon.
        bool sunUp = elevation > 0f;
        float lightElevation = sunUp ? elevation : Mathf.Max(25f, -elevation);
        float azimuth = sunUp ? clock.SunAzimuthDeg : clock.SunAzimuthDeg - 180f;
        sun.transform.rotation = Quaternion.Euler(lightElevation, azimuth, 0f);

        float lowSun = 1f - Mathf.Clamp01(elevation / 25f);
        Color sunColor = Color.Lerp(noonColor, lowSunColor, lowSun);
        sun.color = Color.Lerp(moonColor, sunColor, day);
        sun.intensity = Mathf.Lerp(moonIntensity, sunIntensity, day);

        RenderSettings.ambientSkyColor = Color.Lerp(nightSky, daySky, day);
        RenderSettings.ambientEquatorColor = Color.Lerp(nightHorizon, Color.Lerp(dayHorizon, lowSunColor, lowSun * 0.3f), day);
        RenderSettings.ambientGroundColor = Color.Lerp(nightGround, dayGround, day);
        RenderSettings.fogColor = Color.Lerp(nightFog, dayFog, day);
        if (sky != null && sky.HasProperty("_GroundColor")) sky.SetColor("_GroundColor", RenderSettings.fogColor);   // open sky below the floating island
        if (sky != null) sky.SetFloat("_Exposure", Mathf.Lerp(nightExposure, dayExposure, day) * (1f - 0.45f * Overcast));
        if (Overcast > 0.001f)
        {
            // rain clouds: the sun is weaker and white-grey, the sky light flatter
            sun.intensity *= 1f - 0.6f * Overcast;
            sun.color = Color.Lerp(sun.color, new Color(0.78f, 0.8f, 0.84f), Overcast);
            RenderSettings.ambientSkyColor = Grey(RenderSettings.ambientSkyColor, Overcast);
            RenderSettings.ambientEquatorColor = Grey(RenderSettings.ambientEquatorColor, Overcast);
            RenderSettings.fogColor = Grey(RenderSettings.fogColor, Overcast);
        }

        bool isNight = clock.IsNight;
        if (night == isNight) return;
        night = isNight;
        NightChanged?.Invoke(isNight);
    }
}
