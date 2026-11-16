using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A town civilian. Wanders the pavements on the NavMesh and now and then crosses the road at a
/// zebra crossing. Waits at the kerb while the car is close and moving, like a real pedestrian.
/// Cheap: it only "thinks" 4 times a second; the NavMeshAgent does the walking.
/// Needs a kinematic Rigidbody and a collider so the car can hit it and the crossing can see it.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Rigidbody))]
public class Civilian : MonoBehaviour
{
    [SerializeField] float wanderRadius = 35f;
    [SerializeField] float minPause = 0.5f;
    [SerializeField] float maxPause = 5f;
    [Range(0f, 1f)] [SerializeField] float crossingChance = 0.3f;
    [Tooltip("Look for a crossing this close when deciding to cross the road.")]
    [SerializeField] float crossingSearchRadius = 70f;
    [SerializeField] float thinkInterval = 0.25f;
    [Tooltip("Wait at the kerb while the car is within this distance and moving.")]
    [SerializeField] float carSafeDistance = 22f;
    [SerializeField] float carMovingKmh = 3f;

    NavMeshAgent agent;
    CarState car;
    System.Random random;
    ZebraCrossing onCrossing;
    float thinkLeft;
    float pauseLeft;

    public bool IsWaitingAtKerb { get; private set; }
    public bool IsOnCrossing => onCrossing != null;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        var body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
    }

    /// <summary>Called by CivilianSpawner right after it creates the civilian.</summary>
    public void Init(CarState watchedCar, int seed)
    {
        car = watchedCar;
        random = new System.Random(seed);
        thinkLeft = (float)random.NextDouble() * thinkInterval;   // spread the thinking over frames
        pauseLeft = Range(0f, maxPause);
        agent.speed = Range(1.1f, 1.6f);
        agent.avoidancePriority = random.Next(30, 70);
    }

    void Update()
    {
        thinkLeft -= Time.deltaTime;
        if (thinkLeft > 0f) return;
        thinkLeft += thinkInterval;
        if (random == null) Init(null, GetInstanceID());
        if (!agent.isOnNavMesh) return;

        HoldAtKerb();
        if (IsWaitingAtKerb || agent.pathPending) return;

        bool arrived = !agent.hasPath || agent.remainingDistance <= agent.stoppingDistance + 0.3f;
        if (!arrived) return;
        pauseLeft -= thinkInterval;
        if (pauseLeft > 0f) return;
        pauseLeft = Range(minPause, maxPause);
        PickDestination();
    }

    /// <summary>Stop before stepping onto a crossing while the car is coming; go when it is safe.</summary>
    void HoldAtKerb()
    {
        bool wait = false;
        if (onCrossing == null && car != null && agent.hasPath)
        {
            foreach (ZebraCrossing z in ZebraCrossing.All)
            {
                if (!z.Contains(agent.steeringTarget, 0.5f) || !z.Contains(transform.position, 2.5f)) continue;
                bool carOnIt = z.Contains(car.Position, 2.5f);
                bool carComing = car.SpeedKmh > carMovingKmh &&
                                 Vector3.Distance(car.Position, z.Center) < carSafeDistance;
                wait = carOnIt || carComing;
                break;
            }
        }
        IsWaitingAtKerb = wait;
        agent.isStopped = wait;
    }

    void PickDestination()
    {
        if (random.NextDouble() < crossingChance && TryNearestCrossing(out ZebraCrossing z))
        {
            if (NavMesh.SamplePosition(z.OtherSide(transform.position), out NavMeshHit across, 2f, NavMesh.AllAreas))
            {
                agent.SetDestination(across.position);
                return;
            }
        }
        for (int i = 0; i < 4; i++)
        {
            float a = Range(0f, Mathf.PI * 2f);
            float r = Range(5f, wanderRadius);
            Vector3 p = transform.position + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 4f, NavMesh.AllAreas))
            {
                agent.SetDestination(hit.position);
                return;
            }
        }
    }

    bool TryNearestCrossing(out ZebraCrossing nearest)
    {
        nearest = null;
        float best = crossingSearchRadius;
        foreach (ZebraCrossing z in ZebraCrossing.All)
        {
            float d = Vector3.Distance(transform.position, z.Center);
            if (d < best) { best = d; nearest = z; }
        }
        return nearest != null;
    }

    void OnTriggerEnter(Collider other)
    {
        if (onCrossing == null && other.TryGetComponent(out ZebraCrossing z))
        {
            onCrossing = z;
            z.SetWalking(true);
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (onCrossing != null && other.TryGetComponent(out ZebraCrossing z) && z == onCrossing)
        {
            z.SetWalking(false);
            onCrossing = null;
        }
    }

    void OnDisable()
    {
        if (onCrossing != null) onCrossing.SetWalking(false);
        onCrossing = null;
    }

    float Range(float min, float max) => min + (float)random.NextDouble() * (max - min);
}
