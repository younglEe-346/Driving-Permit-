using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Connects RedLightRule to the town: when the car's nose crosses a traffic-light line
/// in that line's direction, the rule gets the light's colour at that moment.
/// </summary>
public class RedLightChecker : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] RoadSensor sensor;
    [SerializeField] CarState car;
    [SerializeField] float amberGraceSeconds = 2.5f;

    RedLightRule rule;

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
    }
}
