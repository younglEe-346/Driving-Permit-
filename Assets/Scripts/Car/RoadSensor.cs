using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The car's "eyes" for the road: turns trigger contacts with RoadMarkers (speed zones,
/// stop lines, traffic-light lines, junctions...) into Entered / Exited events.
/// The car has several colliders, so contacts are counted per marker: one event per
/// marker, never one per collider or per frame.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class RoadSensor : MonoBehaviour
{
    readonly Dictionary<RoadMarker, int> overlaps = new Dictionary<RoadMarker, int>();

    public event Action<RoadMarker> Entered;
    public event Action<RoadMarker> Exited;

    void OnTriggerEnter(Collider other)
    {
        if (!other.TryGetComponent(out RoadMarker marker)) return;
        overlaps.TryGetValue(marker, out int n);
        overlaps[marker] = n + 1;
        if (n == 0) Entered?.Invoke(marker);
    }

    void OnTriggerExit(Collider other)
    {
        if (!other.TryGetComponent(out RoadMarker marker)) return;
        if (!overlaps.TryGetValue(marker, out int n)) return;
        if (n > 1)
        {
            overlaps[marker] = n - 1;
            return;
        }
        overlaps.Remove(marker);
        Exited?.Invoke(marker);
    }
}
