using UnityEngine;

/// <summary>
/// Drives the car through its four WheelColliders: motor torque, brakes, handbrake, steering.
/// Reads input from CarInput; all physics runs in FixedUpdate (frame-rate proof).
/// S / brake pedal: brakes while moving forward, reverses once (almost) stopped.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class CarController : MonoBehaviour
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
    [SerializeField] float brakeTorque = 1500f;
    [SerializeField] float idleBrakeTorque = 150f;
    [SerializeField] float handbrakeTorque = 3000f;

    [Header("Steering")]
    [SerializeField] float maxSteerAngle = 30f;
    [SerializeField] float minSteerAngle = 8f;
    [SerializeField] float steerSpeed = 120f;      // degrees per second
    [SerializeField] float highSpeedKmh = 100f;    // speed at which steering reaches minSteerAngle

    [Header("Stability")]
    [SerializeField] Vector3 centerOfMass = new Vector3(0f, -0.2f, 0f);

    const float Deadzone = 0.05f;
    const float MsToKmh = 3.6f;

    Rigidbody rb;
    float steerAngle;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.centerOfMass = centerOfMass;

        bool ok = Guard.Assigned(this, input, nameof(input))
                & Guard.Assigned(this, wheelFL, nameof(wheelFL))
                & Guard.Assigned(this, wheelFR, nameof(wheelFR))
                & Guard.Assigned(this, wheelRL, nameof(wheelRL))
                & Guard.Assigned(this, wheelRR, nameof(wheelRR));
        if (!ok) enabled = false;
    }

    void FixedUpdate()
    {
        float forwardKmh = Vector3.Dot(rb.linearVelocity, transform.forward) * MsToKmh;
        ApplySteering(Mathf.Abs(forwardKmh));
        ApplyPedals(forwardKmh);
    }

    void ApplySteering(float speedKmh)
    {
        float t = Mathf.InverseLerp(0f, highSpeedKmh, speedKmh);
        float limit = Mathf.Lerp(maxSteerAngle, minSteerAngle, t);
        float target = Mathf.Clamp(input.Steer, -1f, 1f) * limit;
        steerAngle = Mathf.MoveTowards(steerAngle, target, steerSpeed * Time.fixedDeltaTime);

        wheelFL.steerAngle = steerAngle;
        wheelFR.steerAngle = steerAngle;
    }

    void ApplyPedals(float forwardKmh)
    {
        float gas = input.Throttle;
        float pedal = input.Brake;

        float drive = 0f;
        float brake = 0f;

        if (pedal > Deadzone && forwardKmh > directionSwitchKmh)
            brake = brakeTorque * pedal;                       // moving forward: brake
        else if (gas > Deadzone && forwardKmh < -directionSwitchKmh)
            brake = brakeTorque * gas;                         // rolling backward: throttle brakes first
        else if (gas > Deadzone)
            drive = motorTorque * gas;                         // forward
        else if (pedal > Deadzone)
            drive = -reverseTorque * pedal;                    // stopped: reverse
        else
            brake = idleBrakeTorque;                           // no input: engine braking / hold

        wheelRL.motorTorque = drive;
        wheelRR.motorTorque = drive;

        float rearBrake = input.Handbrake ? Mathf.Max(brake, handbrakeTorque) : brake;
        wheelFL.brakeTorque = brake;
        wheelFR.brakeTorque = brake;
        wheelRL.brakeTorque = rearBrake;
        wheelRR.brakeTorque = rearBrake;
    }
}
