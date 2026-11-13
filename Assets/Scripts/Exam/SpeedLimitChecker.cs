using System;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>Connects SpeedLimitRule to the town: speed zones entered/left set the current limit.</summary>
public class SpeedLimitChecker : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] RoadSensor sensor;
    [SerializeField] float defaultLimitKmh = 50f;
    [SerializeField] float toleranceKmh = 2f;
    [SerializeField] float graceSeconds = 1f;
    [SerializeField] float seriousOverKmh = 20f;

    SpeedLimitRule rule;
    SpeedZoneTracker zones;

    public float LimitKmh => zones != null ? zones.CurrentLimitKmh : defaultLimitKmh;
    public event Action<float> LimitChanged;

    void Awake()
    {
        bool ok = Guard.Assigned(this, runner, nameof(runner))
                & Guard.Assigned(this, sensor, nameof(sensor));
        if (!ok) { enabled = false; return; }
        rule = new SpeedLimitRule(defaultLimitKmh, toleranceKmh, graceSeconds, seriousOverKmh);
        zones = new SpeedZoneTracker(defaultLimitKmh);
    }

    void Start()
    {
        runner.Register(rule);
        LimitChanged?.Invoke(LimitKmh);
    }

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
        if (!(marker is SpeedZone zone)) return;
        zones.Enter(zone, zone.LimitKmh);
        Apply();
    }

    void OnExited(RoadMarker marker)
    {
        if (!(marker is SpeedZone zone)) return;
        zones.Exit(zone);
        Apply();
    }

    void Apply()
    {
        if (Mathf.Approximately(rule.LimitKmh, zones.CurrentLimitKmh)) return;
        rule.SetLimit(zones.CurrentLimitKmh);
        LimitChanged?.Invoke(zones.CurrentLimitKmh);
    }
}
