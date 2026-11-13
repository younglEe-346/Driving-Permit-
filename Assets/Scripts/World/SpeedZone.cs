using UnityEngine;

/// <summary>A stretch of road with a speed limit (30, 50 or 60 km/h).</summary>
public class SpeedZone : RoadMarker
{
    [SerializeField] float limitKmh = 50f;

    public float LimitKmh => limitKmh;
}
