using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Drives the car through its four WheelColliders: motor torque, brakes, handbrake, steering.
/// Reads input from CarInput; all physics runs in FixedUpdate (frame-rate proof).
/// S / brake pedal: brakes while moving forward, reverses once (almost) stopped.
/// Steering lock shrinks with speed (<see cref="SteeringLimit"/>); every wheel has ABS
/// (<see cref="AbsChannel"/>). Centre of mass and anti-roll bars: <see cref="VehicleStability"/>.
/// </summary>
public class CarController : VehicleDrive
{
    [Header("References")]
    [SerializeField] CarInput input;

    [Header("Wheel Colliders")]
    [SerializeField] WheelCollider wheelFL;
    [SerializeField] WheelCollider wheelFR;
    [SerializeField] WheelCollider wheelRL;
    [SerializeField] WheelCollider wheelRR;

    [Header("Engine (rear-wheel drive)")]
    [SerializeField] float motorTorque = 800f;
    [SerializeField] float reverseTorque = 500f;
    [Tooltip("Below this |speed| the brake pedal switches to reverse (and throttle stops braking).")]
    [SerializeField] float directionSwitchKmh = 1f;

    [Header("Brakes")]
    [Tooltip("Front wheel brake torque at full pedal (N·m).")]
    [SerializeField] float brakeTorque = 1500f;
    [Tooltip("Rear brakes = front x this. Real cars brake more at the front (about 0.6).")]
    [Range(0.2f, 1f)] [SerializeField] float rearBrakeBias = 0.6f;
    [SerializeField] float idleBrakeTorque = 150f;
    [SerializeField] float handbrakeTorque = 3000f;

    [Header("ABS")]
    [SerializeField] bool absEnabled = true;
    [Tooltip("Rolling slip (WheelHit.forwardSlip) above which the wheel is about to lock.")]
    [SerializeField] float absSlipLimit = 0.3f;
    [Tooltip("How long one release lasts (s).")]
    [SerializeField] float absReleaseSeconds = 0.06f;
    [Tooltip("Brake kept during a release, 0..1.")]
    [Range(0f, 1f)] [SerializeField] float absReleaseFraction = 0.3f;
    [Tooltip("Below this speed ABS is off, so the car can stop and hold.")]
    [SerializeField] float absMinKmh = 6f;

    [Header("Steering (speed-dependent)")]
    [Tooltip("Full lock (deg) up to lowSpeedKmh.")]
    [SerializeField] float maxSteerAngle = 32f;
    [Tooltip("Lock (deg) at highSpeedKmh and above.")]
    [SerializeField] float minSteerAngle = 6f;
    [SerializeField] float lowSpeedKmh = 10f;
    [SerializeField] float highSpeedKmh = 80f;
    [Tooltip("How fast the wheels turn, degrees per second.")]
    [SerializeField] float steerSpeed = 120f;

    [Header("Manual gearbox (menu: Settings > Gearbox)")]
    [SerializeField] float enginePeakTorque = 165f;

    const float Deadzone = 0.05f;
    const float MsToKmh = 3.6f;

    Rigidbody rb;
    float steerAngle;
    SteeringLimit steering;
    WheelCollider[] all;
    AbsChannel[] abs;

    /// <summary>True while the foot brake slows the car (brake lamps). The handbrake does not count.</summary>
    public override bool IsBraking => isBraking;

    /// <summary>True while the car is in reverse: driving backwards or rolling backwards (reverse lamps).</summary>
    public override bool IsReversing => isReversing;

    /// <summary>How hard the engine pushes, 0..1 (engine sound).</summary>
    public override float EngineLoad => engineLoad;

    public override float BrakeEffort => brakeEffort;
    public override bool Handbrake => input != null && input.Handbrake;

    /// <summary>True while ABS is releasing at least one wheel (HUD lamp).</summary>
    public override bool AbsActive => absActive;

    /// <summary>ABS releases since the start, all wheels.</summary>
    public override int AbsPulses { get { int n = 0; if (abs != null) foreach (AbsChannel c in abs) n += c.Pulses; return n; } }

    /// <summary>Steering lock allowed right now (degrees).</summary>
    public override float SteerLimit => steerLimit;
    public override float SteerAngle => steerAngle;

    bool isBraking, isReversing, absActive, brakeHold;
    ManualGearbox gearbox;

    /// <summary>The manual gearbox when it is switched on in the settings, else null.</summary>
    public ManualGearbox Gearbox => GameSession.ManualGears ? gearbox : null;

    void OnEnable()
    {
        if (input == null) return;
        input.GearUpPressed += GearUp;
        input.GearDownPressed += GearDown;
    }

    void OnDisable()
    {
        if (input == null) return;
        input.GearUpPressed -= GearUp;
        input.GearDownPressed -= GearDown;
    }

    void GearUp() { if (GameSession.ManualGears && gearbox != null && !gearbox.Shift(+1, input.Clutch)) GrindHint(); }
    void GearDown() { if (GameSession.ManualGears && gearbox != null && !gearbox.Shift(-1, input.Clutch)) GrindHint(); }
    static void GrindHint() => DriverHud.Hint(GameSession.T("Press the clutch (Left Shift) to change gear", "Débrayez (Maj gauche) pour changer de vitesse"), 2.5f);

    void Update()
    {
        if (DriverHud.Instance == null || !isActiveAndEnabled) return;
        bool manual = GameSession.ManualGears && gearbox != null;
        DriverHud.Instance.Manual = manual;
        DriverHud.Instance.Gear = manual ? ManualGearbox.GearName(gearbox.Gear) : "D";
        DriverHud.Instance.EngineOff = manual && !gearbox.Running;
    }
    float engineLoad, steerLimit, brakeEffort;

    void Awake()
    {
        rb = GetComponentInParent<Rigidbody>();      // on the car root, or above a truck kit

        bool ok = Guard.Assigned(this, input, nameof(input))
                & Guard.Assigned(this, wheelFL, nameof(wheelFL))
                & Guard.Assigned(this, wheelFR, nameof(wheelFR))
                & Guard.Assigned(this, wheelRL, nameof(wheelRL))
                & Guard.Assigned(this, wheelRR, nameof(wheelRR));
        if (!ok) { enabled = false; return; }

        steering = new SteeringLimit(lowSpeedKmh, highSpeedKmh, maxSteerAngle, minSteerAngle);
        gearbox = new ManualGearbox(enginePeakTorque * (motorTorque / 800f), wheelRL.radius);
        gearbox.Stalled += () => DriverHud.Hint(GameSession.T("Stalled! Press the clutch (Left Shift) to restart", "Calé ! Appuyez sur l'embrayage (Maj gauche)"), 3f);
        all = new[] { wheelFL, wheelFR, wheelRL, wheelRR };
        abs = new AbsChannel[4];
        for (int i = 0; i < 4; i++) abs[i] = new AbsChannel(absSlipLimit, absReleaseSeconds, absReleaseFraction, absMinKmh);
    }

    void FixedUpdate()
    {
        float forwardKmh = Vector3.Dot(rb.linearVelocity, transform.forward) * MsToKmh;
        ApplySteering(Mathf.Abs(forwardKmh));
        if (GameSession.ManualGears) ApplyManual(forwardKmh);
        else ApplyPedals(forwardKmh);
    }

    void ApplySteering(float speedKmh)
    {
        float limit = steering.MaxAngle(speedKmh);
        steerLimit = limit;
        float target = Mathf.Clamp(input.Steer, -1f, 1f) * limit;
        steerAngle = Mathf.MoveTowards(steerAngle, target, steerSpeed * Time.fixedDeltaTime);

        wheelFL.steerAngle = steerAngle;
        wheelFR.steerAngle = steerAngle;
    }

    /// <summary>Manual: the gearbox drives the rear wheels; the brake pedal only brakes (reverse is the R gear).</summary>
    void ApplyManual(float forwardKmh)
    {
        float gas = input.Throttle, pedal = input.Brake;
        gearbox.Step(forwardKmh / MsToKmh, gas, input.Clutch, Time.fixedDeltaTime);
        float drive = gearbox.WheelTorque * 0.5f;                  // per driven wheel
        bool footBrake = pedal > Deadzone;
        float brake = footBrake ? brakeTorque * pedal : 0f;
        float slope = Vector3.Dot(transform.forward, Vector3.up);
        if (Mathf.Abs(slope) > 0.04f && rb.IsSleeping()) rb.WakeUp();
        isBraking = footBrake && Mathf.Abs(forwardKmh) > directionSwitchKmh;
        brakeEffort = isBraking ? pedal : 0f;
        isReversing = gearbox.Gear == ManualGearbox.Reverse;
        engineLoad = gearbox.Running ? Mathf.Max(gas, gearbox.Rpm / ManualGearbox.RedlineRpm * 0.3f) : 0f;
        float torque = drive == 0f && Mathf.Abs(slope) > 0.04f && !footBrake && !input.Handbrake ? -0.01f * Mathf.Sign(slope) : drive;
        wheelRL.motorTorque = torque;
        wheelRR.motorTorque = torque;
        for (int i = 0; i < 4; i++)
        {
            float wanted = i < 2 ? brake : brake * rearBrakeBias;
            if (i >= 2 && input.Handbrake) wanted = Mathf.Max(wanted, handbrakeTorque);
            all[i].brakeTorque = wanted;
        }
        absActive = false;
    }

    void ApplyPedals(float forwardKmh)
    {
        float gas = input.Throttle;
        float pedal = input.Brake;

        float drive = 0f;
        float brake = 0f;
        bool footBrake = false;
        // On a slope (the test ground hill) the car rolls if nothing holds it, and a brake pedal
        // that stopped the car keeps holding it until it is let go (no surprise reverse).
        float slope = Vector3.Dot(transform.forward, Vector3.up);
        bool onSlope = Mathf.Abs(slope) > 0.04f;
        if (pedal <= Deadzone) brakeHold = false;
        if (onSlope && rb.IsSleeping()) rb.WakeUp();         // a parked body sleeps and would never roll

        if (pedal > Deadzone && forwardKmh > directionSwitchKmh)
        {
            brake = brakeTorque * pedal;                       // moving forward: brake
            footBrake = true;
            brakeHold = onSlope;
        }
        else if (pedal > Deadzone && brakeHold)
        {
            brake = brakeTorque * pedal;                       // stopped on the hill: hold
            footBrake = true;
        }
        else if (gas > Deadzone && forwardKmh < -directionSwitchKmh)
        {
            brake = brakeTorque * gas;                         // rolling backward: throttle brakes first
            footBrake = true;
        }
        else if (gas > Deadzone)
            drive = motorTorque * gas;                         // forward
        else if (pedal > Deadzone)
            drive = -reverseTorque * pedal;                    // stopped: reverse
        else
            brake = idleBrakeTorque * Mathf.Clamp01(1f - Mathf.Abs(slope) / 0.05f);   // no input: engine braking / hold (none on a hill)

        isBraking = footBrake;
        brakeEffort = footBrake ? brake / brakeTorque : 0f;
        isReversing = drive < 0f || (forwardKmh < -directionSwitchKmh && gas <= Deadzone);
        engineLoad = drive > 0f ? drive / motorTorque : drive < 0f ? -drive / reverseTorque : 0f;

        // PhysX keeps a resting wheel stuck even on a slope; a tiny torque lets it roll free
        float torque = drive == 0f && onSlope && brake < 1f && !input.Handbrake ? -0.01f * Mathf.Sign(slope) : drive;
        wheelRL.motorTorque = torque;
        wheelRR.motorTorque = torque;

        float rear = footBrake ? brake * rearBrakeBias : brake;
        float speed = Mathf.Abs(forwardKmh);
        float dt = Time.fixedDeltaTime;
        bool releasing = false;
        for (int i = 0; i < 4; i++)
        {
            float wanted = i < 2 ? brake : rear;
            if (absEnabled)
            {
                // Called every step (0 when not braking) so a pulse never carries over to the next stop.
                float slip = all[i].GetGroundHit(out WheelHit hit) ? hit.forwardSlip : 0f;
                float limited = abs[i].Torque(footBrake ? wanted : 0f, slip, speed, dt);
                if (footBrake) wanted = limited;
                releasing |= abs[i].Active;
            }
            // The handbrake locks the rear wheels on purpose: no ABS on it.
            if (i >= 2 && input.Handbrake) wanted = Mathf.Max(wanted, handbrakeTorque);
            all[i].brakeTorque = wanted;
        }
        absActive = releasing;
    }
}
