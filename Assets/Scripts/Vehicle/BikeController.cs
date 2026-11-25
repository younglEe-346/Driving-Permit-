using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Motorcycle physics on two WheelColliders (front steers and brakes, rear drives and brakes).
/// A real bike stays up because the rider steers under it; a game bike that may fall over would
/// make the driving exam a balancing game. So, like most driving games:
///   * the physics body is kept upright by a roll stabiliser (angular acceleration towards 0 deg
///     roll, with damping), so it can never tip over, and the centre of mass is low;
///   * the model and the rider lean visually into the turn by the angle a real bike needs:
///     lean = atan(speed x yaw rate / g);
///   * speed-dependent steering (SteeringLimit) and ABS on both wheels (AbsChannel) as on the car;
///   * the rider puts a foot down when the bike stops.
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
    [SerializeField] float frontBrakeTorque = 700f;
    [SerializeField] float rearBrakeTorque = 350f;
    [SerializeField] float idleBrakeTorque = 25f;
    [Tooltip("Handbrake key = rear brake lever.")]
    [SerializeField] float handbrakeTorque = 500f;

    [Header("ABS")]
    [SerializeField] bool absEnabled = true;
    [SerializeField] float absSlipLimit = 0.3f;
    [SerializeField] float absReleaseSeconds = 0.06f;
    [Range(0f, 1f)] [SerializeField] float absReleaseFraction = 0.3f;
    [SerializeField] float absMinKmh = 6f;

    [Header("Steering (speed-dependent)")]
    [SerializeField] float maxSteerAngle = 30f;
    [SerializeField] float minSteerAngle = 4f;
    [SerializeField] float lowSpeedKmh = 8f;
    [SerializeField] float highSpeedKmh = 70f;
    [SerializeField] float steerSpeed = 100f;

    [Header("Balance")]
    [Tooltip("How hard the body is pulled back upright (1/s²).")]
    [SerializeField] float uprightStiffness = 120f;
    [Tooltip("Damping of the roll rate (1/s).")]
    [SerializeField] float uprightDamping = 18f;
    [SerializeField] float maxLeanDeg = 42f;
    [Tooltip("How fast the visual lean follows (1/s).")]
    [SerializeField] float leanResponse = 6f;
    [SerializeField] float footDownKmh = 3f;

    const float Deadzone = 0.05f;
    const float MsToKmh = 3.6f;

    Rigidbody rb;
    SteeringLimit steering;
    AbsChannel absFront, absRear;
    float steerAngle, lean, spinFront, spinRear, foot;
    Quaternion steerRest, frontRest, rearRest, legRest;
    bool isBraking, isReversing, absActive;
    float engineLoad, steerLimit, brakeEffort;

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
    public float LeanDegrees => lean;
    /// <summary>Physical roll of the body, degrees (the stabiliser keeps it near 0).</summary>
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
        absFront = new AbsChannel(absSlipLimit, absReleaseSeconds, absReleaseFraction, absMinKmh);
        absRear = new AbsChannel(absSlipLimit, absReleaseSeconds, absReleaseFraction, absMinKmh);
        steerRest = steerPivot.localRotation;
        if (frontWheelMesh != null) frontRest = frontWheelMesh.localRotation;
        if (rearWheelMesh != null) rearRest = rearWheelMesh.localRotation;
        if (footDownLeg != null) legRest = footDownLeg.localRotation;
    }

    void OnEnable()
    {
        if (rb == null) rb = GetComponentInParent<Rigidbody>();
        rb.centerOfMass = rb.transform.InverseTransformPoint(transform.TransformPoint(centerOfMass));
        lean = 0f;
    }

    void FixedUpdate()
    {
        float forwardKmh = Vector3.Dot(rb.linearVelocity, rb.transform.forward) * MsToKmh;
        Steer(Mathf.Abs(forwardKmh));
        Pedals(forwardKmh);
        Balance();
    }

    void Steer(float speedKmh)
    {
        steerLimit = steering.MaxAngle(speedKmh);
        float target = Mathf.Clamp(input.Steer, -1f, 1f) * steerLimit;
        steerAngle = Mathf.MoveTowards(steerAngle, target, steerSpeed * Time.fixedDeltaTime);
        frontWheel.steerAngle = steerAngle;
    }

    void Pedals(float forwardKmh)
    {
        float gas = input.Throttle, pedal = input.Brake;
        float drive = 0f, brake = 0f;
        bool footBrake = false;
        if (pedal > Deadzone && forwardKmh > directionSwitchKmh) { brake = pedal; footBrake = true; }
        else if (gas > Deadzone && forwardKmh < -directionSwitchKmh) { brake = gas; footBrake = true; }
        else if (gas > Deadzone) drive = motorTorque * gas;
        else if (pedal > Deadzone) drive = forwardKmh > -maxReverseKmh ? -reverseTorque * pedal : 0f;

        isBraking = footBrake;
        brakeEffort = footBrake ? Mathf.Clamp01(brake) : 0f;
        isReversing = drive < 0f || (forwardKmh < -directionSwitchKmh && gas <= Deadzone);
        engineLoad = drive > 0f ? drive / motorTorque : drive < 0f ? 0.2f : 0f;
        rearWheel.motorTorque = drive;

        float speed = Mathf.Abs(forwardKmh), dt = Time.fixedDeltaTime;
        float front = footBrake ? frontBrakeTorque * brake : (drive == 0f ? idleBrakeTorque : 0f);
        float rear = footBrake ? rearBrakeTorque * brake : (drive == 0f ? idleBrakeTorque : 0f);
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
        float yawRate = rb.angularVelocity.y;                         // + = turning right
        float target = Mathf.Abs(v) > 1f ? Mathf.Atan(v * yawRate / 9.81f) * Mathf.Rad2Deg : 0f;
        target = Mathf.Clamp(target, -maxLeanDeg, maxLeanDeg);
        lean = Mathf.Lerp(lean, target, 1f - Mathf.Exp(-leanResponse * dt));
        leanPivot.localRotation = Quaternion.Euler(0f, 0f, -lean);    // + lean = top to the right

        steerPivot.localRotation = steerRest * Quaternion.Euler(0f, steerAngle, 0f);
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
