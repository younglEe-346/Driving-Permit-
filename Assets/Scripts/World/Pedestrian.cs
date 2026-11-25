using UnityEngine;

/// <summary>
/// A pedestrian who waits on the pavement, turns to face the road, then walks across the zebra
/// crossing and back, forever. Moves a kinematic Rigidbody in FixedUpdate (frame-rate proof).
/// The walking legs come from a <see cref="CivilianAnimator"/> that reads <see cref="Speed"/>.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Pedestrian : MonoBehaviour
{
    [SerializeField] ZebraCrossing crossing;
    [SerializeField] Transform sideA;
    [SerializeField] Transform sideB;
    [SerializeField] float walkSpeed = 1.4f;
    [SerializeField] float waitSeconds = 8f;
    [Tooltip("How fast the pedestrian turns round on the pavement before crossing, degrees per second.")]
    [SerializeField] float turnSpeed = 240f;

    Rigidbody body;
    Vector3 target;
    bool walking;
    float waitLeft;

    public bool IsWalking => walking;
    /// <summary>Walking speed right now, m/s (0 while waiting).</summary>
    public float Speed => walking ? walkSpeed : 0f;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        bool ok = Guard.Assigned(this, crossing, nameof(crossing))
                & Guard.Assigned(this, sideA, nameof(sideA))
                & Guard.Assigned(this, sideB, nameof(sideB));
        if (!ok) enabled = false;
    }

    void Start()
    {
        body.position = sideA.position;
        target = sideB.position;
        waitLeft = waitSeconds;
    }

    Quaternion Facing()
    {
        Vector3 dir = target - body.position;
        dir.y = 0f;
        return dir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(dir) : body.rotation;
    }

    void FixedUpdate()
    {
        if (!walking)
        {
            waitLeft -= Time.fixedDeltaTime;
            // turn round on the spot during the last moments of the wait
            if (waitLeft < 1.2f) body.MoveRotation(Quaternion.RotateTowards(body.rotation, Facing(), turnSpeed * Time.fixedDeltaTime));
            if (waitLeft > 0f) return;
            walking = true;
            crossing.SetWalking(true);
            body.MoveRotation(Facing());
            return;
        }

        Vector3 next = Vector3.MoveTowards(body.position, target, walkSpeed * Time.fixedDeltaTime);
        body.MovePosition(next);
        if ((next - target).sqrMagnitude > 0.0001f) return;

        walking = false;
        crossing.SetWalking(false);
        waitLeft = waitSeconds;
        target = target == sideB.position ? sideA.position : sideB.position;
    }

    void OnDisable()
    {
        if (walking && crossing != null) crossing.SetWalking(false);
        walking = false;
    }
}
