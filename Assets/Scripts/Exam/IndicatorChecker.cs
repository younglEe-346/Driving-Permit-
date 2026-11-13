using DrivingPermit.Rules;
using UnityEngine;

/// <summary>Connects IndicatorRule to the town: junction and roundabout zones.</summary>
public class IndicatorChecker : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] RoadSensor sensor;
    [SerializeField] float turnAngleDeg = 45f;
    [SerializeField] float turnStartDeg = 15f;
    [SerializeField] float leftOnGraceSeconds = 3f;

    IndicatorRule rule;

    void Awake()
    {
        bool ok = Guard.Assigned(this, runner, nameof(runner))
                & Guard.Assigned(this, sensor, nameof(sensor));
        if (!ok) { enabled = false; return; }
        rule = new IndicatorRule(turnAngleDeg, turnStartDeg, leftOnGraceSeconds);
    }

    void Start() => runner.Register(rule);

    void OnEnable()
    {
        sensor.Entered += OnEntered;
        sensor.Exited += OnExited;
    }

    void OnDisable()
    {
        if (sensor == null) return;
        sensor.Entered -= OnEntered;
        sensor.Exited -= OnExited;
    }

    void OnEntered(RoadMarker marker)
    {
        if (marker is TurnZone zone) rule.ZoneEntered(zone.Kind, runner.Snapshot());
    }

    void OnExited(RoadMarker marker)
    {
        if (marker is TurnZone) rule.ZoneExited(runner.Snapshot());
    }
}
