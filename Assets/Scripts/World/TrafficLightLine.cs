using UnityEngine;

/// <summary>
/// The stop line of one traffic-light approach. Its transform.forward is the direction of
/// travel it controls; crossing it the other way is ignored.
/// </summary>
public class TrafficLightLine : RoadMarker
{
    [SerializeField] TrafficLight trafficLight;

    public TrafficLight Light => trafficLight;

    protected override void Awake()
    {
        base.Awake();
        Guard.Assigned(this, trafficLight, nameof(trafficLight));
    }
}
