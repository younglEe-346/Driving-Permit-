using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Now and then an ambulance with its siren on comes up behind the player (exam and free drive).
/// The player should slow down and keep right; it then goes round them. Staying in its way is a
/// Minor fault (<see cref="EmergencyRule"/>). It leaves the town after a while.
/// Off in tests (they turn it on when they need it).
/// </summary>
public class AmbulanceDispatcher : MonoBehaviour
{
    [SerializeField] TrafficNetwork network;
    [SerializeField] AICar prefab;
    [SerializeField] CarState player;
    [SerializeField] ExamRunner runner;
    [SerializeField] ExaminerVoice voice;
    [SerializeField] float firstAfter = 70f;
    [SerializeField] Vector2 every = new Vector2(150f, 220f);
    [SerializeField] float spawnBehind = 70f;
    [SerializeField] float lifeSeconds = 100f;

    readonly EmergencyRule rule = new EmergencyRule();
    AICar current;
    float nextAt, age;
    bool warned, wasClose;
    readonly System.Random random = new System.Random(5);

    /// <summary>Tests: allow the ambulance in batch mode.</summary>
    public static bool AllowInTests;
    public AICar Current => current;
    public bool CloseBehind { get; private set; }
    public EmergencyRule Rule => rule;

    void Awake()
    {
        bool ok = Guard.Assigned(this, network, nameof(network)) & Guard.Assigned(this, prefab, nameof(prefab))
                & Guard.Assigned(this, player, nameof(player)) & Guard.Assigned(this, runner, nameof(runner));
        if (!ok) { enabled = false; return; }
        nextAt = firstAfter;
    }

    void Start()
    {
        runner.Register(rule);
        var mode = ModeDirector.Instance != null ? ModeDirector.Instance.Mode : GameSession.Mode.Exam;
        if (mode == GameSession.Mode.Mission) enabled = false;
    }

    // free drive is calm unless the player turned the emergency vehicles on in the settings
    bool Allowed => (!Application.isBatchMode || GameSession.Autoplay || AllowInTests)
                    && (AllowInTests || ModeDirector.Instance == null || ModeDirector.Instance.Mode != GameSession.Mode.FreeDrive || GameSession.FreeDriveEmergency);

    void Update()
    {
        if (runner.IsFinished) return;
        if (current == null)
        {
            if (!Allowed || AllowInTests || DemoMode.On) return;   // tests and the demo video call SpawnNow themselves
            nextAt -= Time.deltaTime;
            if (nextAt <= 0f) { nextAt = Mathf.Lerp(every.x, every.y, (float)random.NextDouble()); SpawnNow(); }
            return;
        }
        age += Time.deltaTime;
        float far = Flat(current.transform.position - player.Position);
        if (age > lifeSeconds || (age > 15f && far > 170f))
        {
            if (wasClose && !rule.Given) Records.AddCount("ambulance");
            Destroy(current.gameObject); current = null; CloseBehind = false;
        }
    }

    void FixedUpdate()
    {
        if (current == null || runner.IsFinished) return;
        Vector3 fwd = player.Forward;
        Vector3 rel = current.transform.position - player.Position;
        float along = Vector3.Dot(rel, fwd);
        float side = Vector3.Dot(rel, Vector3.Cross(Vector3.up, fwd));
        CloseBehind = along < -2f && along > -32f && Mathf.Abs(side) < 3.2f && Vector3.Dot(current.transform.forward, fwd) > 0.7f;
        wasClose |= CloseBehind;
        if (CloseBehind && !warned) { warned = true; if (voice != null) voice.Say("ambulance"); }
        rule.Track(CloseBehind, player.SpeedKmh, Time.fixedDeltaTime, runner.Snapshot());
    }

    /// <summary>Puts an ambulance on the road about <see cref="spawnBehind"/> m behind the player, same direction.</summary>
    public bool SpawnNow()
    {
        if (current != null) Destroy(current.gameObject);
        if (!FindLaneBehind(network, player, spawnBehind, out int bestLane, out float bestS)) return false;
        current = Instantiate(prefab, transform);
        current.name = "Ambulance";
        current.Init(network, bestLane, bestS, random.Next(), startSpeed: 10f);
        age = 0f;
        warned = false;
        wasClose = false;
        rule.NewVehicle();
        return true;
    }

    /// <summary>A lane point behind the player, same direction, about <paramref name="spawnBehind"/> m back (police too).</summary>
    public static bool FindLaneBehind(TrafficNetwork network, CarState player, float spawnBehind, out int bestLane, out float bestS)
    {
        Vector3 fwd = player.Forward;
        Vector3 side = Vector3.Cross(Vector3.up, fwd);
        bestLane = -1;
        bestS = 0f;
        float bestCost = float.PositiveInfinity;
        for (int lane = 0; lane < network.LaneCount; lane++)
        {
            if (network.Info(lane).junction >= 0) continue;
            float len = network.Path(lane).Length;
            for (float s = 4f; s < len - 4f; s += 4f)
            {
                Vector3 p = network.PointOn(lane, s, out Vector3 dir);
                if (Vector3.Dot(dir, fwd) < 0.8f) continue;
                Vector3 rel = p - player.Position;
                float along = Vector3.Dot(rel, fwd), across = Mathf.Abs(Vector3.Dot(rel, side));
                if (along > -35f || along < -160f || across > 60f) continue;     // behind, not too far
                // best: right behind on the player's own road, about spawnBehind back
                float cost = Mathf.Abs(along + spawnBehind) + 4f * across;
                if (cost < bestCost) { bestCost = cost; bestLane = lane; bestS = s; }
            }
        }
        return bestLane >= 0;
    }

    static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
}
