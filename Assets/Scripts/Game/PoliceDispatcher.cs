using System.Collections.Generic;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Free drive only: the police chase.
///   * Speed past a camera, drive far over the limit, or commit a serious fault (red light, hit a
///     pedestrian, crash...) and a police car with lights and siren comes up behind you.
///   * Pull over and stop: you are fined (saved in the records) and the police drive off.
///   * Do not stop and the chase grows, one star every <see cref="escalateEvery"/> s:
///     1 star one car behind, 2 stars a second car, 3 stars a roadblock ahead too.
///     The cars ignore lights and steer towards you at every junction.
///   * Boxed in (a police car ahead and one behind) or stopped near them: BUSTED. Your car is held
///     still for a few seconds and the fine is doubled if you ran.
///   * Lose them (far away for 12 s) and the chase is over, no fine.
/// </summary>
public class PoliceDispatcher : MonoBehaviour
{
    [SerializeField] TrafficNetwork network;
    [SerializeField] AICar prefab;
    [SerializeField] CarState player;
    [SerializeField] ExamRunner runner;
    [SerializeField] SpeedLimitChecker limits;
    [SerializeField] float spawnBehind = 60f;
    [SerializeField] float escalateEvery = 14f;
    [SerializeField] float wayOverKmh = 20f;
    [SerializeField] float escapeDistance = 130f;
    [Tooltip("Out of their sight and this far: the chase starts to cool down.")]
    [SerializeField] float hiddenDistance = 60f;
    [Tooltip("Seconds you must stay lost before the police give up.")]
    [SerializeField] float evadeSeconds = 10f;

    public static bool AllowInTests;
    readonly List<AICar> cars = new List<AICar>();
    readonly HashSet<AICar> blocks = new HashSet<AICar>();
    float age, stoppedFor, overFor, cooldown, farFor, leaveAt, nextEscalate;
    float offenceKmh, offenceLimit;
    int offenceFine;
    string offenceText;
    bool done, close;
    readonly System.Random random = new System.Random(9);

    public AICar Current => cars.Count > 0 ? cars[0] : null;
    public int CarCount => cars.Count;
    public bool CloseBehind => close;
    public int Fine { get; private set; }
    /// <summary>Chase level 0 to 3 (stars).</summary>
    public int Level { get; private set; }
    public bool Busted { get; private set; }
    public bool Escaped { get; private set; }
    public bool Active => cars.Count > 0 && !done;
    /// <summary>Seconds left to lose the police (counts down while you are out of reach), -1 when they are on you.</summary>
    public float EvadeLeft { get; private set; } = -1f;

    bool Allowed
    {
        get
        {
            if (Application.isBatchMode && !AllowInTests && !GameSession.Autoplay) return false;
            var mode = ModeDirector.Instance != null ? ModeDirector.Instance.Mode : GameSession.Mode.Exam;
            return (mode == GameSession.Mode.FreeDrive && GameSession.RoadEvents && GameSession.FreeDriveEmergency) || AllowInTests;
        }
    }

    void Awake()
    {
        Guard.Present(this, network, nameof(network));
        Guard.Present(this, prefab, nameof(prefab));
        Guard.Present(this, player, nameof(player));
        Guard.Present(this, runner, nameof(runner));
        Guard.Present(this, limits, nameof(limits));
    }

    void OnEnable()
    {
        SpeedCamera.Flashed += OnFlashed;
        if (runner != null) runner.FaultRecorded += OnFault;
    }

    void OnDisable()
    {
        SpeedCamera.Flashed -= OnFlashed;
        if (runner != null) runner.FaultRecorded -= OnFault;
        if (DriverHud.Instance != null) DriverHud.Instance.Wanted = 0;
    }

    void OnFlashed(SpeedCamera cam, float kmh, float limit) { if (Allowed) Call(kmh, limit); }

    void OnFault(Fault f)
    {
        if (!Allowed || f.Severity != Severity.Serious) return;
        bool violent = f.Rule == PedestrianRule.RuleName || f.Rule == CollisionRule.RuleName;
        bool traffic = f.Rule == RedLightRule.RuleName || f.Rule == StopSignRule.RuleName || f.Rule == SpeedLimitRule.RuleName;
        if (!violent && !traffic) return;
        if (Active) { Escalate(); return; }
        Pursue(f.Description, violent ? 2 : 1, violent ? 800 : 500);
    }

    /// <summary>Sends the police for a speeding offence (if none is coming already).</summary>
    public bool Call(float kmh, float limit)
    {
        if (!Pursue($"{kmh:0} km/h in a {limit:0} zone", 1, 0)) return false;
        offenceKmh = kmh;
        offenceLimit = limit;
        return true;
    }

    /// <summary>Starts a chase at <paramref name="startLevel"/> stars. <paramref name="fine"/> 0 = by speed over the limit.</summary>
    public bool Pursue(string what, int startLevel, int fine)
    {
        if (Active || cooldown > 0f || network == null || player == null) return false;
        if (!SpawnBehind(spawnBehind, 12f)) return false;
        ExaminerVoice.Line("police", 1f);
        offenceText = what;
        offenceFine = fine;
        offenceKmh = offenceLimit = 0f;
        age = 0f; stoppedFor = 0f; farFor = 0f; done = false; Busted = false; Escaped = false;
        Level = 1;
        nextEscalate = escalateEvery;
        DriverHud.Hint(GameSession.T("Police behind you! Pull over to the right and stop", "Police ! Rangez-vous à droite et arrêtez-vous"), 6f);
        while (Level < startLevel) Escalate();
        Publish();
        return true;
    }

    bool SpawnBehind(float back, float startSpeed)
    {
        if (!AmbulanceDispatcher.FindLaneBehind(network, player, back, out int lane, out float s)) return false;
        AICar c = Instantiate(prefab, transform);
        c.name = "Police car";
        c.ChaseTarget = player.transform;      // before Init, so the first route already heads for the suspect
        c.Init(network, lane, s, random.Next(), startSpeed);
        c.IgnoreSignals = true;
        cars.Add(c);
        return true;
    }

    // A lane point ahead of the player on the same heading, about 'ahead' metres in front.
    bool SpawnAhead(float ahead)
    {
        Vector3 fwd = player.Forward;
        Vector3 side = Vector3.Cross(Vector3.up, fwd);
        int bestLane = -1;
        float bestS = 0f, bestCost = float.PositiveInfinity;
        for (int lane = 0; lane < network.LaneCount; lane++)
        {
            if (network.Info(lane).junction >= 0) continue;
            float len = network.Path(lane).Length;
            for (float s = 6f; s < len - 6f; s += 4f)
            {
                Vector3 p = network.PointOn(lane, s, out Vector3 dir);
                if (Vector3.Dot(dir, fwd) < 0.8f) continue;
                Vector3 rel = p - player.Position;
                float along = Vector3.Dot(rel, fwd), across = Mathf.Abs(Vector3.Dot(rel, side));
                if (along < 50f || along > 170f || across > 25f) continue;
                float cost = Mathf.Abs(along - ahead) + 6f * across;
                if (cost < bestCost) { bestCost = cost; bestLane = lane; bestS = s; }
            }
        }
        if (bestLane < 0) return false;
        AICar c = Instantiate(prefab, transform);
        c.name = "Police roadblock";
        c.Init(network, bestLane, bestS, random.Next(), 0f);
        c.IgnoreSignals = true;
        c.HoldStill = true;
        cars.Add(c);
        blocks.Add(c);
        return true;
    }

    void Escalate()
    {
        if (Level >= 3) return;
        Level++;
        nextEscalate = age + escalateEvery;
        if (Level == 2) SpawnBehind(spawnBehind + 45f, 14f);
        else if (!SpawnAhead(110f)) SpawnBehind(spawnBehind + 90f, 14f);
        ExaminerVoice.Line("police", 0.5f);
        DriverHud.Hint(GameSession.T($"Police chase level {Level}: more cars! Stop the car", $"Poursuite niveau {Level} : plus de voitures ! Arrêtez-vous"), 4f);
        Publish();
    }

    /// <summary>Does any police car have a clear line to the player (no building in between)?</summary>
    bool Seen()
    {
        Vector3 eye = player.Position + Vector3.up * 1.4f;
        foreach (AICar c in cars)
            if (c != null && !Physics.Linecast(eye, c.transform.position + Vector3.up * 1.4f, ~0, QueryTriggerInteraction.Ignore)) return true;
        return false;
    }

    void Publish()
    {
        if (done && DriverHud.Instance != null) DriverHud.Instance.Evade = -1f;
        if (DriverHud.Instance != null) DriverHud.Instance.Wanted = done ? 0 : Level;
    }

    void Update()
    {
        if (cooldown > 0f) cooldown -= Time.deltaTime;
        if (cars.Count == 0)
        {
            if (!Allowed || limits == null || player == null) return;
            overFor = player.SpeedKmh > limits.LimitKmh + wayOverKmh ? overFor + Time.deltaTime : 0f;
            if (overFor > 5f) { overFor = 0f; Call(player.SpeedKmh, limits.LimitKmh); }
            return;
        }
        cars.RemoveAll(c => c == null);
        age += Time.deltaTime;

        float nearest = float.PositiveInfinity;
        bool boxFront = false, boxBack = false;
        close = false;
        Vector3 fwd = player.Forward;
        Vector3 side = Vector3.Cross(Vector3.up, fwd);
        foreach (AICar c in cars)
        {
            Vector3 rel = c.transform.position - player.Position;
            float flat = new Vector2(rel.x, rel.z).magnitude;
            nearest = Mathf.Min(nearest, flat);
            float along = Vector3.Dot(rel, fwd), across = Mathf.Abs(Vector3.Dot(rel, side));
            if (across < 5f && along < 0f && along > -45f) close = true;
            if (across < 3.5f && along > 1.5f && along < 14f) boxFront = true;
            if (across < 3.5f && along < -1.5f && along > -14f) boxBack = true;
            // a roadblock the player has passed joins the chase
            if (blocks.Contains(c) && along < -15f && !done) { c.HoldStill = false; c.ChaseTarget = player.transform; blocks.Remove(c); }
        }

        if (!done)
        {
            if (player.IsStopped && nearest < 18f) stoppedFor += Time.deltaTime; else stoppedFor = 0f;
            if (stoppedFor > 1.5f) Bust();
            else if (Level >= 2 && boxFront && boxBack && player.SpeedKmh < 30f) Bust();
            else if (age > nextEscalate && player.SpeedKmh > 12f) Escalate();

            bool lost = nearest > escapeDistance || (nearest > hiddenDistance && !Seen());
            farFor = lost ? farFor + Time.deltaTime : Mathf.Max(0f, farFor - Time.deltaTime * 2f);
            EvadeLeft = farFor > 0.3f ? Mathf.Max(0f, evadeSeconds - farFor) : -1f;
            if (DriverHud.Instance != null) DriverHud.Instance.Evade = EvadeLeft;
            if (farFor > evadeSeconds || age > 240f) Lose();
        }
        else if (Time.time > leaveAt)
        {
            foreach (AICar c in cars) { c.HoldStill = false; c.ChaseTarget = null; c.IgnoreSignals = false; }
            if (nearest > 150f || age > 400f) Clear();
        }
        if (age > 400f) Clear();
    }

    void Bust()
    {
        done = true;
        Busted = true;
        cooldown = 60f;
        int times = Level >= 2 ? 2 : 1;
        Ticket(times);
        CarInput.LockedUntil = Time.time + 4f;
        leaveAt = Time.time + 5f;
        foreach (AICar c in cars) { c.ChaseTarget = null; c.HoldStill = true; blocks.Remove(c); }      // they stop where they are, around you
        if (Level >= 2) DriverHud.Hint(GameSession.T("BUSTED! The police stopped your car", "ARRÊTÉ ! La police a immobilisé votre voiture"), 6f);
        Level = 0;
        Publish();
    }

    void Lose()
    {
        done = true;
        Escaped = true;
        cooldown = 40f;
        Records.AddCount("escaped");
        DriverHud.Hint(GameSession.T("You lost the police", "Vous avez semé la police"), 5f);
        leaveAt = Time.time;
        Level = 0;
        EvadeLeft = -1f;
        Publish();
    }

    void Clear()
    {
        foreach (AICar c in cars) if (c != null) Destroy(c.gameObject);
        cars.Clear();
        blocks.Clear();
        close = false;
        done = false;
        Level = 0;
        EvadeLeft = -1f;
        Publish();
    }

    void Ticket(int times)
    {
        int over = Mathf.Max(0, Mathf.RoundToInt(offenceKmh - offenceLimit));
        int amount = offenceFine > 0 ? offenceFine * times : (over > 30 ? 700 : over > 20 ? 400 : 300) * times;
        Fine += amount;
        Records.AddFine(amount);
        string en, fr;
        if (offenceKmh > 0f)
        {
            en = times == 1 ? $"Police: {offenceKmh:0} km/h in a {offenceLimit:0} zone. Fine {amount} DH. Drive safely!"
                            : $"You did not stop for the police: fine doubled, {amount} DH";
            fr = times == 1 ? $"Police : {offenceKmh:0} km/h pour {offenceLimit:0}. Amende {amount} DH. Prudence !"
                            : $"Refus d'obtempérer : amende doublée, {amount} DH";
        }
        else
        {
            en = times == 1 ? $"Police: {offenceText}. Fine {amount} DH." : $"Failure to stop: {offenceText}. Fine {amount} DH.";
            fr = times == 1 ? $"Police : amende de {amount} DH." : $"Refus d'obtempérer : amende de {amount} DH.";
        }
        DriverHud.Hint(GameSession.T(en, fr), 7f);
        if (runner != null && !runner.IsFinished) runner.AddNote(en);
    }
}
