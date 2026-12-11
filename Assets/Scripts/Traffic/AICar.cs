using System.Collections.Generic;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// One AI car. It drives along the lanes of the TrafficNetwork by distance (a kinematic body:
/// no wheel physics, so 12 of them cost almost nothing) and decides its speed every physics step
/// with the Intelligent Driver Model (FollowingModel). The nearest of these is its "obstacle":
///   * the AI car ahead on its route (exact, from the network's lane registry),
///   * the player's car or a pedestrian on its path (an overlap test filtered against the path),
///   * a red or amber light it can stop for, a STOP sign it has not stopped at yet,
///   * a zebra crossing with someone on it,
///   * a junction it may not enter yet (taken by another AI car, the player inside, or no room after it).
/// It never drives into what is ahead: the closer and faster it closes in, the harder it brakes.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class AICar : MonoBehaviour
{
    [Header("Size (set by the builder from the model)")]
    [SerializeField] float halfLength = 2.15f;
    [SerializeField] float halfWidth = 0.9f;
    [SerializeField] float wheelBase = 2.6f;

    [Header("Driver (Intelligent Driver Model)")]
    [SerializeField] float maxAccel = 2f;
    [SerializeField] float comfortDecel = 3f;
    [SerializeField] float minGap = 2.5f;
    [SerializeField] float timeHeadway = 1.4f;
    [SerializeField] float maxDecel = 8f;
    [Tooltip("Each driver keeps the limit times a random factor in this range.")]
    [SerializeField] Vector2 speedFactor = new Vector2(0.85f, 1.02f);
    [Tooltip("Gentle deceleration used to slow down before a bend, m/s².")]
    [SerializeField] float bendDecel = 1.5f;
    [SerializeField] float stopSignSeconds = 1.2f;

    [Header("Looking ahead")]
    [SerializeField] float lookAheadMin = 12f;
    [Tooltip("Layers searched for the player's car and pedestrians (not zones, not wheel colliders).")]
    [SerializeField] LayerMask obstacleMask = ~0;

    [Header("Visuals")]
    [SerializeField] Transform[] wheels;            // FL, FR, RL, RR
    [SerializeField] float wheelRadius = 0.33f;
    [SerializeField] Renderer[] brakeLamps;
    [SerializeField] Material lampOff;
    [Tooltip("Dim red: at night.")]
    [SerializeField] Material tailOn;
    [SerializeField] Material brakeOn;
    [Tooltip("Glowing headlamp glass, shown at night only.")]
    [SerializeField] GameObject[] headlampLenses;
    [SerializeField] GameObject[] leftIndicators;
    [SerializeField] GameObject[] rightIndicators;
    [Tooltip("Start indicating this many metres before a turn.")]
    [SerializeField] float indicateMetres = 35f;
    [Header("Bus (0 = not a bus)")]
    [Tooltip("A bus pulls up at a stop about every this many metres (never in a junction).")]
    [SerializeField] float busStopEvery = 0f;
    [SerializeField] float busStopSeconds = 7f;
    [Header("Emergency vehicle")]
    [Tooltip("Ambulance: when the player has slowed down or stopped in its way, it goes round them.")]
    [SerializeField] bool emergency;
    [SerializeField] float passOffset = 2.4f;

    TrafficNetwork network;
    FollowingModel driver;
    Rigidbody body;
    System.Random random;
    readonly List<int> route = new List<int>(8);   // route[0] = current lane
    int previousLane = -1;
    float s;                 // metres along route[0], car centre
    float speed;
    float factor = 1f;
    int heldJunction = -1;
    bool stopDone;
    float stopTimer;
    bool committedLightStop;
    float wheelSpin;
    float steer;
    bool brakeLampsLit;
    int rearState = -1;          // 0 off, 1 tail (night), 2 brake
    int lensState = -1;
    int indicating;              // -1 left, 0 none, +1 right
    float blinkTimer;
    bool blinkLit;
    bool initialised;
    Quaternion[] wheelRest;
    readonly Collider[] overlap = new Collider[32];
    readonly Vector3[] ahead = new Vector3[24];
    readonly Vector3[] aheadDir = new Vector3[24];
    readonly float[] aheadDist = new float[24];

    public float DistanceAlong => s;
    public float HalfLength => halfLength;
    public float Speed => speed;
    public int Lane => route.Count > 0 ? route[0] : -1;
    public Vector3 Velocity => transform.forward * speed;
    public float Acceleration { get; private set; }
    public float Gap { get; private set; } = float.PositiveInfinity;
    public string WaitingFor { get; private set; } = "";
    public float WaitingSeconds { get; private set; }
    public bool BrakeLampsOn => brakeLampsLit;
    public int HeldJunction => heldJunction;
    public bool IsBus => busStopEvery > 0f;
    public bool IsEmergency => emergency;
    /// <summary>Bus: seconds waited at the current stop (0 while driving).</summary>
    public float AtStopSeconds => dwell;
    /// <summary>Ambulance: metres it has moved out to go round the player.</summary>
    public float Lateral => lateral;

    /// <summary>Police pursuit: steer the route towards this transform at every junction.</summary>
    Transform chaseTarget;
    public Transform ChaseTarget
    {
        get => chaseTarget;
        set
        {
            chaseTarget = value;
            // a police car pulls away much harder than traffic
            driver = value != null ? new FollowingModel(Mathf.Max(maxAccel, 5.5f), comfortDecel, Mathf.Min(minGap, 2f), 0.45f, maxDecel)
                                   : new FollowingModel(maxAccel, comfortDecel, minGap, timeHeadway, maxDecel);
        }
    }
    /// <summary>Police pursuit: no stopping for lights and STOP signs.</summary>
    public bool IgnoreSignals { get; set; }
    /// <summary>Roadblock: stand still where it is.</summary>
    public bool HoldStill { get => holdStill || Time.time < stopUntil; set => holdStill = value; }
    bool holdStill;
    float stopUntil;
    bool hazardsLit;

    /// <summary>Hit by the player: stop where it is for a few seconds with the hazard lights on.</summary>
    public void StopAfterHit(float seconds)
    {
        if (emergency || ChaseTarget != null) return;
        stopUntil = Mathf.Max(stopUntil, Time.time + seconds);
    }

    public bool HazardsOn => Time.time < stopUntil;

    float odo, nextStop, dwell, lateral, wantLateral, passHold, nextHonk;
    AudioSource horn;
    static AudioClip hornClip;

    /// <summary>Stuck behind the player's car for a few seconds: a short, polite honk.</summary>
    void MaybeHonk()
    {
        if (emergency || WaitingSeconds < 3f || WaitingFor != "player's car" || Time.time < nextHonk) return;
        nextHonk = Time.time + 5f + (float)random.NextDouble() * 4f;
        if (horn == null)
        {
            horn = gameObject.AddComponent<AudioSource>();
            horn.spatialBlend = 1f;
            horn.rolloffMode = AudioRolloffMode.Linear;
            horn.minDistance = 5f;
            horn.maxDistance = 70f;
            horn.volume = 0.5f;
            horn.playOnAwake = false;
            if (hornClip == null)
            {
                const int rate = 22050, n = rate * 4 / 10;
                var data = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)rate, env = Mathf.Min(1f, i / 400f) * Mathf.Min(1f, (n - i) / 600f);
                    data[i] = 0.35f * env * (Mathf.Sin(2f * Mathf.PI * 420f * t) + 0.8f * Mathf.Sin(2f * Mathf.PI * 530f * t));
                }
                hornClip = AudioClip.Create("AI horn", n, 1, rate, false);
                hornClip.SetData(data, 0);
            }
            horn.clip = hornClip;
        }
        horn.pitch = 0.9f + (float)random.NextDouble() * 0.25f;
        horn.Play();
    }


    void Awake()
    {
        Guard.Filled(this, wheels, nameof(wheels));
        Guard.Filled(this, brakeLamps, nameof(brakeLamps));
        Guard.Present(this, lampOff, nameof(lampOff));
        Guard.Present(this, tailOn, nameof(tailOn));
        Guard.Present(this, brakeOn, nameof(brakeOn));
        Guard.Filled(this, headlampLenses, nameof(headlampLenses));
        Guard.Filled(this, leftIndicators, nameof(leftIndicators));
        Guard.Filled(this, rightIndicators, nameof(rightIndicators));
        body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        driver = new FollowingModel(maxAccel, comfortDecel, minGap, timeHeadway, maxDecel);
        if (wheels != null)
        {
            wheelRest = new Quaternion[wheels.Length];
            for (int i = 0; i < wheels.Length; i++) if (wheels[i] != null) wheelRest[i] = wheels[i].localRotation;
        }
    }

    /// <summary>Put the car on <paramref name="lane"/> at <paramref name="distance"/> metres and start driving.</summary>
    public void Init(TrafficNetwork net, int lane, float distance, int seed, float startSpeed = 0f)
    {
        if (network != null) Leave();
        network = net;
        random = new System.Random(seed);
        factor = Mathf.Lerp(speedFactor.x, speedFactor.y, (float)random.NextDouble());
        route.Clear();
        route.Add(lane);
        previousLane = -1;
        s = distance;
        speed = startSpeed;
        heldJunction = -1;
        stopDone = false;
        stopTimer = 0f;
        committedLightStop = false;
        WaitingSeconds = 0f;
        ExtendRoute();
        network.Enter(this, lane);
        Pose(out Vector3 pos, out Quaternion rot);
        transform.SetPositionAndRotation(pos, rot);
        body.position = pos;
        body.rotation = rot;
        initialised = true;
        odo = 0f;
        dwell = 0f;
        nextStop = busStopEvery > 0f ? busStopEvery * (0.3f + 0.7f * (float)random.NextDouble()) : 0f;
        lateral = wantLateral = 0f;
    }

    void OnDisable() => Leave();

    void Leave()
    {
        if (network == null) return;
        network.Reservations.LeaveAll(this);
        if (route.Count > 0) network.Exit(this, route[0]);
        heldJunction = -1;
    }

    void FixedUpdate()
    {
        if (!initialised || network == null) return;
        float dt = Time.fixedDeltaTime;

        float v0 = HoldStill ? 0f : DesiredSpeed();
        FindObstacle(dt, out float gap, out float closing);
        float a = driver.Acceleration(speed, v0, gap, closing);
        if (gap < 0.15f && closing > 0f) { a = 0f; speed = 0f; }       // last-resort hard stop, never into it
        speed = Mathf.Max(0f, speed + a * dt);
        Acceleration = a;
        Gap = gap;
        WaitingSeconds = speed < 0.1f ? WaitingSeconds + dt : 0f;

        s += speed * dt;
        odo += speed * dt;
        lateral = Mathf.MoveTowards(lateral, wantLateral, 1.6f * dt);
        Advance();

        Pose(out Vector3 pos, out Quaternion rot);
        body.MovePosition(pos);
        body.MoveRotation(rot);
    }

    void Update()
    {
        if (!initialised) return;
        float dt = Time.deltaTime;
        bool night = network.IsNight;
        brakeLampsLit = Acceleration < -0.6f || (speed < 0.1f && Gap < 8f);
        int rear = brakeLampsLit ? 2 : night ? 1 : 0;
        if (rear != rearState && brakeLamps != null)
        {
            rearState = rear;
            Material m = rear == 2 ? brakeOn : rear == 1 ? tailOn : lampOff;
            if (m != null) foreach (Renderer r in brakeLamps) if (r != null) r.sharedMaterial = m;
        }
        int lens = night ? 1 : 0;
        if (lens != lensState) { lensState = lens; SetAll(headlampLenses, night); }
        Indicate(dt);
        MaybeHonk();
        AnimateWheels(dt);
    }

    /// <summary>Blink towards the next turn on the route when it is close (or while turning).</summary>
    void Indicate(float dt)
    {
        if (Time.time < stopUntil)
        {
            blinkTimer += dt;
            if (!hazardsLit || blinkTimer >= 0.4f)
            {
                if (hazardsLit) blinkLit = !blinkLit; else { hazardsLit = true; blinkLit = true; }
                blinkTimer = 0f;
                SetAll(leftIndicators, blinkLit);
                SetAll(rightIndicators, blinkLit);
            }
            return;
        }
        if (hazardsLit) { hazardsLit = false; indicating = 0; blinkLit = false; SetAll(leftIndicators, false); SetAll(rightIndicators, false); }
        int want = 0;
        float toStart = -s;
        for (int i = 0; i < route.Count && toStart < indicateMetres; i++)
        {
            int turn = network.Info(route[i]).turn;
            if (turn != 0) { want = turn; break; }
            if (i == 0 && network.Info(route[i]).junction >= 0) break;   // crossing straight: nothing to show
            toStart += network.Path(route[i]).Length;
        }
        if (want != indicating) { indicating = want; blinkTimer = 0f; blinkLit = want != 0; ApplyIndicators(); }
        if (indicating == 0) return;
        blinkTimer += dt;
        if (blinkTimer < 1f / 3f) return;     // 1.5 blinks per second
        blinkTimer -= 1f / 3f;
        blinkLit = !blinkLit;
        ApplyIndicators();
    }

    void ApplyIndicators()
    {
        SetAll(leftIndicators, blinkLit && indicating < 0);
        SetAll(rightIndicators, blinkLit && indicating > 0);
    }

    static void SetAll(GameObject[] objects, bool on)
    {
        if (objects == null) return;
        foreach (GameObject o in objects) if (o != null && o.activeSelf != on) o.SetActive(on);
    }

    public int Indicating => indicating;

    /// <summary>Demo autopilot: picks the next lane at a fork instead of chance (null = chance).</summary>
    public System.Func<int[], int> Chooser { get; set; }
    /// <summary>Demo autopilot: scales the lane speed limits (1 = the limit).</summary>
    public float SpeedFactor { get => factor; set => factor = value; }
    /// <summary>Point and direction <paramref name="offset"/> metres from the car centre along its route.</summary>
    public Vector3 PointAlongRoute(float offset, out Vector3 dir) => RoutePoint(offset, out dir);
    /// <summary>Lanes the car will drive next (the first is the one it is on).</summary>
    public IReadOnlyList<int> Route => route;

    // ------------------------------------------------------------------ route

    void ExtendRoute()
    {
        // Always know the lanes up to the first ordinary lane after a junction (to check there is room).
        for (int guard = 0; guard < 16 && (route.Count < 3 || network.Info(route[route.Count - 1]).junction >= 0); guard++)
        {
            int[] next = network.Info(route[route.Count - 1]).next;
            if (next == null || next.Length == 0) break;
            route.Add(PickNext(next));
        }
    }

    int PickNext(int[] next)
    {
        if (Chooser != null && next.Length > 1) return Chooser(next);
        if (ChaseTarget == null || next.Length == 1) return next[random.Next(next.Length)];
        int best = next[0];
        float bestD = float.PositiveInfinity;
        Vector3 target = ChaseTarget.position;
        if (suspect == null) suspect = ChaseTarget.GetComponentInParent<CarState>();
        if (suspect != null) target += ChaseTarget.forward * (suspect.SpeedKmh / 3.6f * 2f);
        foreach (int lane in next)
        {
            Vector3 end = network.PointOn(lane, network.Path(lane).Length, out Vector3 dir);
            float d = (end + dir * 20f - target).sqrMagnitude;       // where this lane leads, against where the suspect is going
            if (network.Info(lane).turn != 0) d = d * 1.8f + 400f;     // a turn only when it clearly leads to them
            if (d < bestD) { bestD = d; best = lane; }
        }
        return best;
    }

    void Advance()
    {
        while (route.Count > 1 && s > network.Path(route[0]).Length)
        {
            s -= network.Path(route[0]).Length;
            network.Exit(this, route[0]);
            previousLane = route[0];
            route.RemoveAt(0);
            network.Enter(this, route[0]);
            stopDone = false;
            stopTimer = 0f;
            committedLightStop = false;
            if (heldJunction >= 0 && network.Info(route[0]).junction != heldJunction)
            {
                network.Reservations.Leave(heldJunction, this);
                heldJunction = -1;
            }
            ExtendRoute();
        }
        if (route.Count == 1) s = Mathf.Min(s, network.Path(route[0]).Length);   // dead end without a way on
    }

    /// <summary>Point and direction <paramref name="offset"/> metres from the car centre along its route.</summary>
    Vector3 RoutePoint(float offset, out Vector3 dir)
    {
        float d = s + offset;
        if (d < 0f && previousLane >= 0)
        {
            float len = network.Path(previousLane).Length;
            return network.PointOn(previousLane, len + d, out dir);
        }
        for (int i = 0; i < route.Count; i++)
        {
            float len = network.Path(route[i]).Length;
            if (d <= len || i == route.Count - 1) return network.PointOn(route[i], d, out dir);
            d -= len;
        }
        dir = transform.forward;
        return transform.position;
    }

    void Pose(out Vector3 pos, out Quaternion rot)
    {
        Vector3 front = RoutePoint(wheelBase * 0.5f, out _);
        Vector3 rear = RoutePoint(-wheelBase * 0.5f, out Vector3 rearDir);
        Vector3 heading = front - rear;
        if (heading.sqrMagnitude < 0.01f) heading = rearDir;
        pos = (front + rear) * 0.5f;
        rot = Quaternion.LookRotation(heading.normalized, Vector3.up);
        if (lateral != 0f) pos += rot * Vector3.right * lateral;
    }

    // ------------------------------------------------------------------ speed choice

    CarState suspect;
    float pursuitSpeed;

    /// <summary>Police: the speed that closes on the suspect (match their speed plus a catch-up), 0 when not chasing or the suspect is behind.</summary>
    float PursuitSpeed()
    {
        if (ChaseTarget == null || HoldStill) return 0f;
        if (suspect == null) suspect = ChaseTarget.GetComponentInParent<CarState>();
        if (suspect == null) return 0f;
        Vector3 rel = ChaseTarget.position - transform.position;
        rel.y = 0f;
        float along = Vector3.Dot(rel, transform.forward);
        float pv = Mathf.Abs(suspect.SpeedKmh) / 3.6f;
        if (along < -5f) return 0f;                                         // suspect behind: the route will turn round
        float dist = rel.magnitude;
        float v = pv + Mathf.Clamp((dist - 9f) * 0.6f, -pv, 16f);           // close the gap, then sit just behind
        return Mathf.Clamp(v, 0f, 42f);                                     // 150 km/h at most
    }

    float LaneSpeed(int routeIndex)
    {
        TrafficNetwork.Lane info = network.Info(route[routeIndex]);
        float v = info.speedKmh / 3.6f * factor;
        if (pursuitSpeed > v && info.turn == 0) v = pursuitSpeed;     // police ignore the limit on straight roads
        return v;
    }

    float DesiredSpeed()
    {
        pursuitSpeed = PursuitSpeed();
        float v0 = LaneSpeed(0);
        float toEnd = network.Path(route[0]).Length - s;
        for (int i = 1; i < route.Count && i < 4; i++)
        {
            // Slow down in time for a slower lane ahead (a bend): v² = vNext² + 2·b·d.
            float vNext = LaneSpeed(i);
            v0 = Mathf.Min(v0, Mathf.Sqrt(vNext * vNext + 2f * bendDecel * Mathf.Max(0f, toEnd - halfLength)));
            toEnd += network.Path(route[i]).Length;
        }
        return v0;
    }

    float bestGap, bestClosing;
    string bestWhy;

    void Consider(float g, float otherSpeed, string what)
    {
        if (g < bestGap) { bestGap = g; bestClosing = speed - otherSpeed; bestWhy = what; }
    }

    void FindObstacle(float dt, out float gap, out float closing)
    {
        float front = s + halfLength;
        bestGap = float.PositiveInfinity;
        bestClosing = 0f;
        bestWhy = "";

        // 1. AI cars ahead on the route (exact) and occupied zebra crossings.
        float offset = 0f;     // distance from the start of route[0] to the start of route[i]
        for (int i = 0; i < route.Count && i < 4; i++)
        {
            int lane = route[i];
            foreach (AICar c in network.CarsOn(lane))
            {
                if (c == this || (i == 0 && c.s <= s)) continue;
                Consider(offset + c.s - c.halfLength - front, c.speed, "car ahead");
            }
            foreach (var (zebra, zs) in network.ZebrasOn(lane))
            {
                float g = offset + zs - front;
                if (zebra.IsOccupied && g > -0.5f) Consider(g, 0f, "pedestrian on the crossing");
            }
            offset += network.Path(lane).Length;
            if (offset - front > 80f) break;
        }

        // 1b. Police: never drive into or past the suspect, whatever lane they are in.
        if (ChaseTarget != null && suspect != null)
        {
            Vector3 rel = ChaseTarget.position - transform.position;
            rel.y = 0f;
            float along = Vector3.Dot(rel, transform.forward);
            float across = Mathf.Abs(Vector3.Dot(rel, transform.right));
            if (along > 0f && across < 5f) Consider(along - halfLength - 2.4f, Mathf.Max(0f, suspect.SpeedKmh / 3.6f), "suspect");
        }

        // 2. Stop line at the end of this lane: traffic light or STOP sign.
        TrafficNetwork.Lane info = network.Info(route[0]);
        float toLine = info.stopAt - front;
        bool lineBlocks = false;
        string lineWhy = "";
        if (info.trafficLight != null && toLine > -0.5f && !IgnoreSignals)
        {
            LightColor color = info.trafficLight.Color;
            if (color == LightColor.Green) committedLightStop = false;
            else if (committedLightStop || driver.StopsFor(color, toLine, speed)) committedLightStop = true;
            if (committedLightStop)
            {
                lineBlocks = true;
                lineWhy = color == LightColor.Red ? "red light" : "amber light";
                Consider(toLine + minGap - 0.5f, 0f, lineWhy);
            }
        }
        if (info.stopSign && !stopDone && toLine > -1f && !IgnoreSignals)
        {
            lineBlocks = true;
            lineWhy = "STOP sign";
            Consider(toLine + minGap - 0.4f, 0f, lineWhy);
            if (toLine < 2.5f && speed < 0.3f)
            {
                stopTimer += dt;
                if (stopTimer >= stopSignSeconds) stopDone = true;
            }
        }

        // 3. The junction after this lane: enter only when it is ours.
        if (route.Count > 1)
        {
            int j = network.Info(route[1]).junction;
            float toEnd = network.Path(route[0]).Length - front;
            if (j >= 0 && j != heldJunction && toEnd < Mathf.Max(15f, driver.ComfortStopDistance(speed) + 8f))
            {
                string wait = null;
                if (lineBlocks) wait = lineWhy;
                else if (ChaseTarget == null && network.PlayerInJunction(j)) wait = "player in the junction";     // police chase through (the "suspect" check keeps them off the bumper)
                else if (!network.Reservations.IsFree(j)) wait = "junction busy";
                else if (!RoomAfter(j)) wait = "no room after the junction";
                if (wait == null && network.Reservations.TryEnter(j, this)) heldJunction = j;
                else Consider(toEnd + minGap - 0.5f, 0f, wait ?? "junction busy");
            }
        }

        // 4. A bus stop: pull up, wait, go on.
        if (busStopEvery > 0f) BusStop(dt, info);

        // 5. The player's car and pedestrians on the path ahead.
        passHold -= dt;
        LookForBodies();
        wantLateral = passHold > 0f ? -passOffset : 0f;

        gap = bestGap;
        closing = bestClosing;
        WaitingFor = bestWhy;
    }

    void BusStop(float dt, TrafficNetwork.Lane info)
    {
        float toStop = nextStop - odo;
        float laneLeft = network.Path(route[0]).Length - s;
        // never in a junction, and well before the end of the lane (more room before lights and STOPs)
        float margin = info.trafficLight != null || info.stopSign ? 30f : 15f;
        if (info.junction >= 0 || toStop > laneLeft - margin)
        {
            if (toStop < 5f) nextStop = odo + 25f;      // too close to a junction: the next good spot
            return;
        }
        if (toStop > 40f) return;
        Consider(toStop + minGap - 0.5f, 0f, "bus stop");   // the model stops minGap short: aim past the spot
        if (toStop < 1.5f && speed < 0.2f)
        {
            dwell += dt;
            if (dwell >= busStopSeconds) { dwell = 0f; nextStop = odo + busStopEvery; }
        }
    }

    bool RoomAfter(int junction)
    {
        for (int i = 1; i < route.Count; i++)
        {
            int lane = route[i];
            if (network.Info(lane).junction == junction) continue;
            return network.HasRoomAtStart(lane, 2f * halfLength + minGap + 1f, this);
        }
        return true;
    }

    void LookForBodies()
    {
        float look = Mathf.Max(lookAheadMin, speed * 2.5f + 6f);
        int samples = Mathf.Min(ahead.Length, Mathf.CeilToInt(look / 1.5f) + 1);
        float step = look / (samples - 1);
        for (int k = 0; k < samples; k++)
        {
            ahead[k] = RoutePoint(halfLength + k * step, out aheadDir[k]);
            aheadDist[k] = k * step;
        }

        Vector3 mid = (ahead[0] + ahead[samples - 1]) * 0.5f;
        float radius = look * 0.5f + 3f;
        int n = Physics.OverlapSphereNonAlloc(mid, radius, overlap, obstacleMask, QueryTriggerInteraction.Ignore);
        for (int h = 0; h < n; h++)
        {
            Collider col = overlap[h];
            Rigidbody rb = col.attachedRigidbody;
            if (rb == null || rb == body) continue;

            float otherSpeed;
            string what;
            if (rb.TryGetComponent(out AICar _)) continue;             // AI cars: the lane registry is exact
            if (rb.TryGetComponent(out CarState _))
            {
                // an ambulance goes round a player who has slowed right down for it
                if (emergency && rb.linearVelocity.magnitude < 3f)
                {
                    passHold = 3f;
                    if (lateral <= -passOffset + 0.3f) continue;     // out of the lane: drive past
                }
                what = "player's car"; otherSpeed = 0f;
            }
            else if (rb.GetComponent<Civilian>() != null || rb.GetComponentInParent<Pedestrian>() != null) { what = "pedestrian"; otherSpeed = 0f; }
            else continue;

            for (int k = 0; k < samples; k++)
            {
                Vector3 p = ahead[k];
                Vector3 q = col.ClosestPoint(p + Vector3.up * 0.3f);
                Vector3 d = q - p;
                d.y = 0f;
                float along = Vector3.Dot(d, aheadDir[k]);
                float side = (d - aheadDir[k] * along).magnitude;
                if (side > halfWidth + 0.4f || along > step) continue;
                if (along < (k == 0 ? -0.5f : -step)) break;            // beside or behind the nose: not in the way
                if (what == "player's car") otherSpeed = Vector3.Dot(rb.linearVelocity, aheadDir[k]);
                Consider(Mathf.Max(0f, aheadDist[k] + along), otherSpeed, what);
                break;
            }
        }
    }

    // ------------------------------------------------------------------ visuals

    void AnimateWheels(float dt)
    {
        if (wheels == null || wheelRest == null) return;
        wheelSpin = (wheelSpin + speed * dt / Mathf.Max(0.05f, wheelRadius) * Mathf.Rad2Deg) % 360f;
        RoutePoint(wheelBase * 0.5f + 1.5f, out Vector3 dirAhead);
        float target = Mathf.Clamp(Vector3.SignedAngle(transform.forward, dirAhead, Vector3.up) * 1.5f, -35f, 35f);
        steer = Mathf.MoveTowards(steer, target, 90f * dt);
        for (int i = 0; i < wheels.Length; i++)
        {
            if (wheels[i] == null) continue;
            Quaternion turn = i < 2 ? Quaternion.Euler(0f, steer, 0f) : Quaternion.identity;
            wheels[i].localRotation = turn * wheelRest[i] * Quaternion.Euler(wheelSpin, 0f, 0f);
        }
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        if (!initialised) return;
        Gizmos.color = Color.magenta;
        for (int k = 0; k < ahead.Length; k++)
        {
            if (k > 0 && aheadDist[k] <= 0f) break;
            Gizmos.DrawWireSphere(ahead[k], 0.3f);
        }
    }
#endif
}
