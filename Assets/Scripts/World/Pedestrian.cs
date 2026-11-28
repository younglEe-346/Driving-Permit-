using UnityEngine;

/// <summary>
/// The pedestrian at the Avenue zebra crossing. Waits on the pavement, then crosses when it is safe:
/// not in front of a car that could not stop, not while the car is on the stripes, and not while a
/// car that waited for them has its turn (<see cref="ZebraCrossing.MayStepOut"/>). Once across, they
/// stay on that side a good while (15 to 30 s) before crossing back, so a waiting driver always gets
/// to go. Moves a kinematic Rigidbody in FixedUpdate (frame-rate proof). The walking legs come from a
/// <see cref="CivilianAnimator"/> that reads <see cref="Speed"/>.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Pedestrian : MonoBehaviour, IZebraWalker
{
    [SerializeField] ZebraCrossing crossing;
    [SerializeField] Transform sideA;
    [SerializeField] Transform sideB;
    [Tooltip("The player's car: the pedestrian does not step out in front of it.")]
    [SerializeField] CarState car;
    [SerializeField] float walkSpeed = 1.4f;
    [Tooltip("Wait before the first crossing (s).")]
    [SerializeField] float firstWaitSeconds = 8f;
    [Tooltip("Wait on the pavement between crossings (s), picked at random in this range.")]
    [SerializeField] Vector2 waitSeconds = new Vector2(15f, 30f);
    [Tooltip("How fast the pedestrian turns round on the pavement before crossing, degrees per second.")]
    [SerializeField] float turnSpeed = 240f;

    Rigidbody body;
    Vector3 target;
    bool walking;
    float waitLeft;
    System.Random random;

    public bool IsWalking => walking;
    /// <summary>Waited long enough and wants to cross, but it is not safe yet.</summary>
    public bool IsWaitingToCross { get; private set; }
    /// <summary>Walking speed right now, m/s (0 while waiting).</summary>
    public float Speed => walking ? walkSpeed : 0f;
    public Vector3 Position => body != null ? body.position : transform.position;
    public Vector3 Velocity => walking ? (target - Position).normalized * walkSpeed : Vector3.zero;

    [Tooltip("Round 4 walker at another crossing: off in automated tests unless they ask (ExtraChecks).")]
    [SerializeField] bool extra;

    void Awake()
    {
        if (extra && !ExtraChecks.On) { gameObject.SetActive(false); return; }
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        bool ok = Guard.Assigned(this, crossing, nameof(crossing))
                & Guard.Assigned(this, sideA, nameof(sideA))
                & Guard.Assigned(this, sideB, nameof(sideB));
        if (!ok) enabled = false;
        random = new System.Random(GetInstanceID());
    }

    void Start()
    {
        body.position = sideA.position;
        target = sideB.position;
        waitLeft = firstWaitSeconds;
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
            IsWaitingToCross = !crossing.MayStepOut(car);
            if (IsWaitingToCross) return;
            walking = true;
            crossing.SetWalking(this, true);
            body.MoveRotation(Facing());
            return;
        }

        Vector3 next = Vector3.MoveTowards(body.position, target, walkSpeed * Time.fixedDeltaTime);
        body.MovePosition(next);
        if ((next - target).sqrMagnitude > 0.0001f) return;

        walking = false;
        crossing.SetWalking(this, false);
        waitLeft = Mathf.Lerp(waitSeconds.x, waitSeconds.y, (float)random.NextDouble());
        target = target == sideB.position ? sideA.position : sideB.position;
    }

    void OnDisable()
    {
        if (walking && crossing != null) crossing.SetWalking(this, false);
        walking = false;
    }
}
