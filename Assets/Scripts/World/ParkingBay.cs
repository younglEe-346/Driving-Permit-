using UnityEngine;

/// <summary>
/// The parking-test bay. The transform's position is the centre of the bay and its forward
/// points OUT of the bay (towards the aisle): a car that reversed in faces that way.
/// The trigger collider is the area where an attempt is judged.
/// </summary>
public class ParkingBay : RoadMarker
{
    [Tooltip("x = width, y = length of the painted bay, in metres.")]
    [SerializeField] Vector2 baySize = new Vector2(3f, 5.5f);

    public Vector2 Size => baySize;
    public Vector2 Center2D => new Vector2(transform.position.x, transform.position.z);
    public Vector2 Forward2D => new Vector2(transform.forward.x, transform.forward.z).normalized;
}
