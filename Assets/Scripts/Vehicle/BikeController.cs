using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Motorcycle physics on two WheelColliders (front steers and brakes, rear drives and brakes).
/// It rides like a bike, not like a car on two wheels:
///   * the steering keys ask for a LEAN; the bike rolls into it with inertia and the lean sets the
///     front-wheel angle of a balanced turn (<see cref="BikeLean"/>): at speed you lean a lot and
///     the bars barely move; at walking pace there is no lean and the bars turn directly;
///   * the bars push briefly the other way as a lean starts (countersteer, visual);
///   * the nose dips under braking and squats under throttle (fork and shock, visual);
///   * the rider tucks in at speed and hangs into the turn a little; puts a foot down when stopped;
///   * most of the braking is on the front wheel, engine braking on the rear only, ABS on both
///     wheels, and the rear wheel's spin is held in check under throttle (traction control).
///   * the tyres hold the line: the heading follows the path the front wheel draws, and the bike
///     does not slide sideways like a car on ice (tracking and side-grip assists);
///   * the keys are eased in, so a tap gives a small lean and holding gives a full one.
/// A game bike that could fall over would make the exam a balancing game, so the physics body is
/// kept upright by a roll stabiliser and only the model and rider lean.
/// </summary>
public class BikeController : VehicleDrive
{
    [Header("References")]
    [SerializeField] CarInput input;
    [SerializeField] WheelCollider frontWheel;
    [SerializeField] WheelCollider rearWheel;

    [Header("Visuals")]
    [Tooltip("Rotated about the ground contact line to lean the model and rider.")]
    [SerializeField] Transform leanPivot;
    [Tooltip("Steering head: fork, handlebar and front wheel turn with it (local Y = steering axis).")]
    [SerializeField] Transform steerPivot;
    [SerializeField] Transform frontWheelMesh;
    [SerializeField] Transform rearWheelMesh;
    [Tooltip("Optional: the rider's upper body, pivot at the pelvis. Tucks in at speed, hangs into turns.")]
    [SerializeField] Transform riderPivot;
    [Tooltip("The rider's left leg (pivot at the hip, shin parented to it): swings out to put a foot down when stopped. Rotation in the parent (lean pivot) axes.")]
    [SerializeField] Transform footDownLeg;
    [SerializeField] Vector3 footDownEuler = new Vector3(15f, 0f, -20f);

    [Header("Mass")]
    [Tooltip("Centre of mass in this object's space: low, between the wheels.")]
    [SerializeField] Vector3 centerOfMass = new Vector3(0f, -0.3f, -0.05f);

    [Header("Engine (rear wheel)")]
    [SerializeField] float motorTorque = 320f;
    [Tooltip("Walking-pace reverse so the bike can be parked (pushed back with the feet).")]
    [SerializeField] float reverseTorque = 60f;
    [SerializeField] float maxReverseKmh = 5f;
    [SerializeField] float directionSwitchKmh = 1f;

    [Header("Brakes")]
    [SerializeField] float frontBrakeTorque = 760f;
    [SerializeField] float rearBrakeTorque = 300f;
    [Tooltip("Engine braking off the throttle, rear wheel only (N·m).")]
    [SerializeField] float engineBrakeTorque = 70f;
    [Tooltip("Handbrake key = rear brake lever.")]
    [SerializeField] float handbrakeTorque = 500f;

    [Header("ABS")]
    [SerializeField] bool absEnabled = true;
    [SerializeField] float absSlipLimit = 0.3f;
    [SerializeField] float absReleaseSeconds = 0.06f;
    [Range(0f, 1f)] [SerializeField] float absReleaseFraction = 0.3f;
    [SerializeField] float absMinKmh = 6f;

    [Header("Traction control (rear wheel)")]
    [Tooltip("Rolling slip above which the throttle is cut back.")]
    [SerializeField] float tractionSlip = 0.25f;

    [Header("Steering: lean first, the lean sets the turn")]
    [Tooltip("Hard limit on the front wheel angle at low speed (deg).")]
    [SerializeField] float maxSteerAngle = 30f;
    [Tooltip("Hard limit at high speed (deg): a safety net, the lean model needs far less.")]
    [SerializeField] float minSteerAngle = 4f;
    [SerializeField] float lowSpeedKmh = 8f;
    [SerializeField] float highSpeedKmh = 70f;
    [SerializeField] float maxLeanDeg = 42f;
    [Tooltip("Speed from which the full lean is allowed (km/h).")]
    [SerializeField] float fullLeanKmh = 35f;
    [Tooltip("How fast the bike rolls into a lean (1/s).")]
    [SerializeField] float rollResponse = 7f;
    [Tooltip("Fastest roll, deg/s.")]
    [SerializeField] float maxRollRate = 90f;
    [Tooltip("Axle to axle (m); 0 = measured from the wheel colliders.")]
    [SerializeField] float wheelbase = 0f;

    [Header("Feel")]
    [Tooltip("How fast the steering keys ease in / back to centre (per second).")]
    [SerializeField] float steerRiseRate = 3.5f, steerReturnRate = 6f;
    [Tooltip("How firmly the heading follows the front wheel's path (1/s). 0 = off.")]
    [SerializeField] float trackingGain = 5f;
    [Tooltip("How quickly a sideways slide is caught (1/s). 0 = off.")]
    [SerializeField] float sideGrip = 3f;

    [Header("Balance")]
    [Tooltip("How hard the body is pulled back upright (1/s²).")]
    [SerializeField] float uprightStiffness = 120f;
    [Tooltip("Damping of the roll rate (1/s).")]
    [SerializeField] float uprightDamping = 18f;
    [SerializeField] float footDownKmh = 3f;

    [Header("Suspension and rider (visual)")]
    [Tooltip("Nose-down pitch per m/s² of braking (deg); squat under throttle is half of it.")]
    [SerializeField] float pitchPerAccel = 0.6f;
    [SerializeField] float maxDiveDeg = 4f;
    [Tooltip("Rider leans forward this much at high speed (deg).")]
    [SerializeField] float tuckDeg = 9f;
    [Tooltip("Rider hangs into the turn: extra roll per degree of bike lean.")]
    [SerializeField] float hangIn = 0.18f;

    const float Deadzone = 0.05f;
    const float MsToKmh = 3.6f;

    Rigidbody rb;
    SteeringLimit steering;
    BikeLean leanModel;
    AbsChannel absFront, absRear;
    float steerAngle, barAngle, lean, spinFront, spinRear, foot, pitch, accel, lastSpeed, tuck;
    Quaternion steerRest, frontRest, rearRest, legRest, riderRest;
    bool isBraking, isReversing, absActive;
    float engineLoad, steerLimit, brakeEffort, steerIn;

    public override bool IsBraking => isBraking;
    public override float BrakeEffort => brakeEffort;
    public override bool Handbrake => input != null && input.Handbrake;
    public override bool IsReversing => isReversing;
    public override float EngineLoad => engineLoad;
    public override bool AbsActive => absActive;
    public override int AbsPulses => (absFront?.Pulses ?? 0) + (absRear?.Pulses ?? 0);
    public override float SteerLimit => steerLimit;
    public override float SteerAngle => steerAngle;
    /// <summary>Visual lean, degrees (positive = leaning right).</summary>
    public override float LeanDegrees => lean;
    /// <summary>Handlebar angle shown, degrees (includes the countersteer push).</summary>
    public float BarAngle => barAngle;
    /// <summary>Visual pitch, degrees (positive = nose down under braking).</summary>
    public float PitchDegrees => pitch;
    /// <summary>Physical roll of the body, degrees (the stabiliser keeps it near 0).</summary>
    /// <summary>Sideways sliding speed, m/s (the side-grip assist keeps it small).</summary>
    public float SideSlip => rb != null ? Vector3.Dot(rb.linearVelocity, rb.transform.right) : 0f;
    public float BodyRollDegrees => Mathf.DeltaAngle(0f, rb != null ? rb.rotation.eulerAngles.z : 0f);

    void Awake()
    {
        rb = GetComponentInParent<Rigidbody>();
        bool ok = Guard.Assigned(this, input, nameof(input))
                & Guard.Assigned(this, frontWheel, nameof(frontWheel))
                & Guard.Assigned(this, rearWheel, nameof(rearWheel))
                & Guard.Assigned(this, leanPivot, nameof(leanPivot))
                & Guard.Assigned(this, steerPivot, nameof(steerPivot));
        if (!ok) { enabled = false; return; }
        steering = new SteeringLimit(lowSpeedKmh, highSpeedKmh, maxSteerAngle, minSteerAngle);
        float l = wheelbase > 0f ? wheelbase
                : Vector3.Distance(frontWheel.transform.position, rearWheel.transform.position);
        leanModel = new BikeLean(maxLeanDeg, Mathf.Max(l, 0.8f), maxSteerAngle, 6f, fullLeanKmh, rollResponse, maxRollRate);
        absFront = new AbsChannel(absSlipLimit, absReleaseSeconds, absReleaseFraction, absMinKmh);
        absRear = new AbsChannel(absSlipLimit, absReleaseSeconds, absReleaseFraction, absMinKmh);
        steerRest = steerPivot.localRotation;
        if (frontWheelMesh != null) frontRest = frontWheelMesh.localRotation;
        if (rearWheelMesh != null) rearRest = rearWheelMesh.localRotation;
        if (footDownLeg != null) legRest = footDownLeg.localRotation;
        if (riderPivot != null) riderRest = riderPivot.localRotation;
    }

    void OnEnable()
    {
        if (rb == null) rb = GetComponentInParent<Rigidbody>();
        rb.centerOfMass = rb.transform.InverseTransformPoint(transform.TransformPoint(centerOfMass));
        lean = pitch = accel = steerIn = 0f;
        lastSpeed = 0f;
        leanModel?.Reset();
    }

    void FixedUpdate()
    {
        float forwardKmh = Vector3.Dot(rb.linearVelocity, rb.transform.forward) * MsToKmh;
        Steer(forwardKmh);
        Pedals(forwardKmh);
        Balance();
        Track(forwardKmh);

        // longitudinal acceleration, smoothed (for the fork dive / squat)
        float dt = Time.fixedDeltaTime;
        float v = forwardKmh / MsToKmh;
        accel = Mathf.Lerp(accel, (v - lastSpeed) / dt, 1f - Mathf.Exp(-8f * dt));
        lastSpeed = v;
    }

    void Steer(float forwardKmh)
    {
        float speedKmh = Mathf.Abs(forwardKmh);
        steerLimit = steering.MaxAngle(speedKmh);
        // reversing (pushing it back with the feet): just turn the bars
        // keys ease in (a tap = a small lean) and come back to centre a bit faster
        float raw = Mathf.Clamp(input.Steer, -1f, 1f);
        float rate = Mathf.Abs(raw) > Mathf.Abs(steerIn) && Mathf.Sign(raw) == Mathf.Sign(steerIn) || steerIn == 0f
                   ? steerRiseRate : steerReturnRate;
        steerIn = Mathf.MoveTowards(steerIn, raw, rate * Time.fixedDeltaTime);
        float input01 = steerIn;
        leanModel.Step(forwardKmh < -1f ? 0f : input01, speedKmh, Time.fixedDeltaTime);
        float wanted = forwardKmh < -1f ? input01 * maxSteerAngle : leanModel.Steer;
        steerAngle = Mathf.Clamp(wanted, -steerLimit, steerLimit);
        barAngle = forwardKmh < -1f ? steerAngle : Mathf.Clamp(leanModel.BarAngle, -maxSteerAngle, maxSteerAngle);
        frontWheel.steerAngle = steerAngle;
    }

    void Pedals(float forwardKmh)
    {
        float gas = input.Throttle, pedal = input.Brake;
        float drive = 0f, brake = 0f;
        bool footBrake = false;
        if (pedal > Deadzone && forwardKmh > directionSwitchKmh) { brake = pedal; footBrake = true; }
        else if (gas > Deadzone && forwardKmh < -directionSwitchKmh) { brake = gas; footBrake = true; }
        else if (gas > Deadzone)
        {
            drive = motorTorque * gas;
            // traction control: a spinning rear wheel gets less torque (and the slide is caught)
            float spin = Slip(rearWheel);
            if (spin > tractionSlip) drive *= Mathf.Clamp01(1f - (spin - tractionSlip) * 4f);
        }
        else if (pedal > Deadzone) drive = forwardKmh > -maxReverseKmh ? -reverseTorque * pedal : 0f;

        isBraking = footBrake;
        brakeEffort = footBrake ? Mathf.Clamp01(brake) : 0f;
        isReversing = drive < 0f || (forwardKmh < -directionSwitchKmh && gas <= Deadzone);
        engineLoad = drive > 0f ? drive / motorTorque : drive < 0f ? 0.2f : 0f;
        rearWheel.motorTorque = drive;

        float speed = Mathf.Abs(forwardKmh), dt = Time.fixedDeltaTime;
        float front = footBrake ? frontBrakeTorque * brake : 0f;
        float rear = footBrake ? rearBrakeTorque * brake : (drive == 0f ? engineBrakeTorque : 0f);
        if (absEnabled)
        {
            float f = absFront.Torque(footBrake ? front : 0f, Slip(frontWheel), speed, dt);
            float r = absRear.Torque(footBrake ? rear : 0f, Slip(rearWheel), speed, dt);
            if (footBrake) { front = f; rear = r; }
            absActive = absFront.Active || absRear.Active;
        }
        if (input.Handbrake) rear = Mathf.Max(rear, handbrakeTorque);
        frontWheel.brakeTorque = front;
        rearWheel.brakeTorque = rear;
    }

    static float Slip(WheelCollider w) => w.GetGroundHit(out WheelHit hit) ? hit.forwardSlip : 0f;

    /// <summary>
    /// Tyres on a bike hold their line: the heading turns at the rate the front wheel's angle
    /// gives (v·tan δ / L), and sideways sliding dies out quickly. Both only while both wheels
    /// touch the road, so a jump or a kerb hit still feels free.
    /// </summary>
    void Track(float forwardKmh)
    {
        if (!frontWheel.isGrounded || !rearWheel.isGrounded) return;
        float v = forwardKmh / MsToKmh;
        if (Mathf.Abs(v) < 0.5f) return;
        float wb = leanModel != null ? Vector3.Distance(frontWheel.transform.position, rearWheel.transform.position) : 1.4f;
        float wantedYaw = v * Mathf.Tan(steerAngle * Mathf.Deg2Rad) / Mathf.Max(wb, 0.8f);
        float yaw = Vector3.Dot(rb.angularVelocity, rb.transform.up);
        float fade = Mathf.Clamp01((Mathf.Abs(v) - 0.5f) / 2f);
        if (trackingGain > 0f)
            rb.AddTorque(rb.transform.up * ((wantedYaw - yaw) * trackingGain * fade), ForceMode.Acceleration);
        if (sideGrip > 0f)
        {
            float side = Vector3.Dot(rb.linearVelocity, rb.transform.right);
            rb.AddForce(-rb.transform.right * (side * sideGrip * fade), ForceMode.Acceleration);
        }
    }

    /// <summary>Keep the physics body upright (it can never fall over).</summary>
    void Balance()
    {
        Vector3 fwd = rb.transform.forward;
        // Roll = angle between the body's up and the vertical plane through its forward axis.
        Vector3 up = rb.transform.up;
        Vector3 flatRight = Vector3.Cross(Vector3.up, fwd).normalized;
        float roll = Mathf.Asin(Mathf.Clamp(Vector3.Dot(up, flatRight), -1f, 1f));   // radians, + = leaning right
        float rollRate = Vector3.Dot(rb.angularVelocity, fwd);                       // + = rolling left
        float accel = uprightStiffness * roll - uprightDamping * rollRate;           // about +forward (rolls left)
        rb.AddTorque(fwd * accel, ForceMode.Acceleration);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        float v = Vector3.Dot(rb.linearVelocity, rb.transform.forward);
        float speedKmh = Mathf.Abs(v) * MsToKmh;
        // the model's lean (it already has roll inertia); a light smoothing hides the physics step
        lean = Mathf.Lerp(lean, leanModel.Lean, 1f - Mathf.Exp(-25f * dt));
        // fork dive under braking, a little squat under throttle
        float wantedPitch = accel < 0f ? Mathf.Min(-accel * pitchPerAccel, maxDiveDeg)
                                       : -Mathf.Min(accel * pitchPerAccel * 0.5f, maxDiveDeg * 0.5f);
        if (speedKmh < 1f) wantedPitch = 0f;
        pitch = Mathf.Lerp(pitch, wantedPitch, 1f - Mathf.Exp(-6f * dt));
        leanPivot.localRotation = Quaternion.Euler(pitch, 0f, -lean);     // + lean = top to the right

        steerPivot.localRotation = steerRest * Quaternion.Euler(0f, barAngle, 0f);

        if (riderPivot != null)
        {
            // tuck in at speed (and a little more under hard throttle), hang into the turn
            float wantedTuck = tuckDeg * Mathf.Clamp01((speedKmh - 25f) / 55f) + Mathf.Clamp(accel, 0f, 3f);
            tuck = Mathf.Lerp(tuck, wantedTuck, 1f - Mathf.Exp(-3f * dt));
            riderPivot.localRotation = Quaternion.Euler(tuck, 0f, -lean * hangIn) * riderRest;
        }
        spinFront = (spinFront + frontWheel.rpm * 6f * dt) % 360f;
        spinRear = (spinRear + rearWheel.rpm * 6f * dt) % 360f;
        if (frontWheelMesh != null) frontWheelMesh.localRotation = Quaternion.Euler(spinFront, 0f, 0f) * frontRest;
        if (rearWheelMesh != null) rearWheelMesh.localRotation = Quaternion.Euler(spinRear, 0f, 0f) * rearRest;

        if (footDownLeg != null)
        {
            bool down = Mathf.Abs(v) * MsToKmh < footDownKmh;
            foot = Mathf.MoveTowards(foot, down ? 1f : 0f, 3f * dt);
            footDownLeg.localRotation = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(footDownEuler), foot) * legRest;
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawSphere(transform.TransformPoint(centerOfMass), 0.08f);
    }
}
