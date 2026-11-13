using UnityEngine;
using UnityEngine.InputSystem;

public class CarController : MonoBehaviour
{
    [Header("Wheel Colliders")]
    public WheelCollider wheelFL;
    public WheelCollider wheelFR;
    public WheelCollider wheelRL;
    public WheelCollider wheelRR;

    [Header("Wheel Meshes (visual)")]
    public Transform meshFL;
    public Transform meshFR;
    public Transform meshRL;
    public Transform meshRR;

    [Header("Engine")]
    public float motorTorque = 800f;

    [Header("Brake")]
    public float brakeTorque = 1000f;
    public float idleBrakeTorque = 150f;

    [Header("Steering")]
    public float maxSteerAngle = 30f;
    public float minSteerAngle = 8f;
    public float steerSpeed = 120f;
    public float highSpeedKmh = 100f;

    Rigidbody rb;
    float throttle;
    float steerInput;
    float steerAngle;
    bool braking;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.centerOfMass = new Vector3(0f, -0.2f, 0f);
    }

    void Update()
    {
        throttle = 0f;
        steerInput = 0f;
        braking = false;

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) throttle -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steerInput += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steerInput -= 1f;
            if (kb.spaceKey.isPressed) braking = true;
        }

        UpdateWheelMesh(wheelFL, meshFL);
        UpdateWheelMesh(wheelFR, meshFR);
        UpdateWheelMesh(wheelRL, meshRL);
        UpdateWheelMesh(wheelRR, meshRR);
    }

    void FixedUpdate()
    {
        float speedKmh = rb.linearVelocity.magnitude * 3.6f;

        float limit = Mathf.Lerp(maxSteerAngle, minSteerAngle, Mathf.InverseLerp(0f, highSpeedKmh, speedKmh));
        float target = steerInput * limit;
        steerAngle = Mathf.MoveTowards(steerAngle, target, steerSpeed * Time.fixedDeltaTime);

        wheelFL.steerAngle = steerAngle;
        wheelFR.steerAngle = steerAngle;

        float torque = braking ? 0f : throttle * motorTorque;
        wheelRL.motorTorque = torque;
        wheelRR.motorTorque = torque;

        float brake = 0f;
        if (braking) brake = brakeTorque;
        else if (Mathf.Approximately(throttle, 0f)) brake = idleBrakeTorque;

        wheelFL.brakeTorque = brake;
        wheelFR.brakeTorque = brake;
        wheelRL.brakeTorque = brake;
        wheelRR.brakeTorque = brake;
    }

    void UpdateWheelMesh(WheelCollider col, Transform mesh)
    {
        if (col == null || mesh == null) return;
        col.GetWorldPose(out Vector3 pos, out Quaternion rot);
        mesh.SetPositionAndRotation(pos, rot * Quaternion.Euler(0f, 0f, 90f));
    }
}