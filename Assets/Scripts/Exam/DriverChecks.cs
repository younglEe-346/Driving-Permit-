using DrivingPermit.Rules;
using UnityEngine;

/// <summary>Turns the round 4 driver-habit rules on in the game, off in automated tests
/// unless a test asks for them (the older tests drive off with no belt or shoulder check).</summary>
public static class ExtraChecks
{
    public static bool ForceInTests;
    public static bool On => (!Application.isBatchMode || ForceInTests) && !DemoMode.Classic;
}

/// <summary>
/// Connects the driver-habit rules to the car: seatbelt (B), start check (exam only),
/// shoulder check before turns, headlights after dark. Feeds the free-look angle from the
/// camera into a <see cref="LookHistory"/> so a look over the shoulder (mouse or right stick,
/// any view) counts.
/// </summary>
[DefaultExecutionOrder(110)]
public class DriverChecks : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] CarInput input;
    [SerializeField] CarState car;
    [SerializeField] RoadSensor sensor;
    [SerializeField] Headlights headlights;
    [SerializeField] TurnSignals signals;
    [SerializeField] DayNightCycle dayNight;
    [SerializeField] CameraFollow cameraFollow;
    [SerializeField] AudioSource chime;

    readonly LookHistory looks = new LookHistory();
    StartCheckRule start;
    ShoulderCheckRule shoulder;
    HeadlightRule lightsRule;
    bool startActive;
    float chimeTimer;

    public static bool BeltOn { get; private set; }
    public LookHistory Looks => looks;
    public StartCheckRule StartRule => start;
    public ShoulderCheckRule Shoulder => shoulder;

    void Awake()
    {
        Guard.Present(this, runner, nameof(runner));
        Guard.Present(this, input, nameof(input));
        Guard.Present(this, car, nameof(car));
        Guard.Present(this, sensor, nameof(sensor));
        Guard.Present(this, headlights, nameof(headlights));
        Guard.Present(this, signals, nameof(signals));
        Guard.Present(this, dayNight, nameof(dayNight));
        Guard.Present(this, cameraFollow, nameof(cameraFollow));
        BeltOn = false;
        start = new StartCheckRule(looks);
        shoulder = new ShoulderCheckRule(looks);
        lightsRule = new HeadlightRule();
        shoulder.Reminder += OnReminder;
        if (chime == null)
        {
            chime = gameObject.AddComponent<AudioSource>();
            chime.playOnAwake = false;
            chime.spatialBlend = 0f;
            chime.volume = 0.35f;
            chime.clip = Beep(1320f, 0.18f);
        }
    }

    /// <summary>A short soft sine beep, made in code.</summary>
    public static AudioClip Beep(float hz, float seconds)
    {
        int rate = 44100, n = (int)(rate * seconds);
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            float env = Mathf.Min(1f, t * 200f) * Mathf.Min(1f, (seconds - t) * 40f);
            data[i] = Mathf.Sin(2f * Mathf.PI * hz * t) * 0.5f * env;
        }
        var clip = AudioClip.Create("beep" + hz, n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    void Start()
    {
        if (runner == null || !ExtraChecks.On) { enabled = false; return; }
        var mode = ModeDirector.Instance != null ? ModeDirector.Instance.Mode : GameSession.Mode.Exam;
        startActive = mode == GameSession.Mode.Exam;
        if (startActive)
        {
            runner.Register(start);
            DriverHud.Sticky(GameSession.T(
                "Before you go: belt <b>B</b> · left indicator <b>X</b> · look over your left shoulder (hold <b>right mouse</b>)",
                "Avant de partir : ceinture <b>B</b> · clignotant gauche <b>X</b> · regard par-dessus l'épaule gauche (<b>clic droit</b>)"));
        }
        if (mode != GameSession.Mode.Mission) runner.Register(shoulder);
        runner.Register(lightsRule);
    }

    void OnEnable()
    {
        if (input != null) input.BeltPressed += ToggleBelt;
        if (sensor != null) sensor.Entered += OnEntered;
    }

    void OnDisable()
    {
        if (input != null) input.BeltPressed -= ToggleBelt;
        if (sensor != null) sensor.Entered -= OnEntered;
    }

    public void ToggleBelt() => SetBelt(!BeltOn);

    public void SetBelt(bool on)
    {
        BeltOn = on;
        start.Belt = on;
        DriverHud.Hint(on ? GameSession.T("Seatbelt on", "Ceinture bouclée") : GameSession.T("Seatbelt off", "Ceinture détachée"), 1.5f);
    }

    void OnEntered(RoadMarker marker)
    {
        if (marker is TurnZone && car != null && car.Indicator != TurnSignal.Off) shoulder.TurnStarted(car.Indicator, runner.Snapshot());
    }

    void OnReminder(string text)
    {
        ExaminerVoice.Line("shoulder");
        runner.AddNote(text);
        DriverHud.Hint(GameSession.T(text, "Rappel : regardez par-dessus l'épaule avant de tourner"), 4f);
    }

    void FixedUpdate()
    {
        if (runner.IsFinished) return;
        float yaw = cameraFollow != null ? cameraFollow.Look.x : 0f;
        looks.Track(yaw, runner.Elapsed);
        bool dark = dayNight != null && dayNight.IsNight;
        lightsRule.Track(dark, headlights != null && headlights.IsOn, Time.fixedDeltaTime, runner.Snapshot());
        if (startActive && start.Judged) { startActive = false; DriverHud.Sticky(null); }
    }

    void Update()
    {
        if (DriverHud.Instance != null) DriverHud.Instance.BeltOn = BeltOn;
        // the belt chime, like a real car: beeps while moving unbelted
        if (car != null && !BeltOn && car.SpeedKmh > StartCheckRule.BeltSpeedKmh && chime != null)
        {
            chimeTimer -= Time.deltaTime;
            if (chimeTimer <= 0f) { chimeTimer = 1.2f; chime.Play(); }
        }
    }
}
