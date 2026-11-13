using UnityEngine;

/// <summary>
/// A pedestrian who waits on the pavement, then walks across the zebra crossing and back,
/// forever. Moves a kinematic Rigidbody in FixedUpdate (frame-rate proof).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Pedestrian : MonoBehaviour
{
    [SerializeField] ZebraCrossing crossing;
    [SerializeField] Transform sideA;
    [SerializeField] Transform sideB;
    [SerializeField] float walkSpeed = 1.4f;
    [SerializeField] float waitSeconds = 8f;

    Rigidbody body;
    Vector3 target;
    bool walking;
    float waitLeft;

    public bool IsWalking => walking;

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

    void FixedUpdate()
    {
        if (!walking)
        {
            waitLeft -= Time.fixedDeltaTime;
            if (waitLeft > 0f) return;
            walking = true;
            crossing.SetWalking(true);
            Vector3 dir = target - body.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f) body.MoveRotation(Quaternion.LookRotation(dir));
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
