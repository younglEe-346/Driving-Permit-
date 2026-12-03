using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A town civilian. Wanders the pavements on the NavMesh and now and then crosses the road at a
/// zebra crossing. Waits at the kerb until stepping out is safe (<see cref="ZebraCrossing.MayStepOut"/>),
/// and does not cross straight back over the crossing it has just used.
/// Cheap: it only "thinks" 4 times a second; the NavMeshAgent does the walking.
/// Needs a kinematic Rigidbody and a collider so the car can hit it and the crossing can see it.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Rigidbody))]
public class Civilian : MonoBehaviour, IZebraWalker
{
    [SerializeField] float wanderRadius = 35f;
    [SerializeField] float minPause = 0.5f;
    [SerializeField] float maxPause = 5f;
    [Range(0f, 1f)] [SerializeField] float crossingChance = 0.2f;
    [Tooltip("After using a crossing, do not pick the same one again for this long (s).")]
    [SerializeField] float sameCrossingCooldown = 90f;
    [Tooltip("Look for a crossing this close when deciding to cross the road.")]
    [SerializeField] float crossingSearchRadius = 70f;
    [SerializeField] float thinkInterval = 0.25f;

    NavMeshAgent agent;
    CarState car;
    System.Random random;
    ZebraCrossing onCrossing;
    float thinkLeft;
    float pauseLeft;
    ZebraCrossing lastCrossing;
    float lastCrossingTime = -1000f;

    // town life: jump at a horn or a very fast car, and put up an umbrella in the rain
    CarInput carInput;
    WeatherSystem weather;
    Transform umbrella;
    float baseSpeed, startledUntil;
    public bool Startled => Time.time < startledUntil;
    public bool UmbrellaUp => umbrella != null && umbrella.gameObject.activeSelf;

    // waiting at a bus stop: stays on the spot (and comes back after a scare)
    Vector3 home;
    Quaternion homeFacing;
    public bool Standing { get; private set; }

    /// <summary>Wait here, facing the road (bus stop queue).</summary>
    public void StandAt(Vector3 position, Quaternion facing)
    {
        Standing = true;
        home = position;
        homeFacing = facing;
        transform.rotation = facing;
    }

    public bool IsWaitingAtKerb { get; private set; }
    public bool IsOnCrossing => onCrossing != null;
    public Vector3 Position => transform.position;
    public Vector3 Velocity => agent != null ? agent.velocity : Vector3.zero;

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
        agent.speed = baseSpeed = Range(1.1f, 1.6f);
        agent.avoidancePriority = random.Next(30, 70);
    }

    void Update()
    {
        thinkLeft -= Time.deltaTime;
        if (thinkLeft > 0f) return;
        thinkLeft += thinkInterval;
        if (random == null) Init(null, GetInstanceID());
        if (!agent.isOnNavMesh) return;

        if (Standing)
        {
            TownLife();
            if (!Startled && !agent.pathPending)
            {
                if ((transform.position - home).sqrMagnitude > 0.5f) { if (!agent.hasPath || agent.remainingDistance < 0.3f) agent.SetDestination(home); }
                else { agent.ResetPath(); transform.rotation = homeFacing; }
            }
            return;
        }
        HoldAtKerb();
        TownLife();
        if (IsWaitingAtKerb || agent.pathPending) return;

        bool arrived = !agent.hasPath || agent.remainingDistance <= agent.stoppingDistance + 0.3f;
        if (!arrived) return;
        pauseLeft -= thinkInterval;
        if (pauseLeft > 0f) return;
        pauseLeft = Range(minPause, maxPause);
        PickDestination();
    }

    void TownLife()
    {
        if (weather == null) weather = FindFirstObjectByType<WeatherSystem>();
        bool rain = weather != null && weather.Raining;
        if (rain && umbrella == null) umbrella = MakeUmbrella();
        if (umbrella != null && umbrella.gameObject.activeSelf != rain) umbrella.gameObject.SetActive(rain);
        float rainFactor = rain ? 1.35f : 1f;

        if (car != null && onCrossing == null)
        {
            if (carInput == null) carInput = car.GetComponentInParent<CarInput>();
            Vector3 d = car.Position - transform.position;
            d.y = 0f;
            float dist = d.magnitude;
            bool horn = carInput != null && carInput.HornHeld && dist < 16f;
            bool fast = Mathf.Abs(car.SpeedKmh) > 55f && dist < 6f;
            if ((horn || fast) && !Startled && agent.isOnNavMesh)
            {
                startledUntil = Time.time + 3f;
                Vector3 away = transform.position - d.normalized * 9f;
                if (NavMesh.SamplePosition(away, out NavMeshHit hit, 4f, NavMesh.AllAreas) && Reachable(hit.position))
                    agent.SetPath(walkPath);
            }
        }
        agent.speed = (Startled ? baseSpeed * 2.1f : baseSpeed) * rainFactor;
    }

    Transform MakeUmbrella()
    {
        var root = new GameObject("Umbrella").transform;
        root.SetParent(transform, false);
        root.localPosition = new Vector3(0.18f, 0f, 0.05f);
        Color[] colours = { new Color(0.85f, 0.15f, 0.15f), new Color(0.15f, 0.3f, 0.85f), new Color(0.1f, 0.1f, 0.12f), new Color(0.95f, 0.75f, 0.1f), new Color(0.15f, 0.6f, 0.3f) };
        Color c = colours[random.Next(colours.Length)];
        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", c);
        var stick = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stick.name = "Stick";
        stick.transform.SetParent(root, false);
        stick.transform.localPosition = new Vector3(0f, 1.25f, 0f);
        stick.transform.localScale = new Vector3(0.025f, 0.55f, 0.025f);
        var canopy = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        canopy.name = "Canopy";
        canopy.transform.SetParent(root, false);
        canopy.transform.localPosition = new Vector3(0f, 1.82f, 0f);
        canopy.transform.localScale = new Vector3(1.0f, 0.35f, 1.0f);
        foreach (var go in new[] { stick, canopy })
        {
            Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.SetPropertyBlock(block);
        }
        root.gameObject.SetActive(false);
        return root;
    }

    /// <summary>Stop at the kerb before stepping onto a crossing until it is safe and polite to go.</summary>
    void HoldAtKerb()
    {
        bool wait = false;
        if (onCrossing == null && agent.hasPath)
        {
            foreach (ZebraCrossing z in ZebraCrossing.All)
            {
                if (!z.Contains(agent.steeringTarget, 0.5f) || !z.Contains(transform.position, 2.5f)) continue;
                wait = !z.MayStepOut(car);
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
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 4f, NavMesh.AllAreas) && Reachable(hit.position))
            {
                agent.SetPath(walkPath);
                return;
            }
        }
    }

    NavMeshPath walkPath;

    /// <summary>A whole path to <paramref name="target"/> (not one that stops at the kerb because the road is in the way).</summary>
    bool Reachable(Vector3 target)
    {
        if (walkPath == null) walkPath = new NavMeshPath();
        return agent.CalculatePath(target, walkPath) && walkPath.status == NavMeshPathStatus.PathComplete;
    }

    bool TryNearestCrossing(out ZebraCrossing nearest)
    {
        nearest = null;
        float best = crossingSearchRadius;
        foreach (ZebraCrossing z in ZebraCrossing.All)
        {
            if (z == lastCrossing && Time.time - lastCrossingTime < sameCrossingCooldown) continue;   // no back and forth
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
            lastCrossing = z;
            lastCrossingTime = Time.time;
            z.SetWalking(this, true);
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (onCrossing != null && other.TryGetComponent(out ZebraCrossing z) && z == onCrossing)
        {
            z.SetWalking(this, false);
            onCrossing = null;
        }
    }

    void OnDisable()
    {
        if (onCrossing != null) onCrossing.SetWalking(this, false);
        onCrossing = null;
    }

    float Range(float min, float max) => min + (float)random.NextDouble() * (max - min);
}
