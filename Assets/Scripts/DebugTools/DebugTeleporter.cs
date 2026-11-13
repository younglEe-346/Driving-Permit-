using UnityEngine;

/// <summary>
/// Testing helper. Keys 1..7 put the car at the test spots (start, traffic light, stop sign,
/// 30 zone, parking lot, roundabout, boulevard). F5 / F6 / F7 put the car in the parking
/// bay in three hand-placed poses (A: good, B: 15 deg off, C: half out) for the
/// "parking test passes and fails correctly" testing point; pull the handbrake to judge.
/// </summary>
public class DebugTeleporter : MonoBehaviour
{
    [SerializeField] SessionInput session;
    [SerializeField] Rigidbody carBody;
    [SerializeField] Transform[] points;
    [SerializeField] ParkingBay bay;
    [SerializeField] ParkingChecker parking;
    [SerializeField] float spawnHeight = 0.7f;

    void Awake()
    {
        bool ok = Guard.Assigned(this, session, nameof(session))
                & Guard.Assigned(this, carBody, nameof(carBody))
                & Guard.Assigned(this, bay, nameof(bay))
                & Guard.Assigned(this, parking, nameof(parking));
        if (!ok) enabled = false;
    }

    void OnEnable()
    {
        session.TeleportRequested += TeleportToPoint;
        session.ParkingPoseRequested += PlaceParkingPose;
    }

    void OnDisable()
    {
        if (session == null) return;
        session.TeleportRequested -= TeleportToPoint;
        session.ParkingPoseRequested -= PlaceParkingPose;
    }

    public void TeleportToPoint(int index)
    {
        if (points == null || index < 0 || index >= points.Length || points[index] == null) return;
        Transform p = points[index];
        Place(p.position, Quaternion.Euler(0f, p.eulerAngles.y, 0f));
        Debug.Log($"[Teleport] car moved to point {index + 1}: {p.name}");
    }

    /// <summary>0 = A (centred, 3 deg: pass), 1 = B (15 deg: fail), 2 = C (2.5 m out: fail).</summary>
    public void PlaceParkingPose(int pose)
    {
        Vector3 c = bay.transform.position;
        Vector3 fwd = bay.transform.forward;
        float yaw = bay.transform.eulerAngles.y;
        Vector3 pos = c;
        switch (pose)
        {
            case 0: yaw += 3f; break;
            case 1: yaw += 15f; break;
            case 2: pos += fwd * 2.5f; break;
            default: return;
        }
        Place(pos, Quaternion.Euler(0f, yaw, 0f));
        parking.ResetAttempt(clearCones: true);
        Debug.Log($"[Teleport] parking pose {(char)('A' + pose)} placed. Pull the handbrake to judge it.");
    }

    void Place(Vector3 position, Quaternion rotation)
    {
        position.y = spawnHeight;
        carBody.linearVelocity = Vector3.zero;
        carBody.angularVelocity = Vector3.zero;
        carBody.position = position;
        carBody.rotation = rotation;
        carBody.transform.SetPositionAndRotation(position, rotation);
    }
}
