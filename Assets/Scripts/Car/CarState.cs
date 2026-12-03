using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// The car's state at every moment, as the rule checkers and the UI see it:
/// speed in km/h, signed forward speed, stopped or moving, indicator, position, heading.
/// One source of truth: nothing else reads Rigidbody.linearVelocity for km/h.
/// Runs before the other scripts' FixedUpdate so the rules always see this step's values.
/// </summary>
[DefaultExecutionOrder(-100)]
public class CarState : MonoBehaviour
{
    [SerializeField] Rigidbody body;
    [SerializeField] TurnSignals turnSignals;
    [Tooltip("Below this speed the car counts as stopped (a real car never reads exactly 0.000).")]
    [SerializeField] float stoppedThresholdKmh = 0.5f;

    const float MsToKmh = 3.6f;

    /// <summary>Absolute speed in km/h.</summary>
    public float SpeedKmh { get; private set; }

    /// <summary>Speed along the car's nose in km/h: positive forward, negative in reverse.</summary>
    public float ForwardSpeedKmh { get; private set; }

    public bool IsStopped => SpeedKmh < stoppedThresholdKmh;

    /// <summary>Total distance driven in metres (lets you check km/h against distance over time).</summary>
    public float OdometerMetres { get; private set; }

    public TurnSignal Indicator => turnSignals.Current;
    public Vector3 Position => body.position;
    public Vector3 Forward => body.rotation * Vector3.forward;
    public Vector3 Velocity => body.linearVelocity;
    /// <summary>Yaw in degrees: 0 = north (+Z), 90 = east (+X).</summary>
    public float HeadingDeg => body.rotation.eulerAngles.y;

    void Awake()
    {
        bool ok = Guard.Assigned(this, body, nameof(body))
                & Guard.Assigned(this, turnSignals, nameof(turnSignals));
        if (!ok) enabled = false;
        if (GetComponent<SkidMarks>() == null) gameObject.AddComponent<SkidMarks>();
    }

    void FixedUpdate()
    {
        Vector3 v = body.linearVelocity;
        SpeedKmh = v.magnitude * MsToKmh;
        ForwardSpeedKmh = Vector3.Dot(v, Forward) * MsToKmh;
        OdometerMetres += v.magnitude * Time.fixedDeltaTime;
    }
}
