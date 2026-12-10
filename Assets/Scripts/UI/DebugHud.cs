using TMPro;
using UnityEngine;

/// <summary>
/// Testing readouts: real FPS vs target, odometer, and a trip meter (F4 resets it) whose
/// average speed = distance / time must match the speedometer when driving steadily.
/// </summary>
public class DebugHud : MonoBehaviour
{
    [SerializeField] CarState car;
    [SerializeField] SessionInput session;
    [SerializeField] TextMeshProUGUI label;
    [Tooltip("Optional: shows the time of day.")]
    [SerializeField] DayNightCycle dayNight;
    [Tooltip("Optional: shows the graphics tier (LOW / MEDIUM / HIGH, AUTO or fixed).")]
    [SerializeField] GraphicsQuality graphics;
    [Tooltip("Optional: shows ABS, steering lock and body roll.")]
    [SerializeField] VehicleDrive controller;
    [SerializeField] VehicleStability stability;
    [Tooltip("Optional: shows the tyre skid and scrub levels.")]
    [SerializeField] TyreAudio tyres;
    [Tooltip("Optional: when set, the read-outs follow the vehicle being driven (car, truck, motorcycle).")]
    [SerializeField] VehicleSwitcher switcher;
    [SerializeField] float refreshSeconds = 0.25f;

    float tripStartOdo;
    float tripStartTime;
    float refreshIn;
    int frames;
    float frameTime;

    void Awake()
    {
        bool ok = Guard.Assigned(this, car, nameof(car))
                & Guard.Assigned(this, session, nameof(session))
                & Guard.Assigned(this, label, nameof(label));
        if (!ok) enabled = false;
    }

    void OnEnable() => session.TripResetPressed += ResetTrip;
    void OnDisable() { if (session != null) session.TripResetPressed -= ResetTrip; }
    void Start() => ResetTrip();

    void ResetTrip()
    {
        tripStartOdo = car.OdometerMetres;
        tripStartTime = Time.time;
    }

    void Update()
    {
        frames++;
        frameTime += Time.unscaledDeltaTime;
        refreshIn -= Time.unscaledDeltaTime;
        if (refreshIn > 0f) return;
        refreshIn = refreshSeconds;

        float fps = frameTime > 0f ? frames / frameTime : 0f;
        frames = 0;
        frameTime = 0f;

        float tripMetres = car.OdometerMetres - tripStartOdo;
        float tripSeconds = Time.time - tripStartTime;
        float avgKmh = tripSeconds > 0.01f ? tripMetres / tripSeconds * 3.6f : 0f;
        string target = Application.targetFrameRate > 0 ? Application.targetFrameRate.ToString() : "free";

        // the demo video is recorded slower than real time, so its frame counter would mislead
        label.text = (DemoMode.On ? "" : $"FPS {fps:0} (target {target})   ") + $"ODO {car.OdometerMetres:0} m\n" +
                     $"TRIP [F4] {tripMetres:0.0} m / {tripSeconds:0.0} s = {avgKmh:0.0} km/h";
        if (dayNight != null)
        {
            int h = (int)dayNight.Hours, m = (int)((dayNight.Hours - h) * 60f);
            label.text += $"\nTIME [F8] {h:00}:{m:00} {(dayNight.IsNight ? "NIGHT" : "DAY")}";
        }
        if (graphics != null)
            label.text += $"   GFX [F9] {graphics.Tier.ToString().ToUpperInvariant()}{(graphics.Auto ? " AUTO" : "")}";
        VehicleDrive drive = controller;
        VehicleStability roll = stability;
        TyreAudio tyreSound = tyres;
        if (switcher != null && switcher.Current != null)
        {
            drive = switcher.Drive;
            roll = switcher.Current.stability;
            tyreSound = switcher.Current.tyres;
            label.text += $"\nVEHICLE [V] {switcher.VehicleName.ToUpperInvariant()}";
            if (drive is BikeController bike) label.text += $"   LEAN {bike.LeanDegrees:0} deg";
        }
        if (drive != null)
            label.text += $"\nSTEER max {drive.SteerLimit:0} deg   ABS {(drive.AbsActive ? "<color=#ffb000>ACTIVE</color>" : "ready")} ({drive.AbsPulses})";
        if (roll != null) label.text += $"   ROLL {roll.RollDegrees:0.0} deg";
        if (tyreSound != null) label.text += $"   TYRES skid {tyreSound.Skid:0.00} scrub {tyreSound.Scrub:0.00}";
    }
}
