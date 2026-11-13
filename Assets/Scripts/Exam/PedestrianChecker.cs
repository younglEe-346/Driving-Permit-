using DrivingPermit.Rules;
using UnityEngine;

/// <summary>Connects PedestrianRule to the zebra crossings.</summary>
public class PedestrianChecker : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] RoadSensor sensor;

    readonly PedestrianRule rule = new PedestrianRule();

    void Awake()
    {
        bool ok = Guard.Assigned(this, runner, nameof(runner))
                & Guard.Assigned(this, sensor, nameof(sensor));
        if (!ok) enabled = false;
    }

    void Start() => runner.Register(rule);
    void OnEnable() => sensor.Entered += OnEntered;
    void OnDisable() { if (sensor != null) sensor.Entered -= OnEntered; }

    void OnEntered(RoadMarker marker)
    {
        if (marker is ZebraCrossing crossing) rule.CrossingEntered(crossing.IsOccupied, runner.Snapshot());
    }
}
