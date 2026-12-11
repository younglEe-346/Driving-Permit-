using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Now and then a front tyre goes flat (exam: at most once, free drive: every few minutes; never
/// in missions or on the motorcycle). The car pulls to one side, thumps and grips less.
/// Stop safely and switch the hazard lights on (G): roadside help then changes the wheel.
/// Judged by <see cref="BreakdownRule"/>. Off in tests unless asked for.
/// </summary>
public class Breakdowns : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] CarState car;
    [SerializeField] Rigidbody body;
    [SerializeField] VehicleSwitcher switcher;
    [SerializeField] TurnSignals signals;
    [SerializeField] Vector2 examWindow = new Vector2(240f, 420f);
    [SerializeField] Vector2 freeEvery = new Vector2(360f, 560f);
    [SerializeField] float pullTorque = 900f;
    [SerializeField] float repairSeconds = 6f;

    public static bool AllowInTests;
    readonly BreakdownRule rule = new BreakdownRule();
    readonly System.Random random = new System.Random(11);
    WheelCollider flat;
    float origRadius, nextAt, handledFor, thump;
    WheelFrictionCurve origSide, origFwd;
    GameSession.Mode mode;
    bool usedInExam;
    AudioSource audioSource;

    public BreakdownRule Rule => rule;
    public bool IsFlat => flat != null;
    public int Repairs { get; private set; }

    void Awake()
    {
        Guard.Present(this, runner, nameof(runner));
        Guard.Present(this, car, nameof(car));
        Guard.Present(this, body, nameof(body));
        Guard.Present(this, switcher, nameof(switcher));
        Guard.Present(this, signals, nameof(signals));
    }

    void Start()
    {
        if (runner == null || car == null || body == null) { enabled = false; return; }
        mode = ModeDirector.Instance != null ? ModeDirector.Instance.Mode : GameSession.Mode.Exam;
        runner.Register(rule);
        if (mode == GameSession.Mode.Mission) { enabled = false; return; }
        nextAt = mode == GameSession.Mode.Exam ? Mathf.Lerp(examWindow.x, examWindow.y, (float)random.NextDouble())
                                               : Mathf.Lerp(freeEvery.x, freeEvery.y, (float)random.NextDouble());
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        audioSource.volume = 0.5f;
        audioSource.clip = DriverChecks.Beep(70f, 0.09f);
    }

    bool Allowed => ExtraChecks.On && GameSession.RoadEvents && (!Application.isBatchMode || AllowInTests);

    void Update()
    {
        if (runner.IsFinished) return;
        if (flat == null)
        {
            if (!Allowed || AllowInTests || (mode == GameSession.Mode.Exam && usedInExam)) return;
            nextAt -= Time.deltaTime;
            if (nextAt <= 0f)
            {
                if (car.SpeedKmh > 25f && switcher != null && switcher.Index != 2) StartFlat();
                else nextAt = 5f;                            // try again soon
            }
            return;
        }
        // the flapping tyre, faster with speed
        thump -= Time.deltaTime * Mathf.Clamp(car.SpeedKmh / 8f, 0f, 9f);
        if (thump <= 0f && car.SpeedKmh > 2f) { thump = 1f; audioSource.Play(); }
    }

    /// <summary>Makes a front tyre go flat now (tests and the self-test tour call it).</summary>
    public bool StartFlat()
    {
        if (flat != null || switcher == null || switcher.Drive == null) return false;
        WheelCollider[] wheels = switcher.Drive.GetComponentsInChildren<WheelCollider>();
        if (wheels.Length < 4) return false;
        flat = wheels[0];
        foreach (WheelCollider w in wheels)
            if (w.transform.localPosition.z > flat.transform.localPosition.z || (Mathf.Approximately(w.transform.localPosition.z, flat.transform.localPosition.z) && w.transform.localPosition.x > flat.transform.localPosition.x))
                flat = w;                                    // front right
        origRadius = flat.radius;
        origSide = flat.sidewaysFriction;
        origFwd = flat.forwardFriction;
        flat.radius = origRadius * 0.86f;
        ExaminerVoice.Line("flat_tyre", 0.6f);
        var s = origSide; s.stiffness *= 0.55f; flat.sidewaysFriction = s;
        var f = origFwd; f.stiffness *= 0.7f; flat.forwardFriction = f;
        usedInExam = true;
        handledFor = 0f;
        rule.Start();
        runner.AddNote("Flat tyre");
        DriverHud.Hint(GameSession.T("Flat tyre! Slow down, stop on the right, hazard lights on (<b>G</b>)",
                                     "Crevaison ! Ralentissez, arrêtez-vous à droite, warnings (<b>G</b>)"), 8f);
        return true;
    }

    void FixedUpdate()
    {
        if (flat == null || runner.IsFinished) return;
        rule.Track(signals != null && signals.Hazards, Time.fixedDeltaTime, runner.Snapshot());
        float v = Mathf.Clamp01(Mathf.Abs(car.ForwardSpeedKmh) / 60f);
        body.AddTorque(Vector3.up * pullTorque * v * Mathf.Sign(car.ForwardSpeedKmh), ForceMode.Force);   // pulls to the flat side (right)
        if (rule.Handled)
        {
            handledFor += Time.fixedDeltaTime;
            if (handledFor > 0.5f && handledFor - Time.fixedDeltaTime <= 0.5f)
                DriverHud.Hint(GameSession.T("Roadside help is changing the wheel...", "L'assistance change la roue..."), repairSeconds);
            if (handledFor > repairSeconds) Repair();
        }
    }

    public void Repair()
    {
        if (flat == null) return;
        flat.radius = origRadius;
        flat.sidewaysFriction = origSide;
        flat.forwardFriction = origFwd;
        flat = null;
        rule.End();
        Repairs++;
        nextAt = Mathf.Lerp(freeEvery.x, freeEvery.y, (float)random.NextDouble());
        DriverHud.Hint(GameSession.T("New wheel on. Hazards off, look, indicate and drive on",
                                     "Roue changée. Warnings éteints, regardez, clignotant, repartez"), 5f);
    }

    void OnDisable() { if (flat != null) Repair(); }
}
