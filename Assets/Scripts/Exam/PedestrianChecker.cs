using DrivingPermit.Rules;
using UnityEngine;

/// <summary>Connects PedestrianRule to the zebra crossings: where the car is and who walks where.</summary>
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
        if (!(marker is ZebraCrossing crossing)) return;
        rule.CrossingEntered(crossing.Across(sensor.transform.position), HalfWidth(crossing), crossing.Walkers(), runner.Snapshot());
    }

    /// <summary>Half the driven vehicle's width across the crossing, from its solid colliders.</summary>
    float HalfWidth(ZebraCrossing crossing)
    {
        bool any = false;
        var bounds = new Bounds();
        foreach (Collider c in sensor.GetComponentsInChildren<Collider>())
        {
            if (!c.enabled || c.isTrigger || c is WheelCollider) continue;
            if (!any) { bounds = c.bounds; any = true; }
            else bounds.Encapsulate(c.bounds);
        }
        if (!any) return 0.9f;
        Vector3 r = crossing.transform.right;
        return Mathf.Abs(r.x) * bounds.extents.x + Mathf.Abs(r.z) * bounds.extents.z;
    }
}
