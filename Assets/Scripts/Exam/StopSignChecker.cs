using DrivingPermit.Rules;
using UnityEngine;

/// <summary>Connects StopSignRule to the town: approach zones and stop lines.</summary>
public class StopSignChecker : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] RoadSensor sensor;

    readonly StopSignRule rule = new StopSignRule();

    void Awake()
    {
        bool ok = Guard.Assigned(this, runner, nameof(runner))
                & Guard.Assigned(this, sensor, nameof(sensor));
        if (!ok) enabled = false;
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
        if (marker is StopApproach approach) rule.ApproachEntered(approach.Line);
        else if (marker is StopLine line) rule.LineCrossed(line, runner.Snapshot());
    }

    void OnExited(RoadMarker marker)
    {
        if (marker is StopApproach approach) rule.ApproachExited(approach.Line);
    }
}
