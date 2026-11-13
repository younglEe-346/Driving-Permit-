using UnityEngine;

/// <summary>
/// The few metres of lane just before a stop line, on the sign's side. The car must come to
/// a full stop inside this zone before its nose reaches the line.
/// </summary>
public class StopApproach : RoadMarker
{
    [SerializeField] StopLine line;

    public StopLine Line => line;

    protected override void Awake()
    {
        base.Awake();
        Guard.Assigned(this, line, nameof(line));
    }
}
