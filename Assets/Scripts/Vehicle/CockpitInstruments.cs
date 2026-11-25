using UnityEngine;

/// <summary>
/// Moves what the driver sees inside the cab: the steering wheel follows the front wheels
/// (times the steering ratio) and the speedometer needle follows the speed. It lives on the
/// cockpit object, which the VehicleSwitcher only switches on in the driver's view, so it
/// costs nothing in the other views.
/// </summary>
public class CockpitInstruments : MonoBehaviour
{
    [SerializeField] VehicleDrive drive;
    [SerializeField] CarState state;
    [SerializeField] Transform steeringWheel;
    [Tooltip("Steering column axis, pointing at the driver, in the wheel's parent space.")]
    [SerializeField] Vector3 wheelAxis = new Vector3(0f, 0.375f, -0.927f);
    [Tooltip("Steering-wheel degrees per degree of front-wheel angle (a real car: 14 to 16).")]
    [SerializeField] float steeringRatio = 14f;
    [SerializeField] Transform speedNeedle;
    [Tooltip("Needle axis (the vehicle's forward) in the needle's parent space.")]
    [SerializeField] Vector3 needleAxis = Vector3.forward;
    [Tooltip("Needle angle at 0 km/h and at full scale; positive = anticlockwise seen by the driver.")]
    [SerializeField] float needleZeroAngle = 130f;
    [SerializeField] float needleFullAngle = -130f;
    [SerializeField] float needleFullKmh = 160f;

    Quaternion wheelRest, needleRest;
    float needleKmh;

    void Awake()
    {
        bool ok = Guard.Assigned(this, drive, nameof(drive)) & Guard.Assigned(this, state, nameof(state));
        if (!ok) { enabled = false; return; }
        if (steeringWheel != null) wheelRest = steeringWheel.localRotation;
        if (speedNeedle != null) needleRest = speedNeedle.localRotation;
        wheelAxis = wheelAxis.normalized;
        needleAxis = needleAxis.normalized;
    }

    /// <summary>Steering-wheel angle shown for the current front-wheel angle, degrees.</summary>
    public float WheelAngle => drive != null ? drive.SteerAngle * steeringRatio : 0f;

    void LateUpdate()
    {
        if (steeringWheel != null)
            steeringWheel.localRotation = Quaternion.AngleAxis(WheelAngle, wheelAxis) * wheelRest;
        if (speedNeedle != null)
        {
            // A real needle has a little inertia: it never jumps.
            needleKmh = Mathf.Lerp(needleKmh, Mathf.Abs(state.SpeedKmh), 1f - Mathf.Exp(-8f * Time.deltaTime));
            float t = Mathf.Clamp01(needleKmh / needleFullKmh);
            speedNeedle.localRotation = Quaternion.AngleAxis(Mathf.Lerp(needleZeroAngle, needleFullAngle, t), needleAxis) * needleRest;
        }
    }
}
