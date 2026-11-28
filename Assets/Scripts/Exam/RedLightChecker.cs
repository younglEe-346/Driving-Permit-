using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Connects RedLightRule to the town: when the car's nose reaches a traffic-light line in that
/// line's direction, the rule gets the light's colour. On red, the car is then followed every
/// physics step: only driving on past the line is Serious, stopping a little over it is Minor.
/// </summary>
public class RedLightChecker : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] RoadSensor sensor;
    [SerializeField] CarState car;
    [SerializeField] float amberGraceSeconds = 2.5f;

    RedLightRule rule;
    TrafficLightLine watched;

    void Awake()
    {
        bool ok = Guard.Assigned(this, runner, nameof(runner))
                & Guard.Assigned(this, sensor, nameof(sensor))
                & Guard.Assigned(this, car, nameof(car));
        if (!ok) { enabled = false; return; }
        rule = new RedLightRule(amberGraceSeconds);
    }

    void Start() => runner.Register(rule);
    void OnEnable() => sensor.Entered += OnEntered;
    void OnDisable() { if (sensor != null) sensor.Entered -= OnEntered; }

    void OnEntered(RoadMarker marker)
    {
        if (!(marker is TrafficLightLine line)) return;
        if (Vector3.Dot(car.Velocity, line.transform.forward) <= 0f) return; // wrong way or reversing
        rule.LineCrossed(line.Light.Color, line.Light.TimeInColor, runner.Snapshot());
        watched = rule.Watching ? line : null;
        if (watched != null) noseAhead = NoseAhead(Flat(line.transform.forward));
    }

    void FixedUpdate()
    {
        if (watched == null) return;
        rule.Track(watched.Light.Color, NosePast(watched), car.SpeedKmh, runner.Snapshot());
        if (!rule.Watching) watched = null;
    }

    float noseAhead;

    static Vector3 Flat(Vector3 v) { v.y = 0f; return v.normalized; }

    /// <summary>How far the nose is ahead of the car's centre along <paramref name="f"/> (measured once per line).</summary>
    float NoseAhead(Vector3 f)
    {
        float nose = float.MinValue;
        foreach (Collider c in sensor.GetComponentsInChildren<Collider>())
        {
            if (!c.enabled || c.isTrigger || c is WheelCollider) continue;
            Bounds b = c.bounds;
            float ext = Mathf.Abs(f.x) * b.extents.x + Mathf.Abs(f.z) * b.extents.z;
            nose = Mathf.Max(nose, Vector3.Dot(b.center - car.Position, f) + ext);
        }
        return nose == float.MinValue ? 2f : nose;
    }

    /// <summary>How far the car's nose is over the painted line (m); the line trigger's back face is the line.</summary>
    float NosePast(TrafficLightLine line)
    {
        Vector3 f = Flat(line.transform.forward);
        var box = line.GetComponent<BoxCollider>();
        float halfDepth = box != null ? box.size.z * 0.5f * line.transform.lossyScale.z : 0.25f;
        Vector3 linePoint = line.transform.position - f * halfDepth;
        return Vector3.Dot(car.Position - linePoint, f) + noseAhead;
    }
}
