using UnityEngine;

/// <summary>
/// Base for every invisible trigger the car's RoadSensor can see (speed zone, stop line,
/// junction...). A marker only describes the road; it never judges the driver.
/// </summary>
[RequireComponent(typeof(Collider))]
public abstract class RoadMarker : MonoBehaviour
{
    protected virtual void Reset()
    {
        GetComponent<Collider>().isTrigger = true;
    }

    protected virtual void Awake()
    {
        Collider c = GetComponent<Collider>();
        if (!c.isTrigger)
            Debug.LogError($"[{GetType().Name}] on '{name}': the Collider must be a trigger.", this);
    }
}
