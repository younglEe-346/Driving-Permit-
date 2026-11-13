using DrivingPermit.Rules;
using UnityEngine;

/// <summary>A junction or a roundabout, where the indicator rule watches the driver.</summary>
public class TurnZone : RoadMarker
{
    [SerializeField] ZoneKind kind = ZoneKind.Junction;

    public ZoneKind Kind => kind;
}
