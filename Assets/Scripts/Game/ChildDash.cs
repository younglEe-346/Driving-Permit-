using System.Collections;
using UnityEngine;

/// <summary>Marks the running child: hitting it counts as hitting a pedestrian (Serious).</summary>
public class RunningChild : MonoBehaviour { }

/// <summary>
/// Now and then a ball rolls into the road ahead and a child runs after it, stops in your lane
/// to pick it up, then runs back. Always far enough ahead to stop: the start point is at least
/// the stopping distance (1 s to react, 6 m/s²) plus a margin, never near a junction.
/// Exam and free drive; not in missions, off in tests unless asked for.
/// </summary>
public class ChildDash : MonoBehaviour
{
    [SerializeField] TrafficNetwork network;
    [SerializeField] CarState player;
    [SerializeField] ExamRunner runner;
    [SerializeField] GameObject childPrefab;
    [SerializeField] float firstAfter = 150f;
    [SerializeField] Vector2 every = new Vector2(240f, 360f);
    [SerializeField] float runSpeed = 3.2f;

    public static bool AllowInTests;
    readonly System.Random random = new System.Random(21);
    float nextAt;
    GameObject child, ball;
    bool inLane, praised;

    public GameObject Child => child;
    public bool ChildInLane => inLane;
    public int Stops { get; private set; }
    public float SpawnAhead { get; private set; }

    void Awake()
    {
        Guard.Present(this, network, nameof(network));
        Guard.Present(this, player, nameof(player));
        Guard.Present(this, runner, nameof(runner));
        Guard.Present(this, childPrefab, nameof(childPrefab));
    }

    void Start()
    {
        var mode = ModeDirector.Instance != null ? ModeDirector.Instance.Mode : GameSession.Mode.Exam;
        if (mode == GameSession.Mode.Mission || network == null || player == null || childPrefab == null) { enabled = false; return; }
        nextAt = firstAfter;
    }

    void Update()
    {
        if (runner != null && runner.IsFinished) return;
        if (child != null)
        {
            if (inLane && !praised && player.SpeedKmh < 8f && Vector3.Distance(player.Position, child.transform.position) < 30f)
            {
                praised = true;
                Stops++;
                Records.AddCount("child");
                DriverHud.Hint(GameSession.T("Good stop! Children can run out anywhere", "Bon arrêt ! Un enfant peut surgir n'importe où"), 4f);
            }
            return;
        }
        if (!ExtraChecks.On || !GameSession.RoadEvents || (Application.isBatchMode && !GameSession.Autoplay) || AllowInTests) return;
        nextAt -= Time.deltaTime;
        if (nextAt > 0f) return;
        nextAt = TrySpawn() ? Mathf.Lerp(every.x, every.y, (float)random.NextDouble()) : 4f;
    }

    /// <summary>Starts the event on the player's road ahead, if the road allows it.</summary>
    public bool TrySpawn()
    {
        if (child != null) return false;
        float v = Mathf.Max(player.SpeedKmh, 15f) / 3.6f;
        if (player.SpeedKmh > 75f) return false;
        float stop = v * 1.0f + v * v / (2f * 6f);
        float ahead = Mathf.Clamp(stop + 22f, 32f, 70f);
        if (!FindAhead(ahead, out Vector3 p, out Vector3 dir)) return false;
        SpawnAhead = ahead;
        StartCoroutine(Run(p, dir));
        return true;
    }

    bool FindAhead(float ahead, out Vector3 point, out Vector3 dir)
    {
        point = dir = Vector3.zero;
        Vector3 fwd = player.Forward;
        float best = 3.5f;
        int lane = -1; float bs = 0f;
        for (int l = 0; l < network.LaneCount; l++)
        {
            if (network.Info(l).junction >= 0) continue;
            float len = network.Path(l).Length;
            for (float s = 0f; s < len; s += 2f)
            {
                Vector3 q = network.PointOn(l, s, out Vector3 d);
                if (Vector3.Dot(d, fwd) < 0.9f) continue;
                float dist = Vector3.Distance(new Vector3(q.x, 0f, q.z), new Vector3(player.Position.x, 0f, player.Position.z));
                if (dist < best) { best = dist; lane = l; bs = s; }
            }
        }
        if (lane < 0) return false;
        float target = bs + ahead;
        if (target > network.Path(lane).Length - 18f) return false;        // too close to the junction at the end
        point = network.PointOn(lane, target, out dir);
        if (network.Info(lane).stopSign || network.Info(lane).trafficLight != null)
            if (target > network.Path(lane).Length - 30f) return false;
        return true;
    }

    IEnumerator Run(Vector3 lanePoint, Vector3 dir)
    {
        Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
        Vector3 kerb = lanePoint + right * 3.6f;
        kerb.y = 0f;
        Vector3 inLanePoint = new Vector3(lanePoint.x, 0f, lanePoint.z);
        praised = false;

        ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ball.name = "Ball";
        Destroy(ball.GetComponent<Collider>());
        ball.transform.localScale = Vector3.one * 0.3f;
        var r = ball.GetComponent<Renderer>();
        r.material.color = new Color(1f, 0.25f, 0.2f);
        Vector3 ballFrom = kerb + dir * 1.2f + Vector3.up * 0.15f;
        Vector3 ballTo = inLanePoint - right * 2.2f + dir * 1.2f + Vector3.up * 0.15f;

        child = Instantiate(childPrefab, kerb, Quaternion.LookRotation(-right));
        child.name = "Running child";
        child.SetActive(true);
        if (child.GetComponent<RunningChild>() == null) child.AddComponent<RunningChild>();
        var body = child.GetComponent<Rigidbody>();

        // the ball rolls out first
        for (float t = 0f; t < 1.3f; t += Time.deltaTime)
        {
            ball.transform.position = Vector3.Lerp(ballFrom, ballTo, t / 1.3f);
            ball.transform.Rotate(dir, -720f * Time.deltaTime, Space.World);
            yield return null;
        }
        yield return new WaitForSeconds(0.2f);
        // the child runs into the lane and stops there to pick it up (ball stops just past the lane)
        yield return Move(body, kerb, inLanePoint);
        inLane = true;
        yield return new WaitForSeconds(1.6f);
        inLane = false;
        Destroy(ball);
        child.transform.rotation = Quaternion.LookRotation(right);
        yield return Move(body, inLanePoint, kerb);
        yield return new WaitForSeconds(5f);
        Destroy(child);
        child = null;
    }

    IEnumerator Move(Rigidbody body, Vector3 from, Vector3 to)
    {
        var anim = child.GetComponent<CivilianAnimator>();
        float d = Vector3.Distance(from, to);
        for (float t = 0f; t < d / runSpeed; t += Time.fixedDeltaTime)
        {
            Vector3 p = Vector3.Lerp(from, to, t * runSpeed / d);
            if (body != null) body.MovePosition(p); else child.transform.position = p;
            if (anim != null) anim.ExternalSpeed = runSpeed;
            yield return new WaitForFixedUpdate();
        }
        if (anim != null) anim.ExternalSpeed = 0f;
    }

    void OnDisable() { if (child != null) Destroy(child); if (ball != null) Destroy(ball); child = null; }
}
