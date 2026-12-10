using System;
using System.Collections.Generic;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Autopilot for the demo video. An invisible "pacer" AI car drives the lane network with all the
/// AI rules (lights, STOP signs, zebra crossings, junction turns, the car in front) and the
/// player's car follows it a few metres behind with real throttle, brake and steering through
/// <see cref="CarInput"/>, so the engine, the wheels, the lamps and the examiner react as in play.
/// It also works the indicators and the shoulder check for each turn.
/// Also: drive along a fixed list of points (off the lane network) and reverse along points.
/// </summary>
public class DemoPilot : MonoBehaviour
{
    public enum Task { Idle, Follow, Points, Reverse, Hold, Circle }

    public Task Current { get; private set; } = Task.Idle;
    /// <summary>Centre-to-centre distance kept behind the pacer.</summary>
    public float Lead = 4f;
    /// <summary>Indicate and look over the shoulder before turns (exam).</summary>
    public bool Signals = true;
    /// <summary>Cap on the speed (km/h), whatever the road allows.</summary>
    public float MaxKmh = 200f;
    public AICar Pacer => pacer;
    /// <summary>Points mode: true once the last point is reached.</summary>
    public bool Arrived { get; private set; }

    TrafficNetwork network;
    CarState car;
    Rigidbody body;
    CarInput input;
    TurnSignals signals;
    CameraFollow cam;
    VehicleSwitcher switcher;
    AICar pacer;
    float steerNow, holdKmh;
    int lastIndicate;
    float lookUntil, lookYaw;
    List<Vector3> points;
    float pointsKmh;
    int pointIndex;
    Func<int[], int> chooser;

    public void Bind()
    {
        network = FindFirstObjectByType<TrafficNetwork>();
        car = FindFirstObjectByType<CarState>();
        body = car != null ? car.GetComponent<Rigidbody>() : null;
        input = FindFirstObjectByType<CarInput>();
        signals = FindFirstObjectByType<TurnSignals>();
        switcher = FindFirstObjectByType<VehicleSwitcher>();
        cam = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
    }

    VehicleDrive Drive => switcher != null && switcher.Current != null && switcher.Current.drive != null
        ? switcher.Current.drive : FindFirstObjectByType<VehicleDrive>();

    // ------------------------------------------------------------------ orders

    /// <summary>Follow the roads from where the car is. <paramref name="choose"/> picks the lane at each fork.</summary>
    public bool Follow(Func<int[], int> choose, float speedFactor = 0.95f)
    {
        Bind();
        Release();
        chooser = choose;
        if (!FindLane(car.Position + car.Forward * Lead, car.Forward, out int lane, out float s)) { Debug.LogWarning("[DemoPilot] no lane here"); return false; }
        AICar template = FindTemplate();
        if (template == null) { Debug.LogWarning("[DemoPilot] no AI car to copy"); return false; }
        pacer = Instantiate(template);
        pacer.name = "Demo pacer (invisible)";
        foreach (Renderer r in pacer.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        foreach (Collider c in pacer.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (AudioSource a in pacer.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;
        foreach (Light l in pacer.GetComponentsInChildren<Light>(true)) l.enabled = false;
        pacer.Chooser = chooser;
        pacer.Init(network, lane, s, 7, startSpeed: car.SpeedKmh / 3.6f);
        pacer.SpeedFactor = speedFactor;
        Current = Task.Follow;
        CarInput.Scripted = true;
        return true;
    }

    /// <summary>Drive through these points (world, y ignored) at <paramref name="kmh"/>, then stop.</summary>
    public void DriveThrough(IList<Vector3> pts, float kmh)
    {
        Bind();
        Release();
        points = new List<Vector3>(pts);
        pointsKmh = kmh;
        pointIndex = 0;
        Arrived = false;
        Current = Task.Points;
        CarInput.Scripted = true;
    }

    /// <summary>Reverse through these points (the rear of the car leads) at <paramref name="kmh"/>, then stop.</summary>
    public void ReverseThrough(IList<Vector3> pts, float kmh)
    {
        DriveThrough(pts, kmh);
        Current = Task.Reverse;
    }

    /// <summary>Hold a steady speed straight ahead (steering keeps the heading).</summary>
    public void Hold(float kmh)
    {
        Bind();
        Release();
        holdKmh = kmh;
        holdYaw = car.HeadingDeg;
        Current = Task.Hold;
        CarInput.Scripted = true;
    }
    float holdYaw;

    /// <summary>Hold a speed with the wheel at a fixed position (-1 full left .. 1 full right).</summary>
    public void Circle(float kmh, float steer)
    {
        Bind();
        Release();
        holdKmh = kmh;
        circleSteer = steer;
        Current = Task.Circle;
        CarInput.Scripted = true;
    }
    float circleSteer;

    /// <summary>Brake to a stop and stay (the pacer is removed).</summary>
    public void Stop()
    {
        Release();
        Current = Task.Hold;
        holdKmh = 0f;
        holdYaw = car != null ? car.HeadingDeg : 0f;
        CarInput.Scripted = true;
    }

    /// <summary>Hand the car back (no scripted input).</summary>
    public void Off()
    {
        Release();
        Current = Task.Idle;
        CarInput.Scripted = false;
        CarInput.ScriptThrottle = CarInput.ScriptBrake = CarInput.ScriptSteer = 0f;
        CarInput.ScriptHandbrake = false;
    }

    void Release()
    {
        if (pacer != null) Destroy(pacer.gameObject);
        pacer = null;
        if (signals != null && lastIndicate != 0) signals.Set(TurnSignal.Off);
        lastIndicate = 0;
    }

    void OnDisable() => Off();

    // ------------------------------------------------------------------ choosers

    /// <summary>At each fork take the lane that leads closest to <paramref name="target"/>.</summary>
    public Func<int[], int> Toward(Vector3 target) => next =>
    {
        int best = next[0];
        float bestD = float.PositiveInfinity;
        foreach (int lane in next)
        {
            Vector3 end = network.PointOn(lane, network.Path(lane).Length, out Vector3 dir);
            float d = (end + dir * 25f - target).sqrMagnitude;
            if (d < bestD) { bestD = d; best = lane; }
        }
        return best;
    };

    /// <summary>At each fork take the turn from this list, in order (-1 left, 0 straight, +1 right); then straight.</summary>
    public Func<int[], int> Turns(params int[] turns)
    {
        int k = 0;
        return next =>
        {
            int want = k < turns.Length ? turns[k] : 0;
            k++;
            foreach (int lane in next) if (Mathf.Clamp(network.Info(lane).turn, -1, 1) == want) return lane;
            return next[0];
        };
    }

    /// <summary>Follow a polyline of route points (the exam route): at each fork the lane whose end lies nearest the route ahead.</summary>
    public Func<int[], int> Along(IList<Vector3> route)
    {
        int reached = 0;   // route segment of the last fork: forks come in route order
        return next =>
        {
            // where we are on the route: the segment at this fork. The pacer's own position is no use here,
            // it picks its first lanes before it has been moved to where it starts.
            Vector3 here = network.PointOn(next[0], 0f, out _);
            int k = reached;
            float bestHere = float.PositiveInfinity;
            for (int i = reached; i + 1 < route.Count && i < reached + 8; i++)
            {
                float d = SegDist(here, route[i], route[i + 1]);
                if (d < bestHere - 0.5f) { bestHere = d; k = i; }
            }
            reached = k;
            int best = next[0];
            float bestD = float.PositiveInfinity;
            foreach (int lane in next)
            {
                Vector3 end = network.PointOn(lane, network.Path(lane).Length, out Vector3 dir);
                Vector3 probe = end + dir * 12f;
                float d = float.PositiveInfinity;
                for (int i = k; i + 1 < route.Count && i < k + 6; i++) d = Mathf.Min(d, SegDist(probe, route[i], route[i + 1]));
                if (d < bestD) { bestD = d; best = lane; }
            }
            return best;
        };
    }

    static float SegDist(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector2 P = new Vector2(p.x, p.z), A = new Vector2(a.x, a.z), B = new Vector2(b.x, b.z);
        Vector2 ab = B - A;
        float t = ab.sqrMagnitude < 1e-4f ? 0f : Mathf.Clamp01(Vector2.Dot(P - A, ab) / ab.sqrMagnitude);
        return (A + ab * t - P).magnitude;
    }

    // ------------------------------------------------------------------ driving

    void FixedUpdate()
    {
        if (car == null || Current == Task.Idle) return;
        CarInput.Scripted = true;
        float v = car.ForwardSpeedKmh / 3.6f;
        switch (Current)
        {
            case Task.Follow: FollowStep(v); break;
            case Task.Points: PointsStep(v, false); break;
            case Task.Reverse: PointsStep(v, true); break;
            case Task.Hold: HoldStep(v); break;
            case Task.Circle:
                SpeedTo(holdKmh / 3.6f, v);
                steerNow = Mathf.MoveTowards(steerNow, circleSteer, Time.fixedDeltaTime * 2f);
                CarInput.ScriptSteer = steerNow;
                break;
        }
    }

    void Update() => ShoulderLook();

    void FollowStep(float v)
    {
        if (pacer == null) { SpeedTo(0f, v); return; }
        Vector3 rel = pacer.transform.position - car.Position;
        rel.y = 0f;
        float gap = Vector3.Dot(rel, pacer.transform.forward);
        lastGap = gap;
        // the pacer waits for us if we fall behind (a slow turn, the car is heavier than the model)
        pacer.HoldStill = gap > Lead + 6f;
        float vRef = pacer.Speed + Mathf.Clamp((gap - Lead) * 0.7f, -4f, 3f);
        if (gap < Lead - 1.5f) vRef = Mathf.Min(vRef, pacer.Speed * 0.5f);
        vRef = Mathf.Min(vRef, MaxKmh / 3.6f);
        if (pacer.Speed < 0.05f && gap < Lead + 1.5f) vRef = 0f;
        SpeedTo(vRef, v);

        // steer at a point on the pacer's path ahead of the car
        float look = Mathf.Clamp(3.5f + 0.45f * Mathf.Abs(v), 4.5f, 14f);
        Vector3 aim = pacer.PointAlongRoute(look - gap, out _);
        SteerAt(aim, look, false);

        if (Signals) Indicate();
    }

    float lastGap, offAtOdo = -1f;

    void Indicate()
    {
        if (signals == null) return;
        int want = pacer != null ? Mathf.Clamp(pacer.Indicating, -1, 1) : 0;
        // the pacer is a few metres ahead and finishes its turn first: keep blinking until we are round too
        if (want == 0 && lastIndicate != 0)
        {
            if (offAtOdo < 0f) offAtOdo = car.OdometerMetres + Mathf.Max(0f, lastGap) + 6f;
            if (car.OdometerMetres < offAtOdo) return;
        }
        offAtOdo = -1f;
        if (want == lastIndicate) return;
        if (want != 0 && lastIndicate == 0) { lookUntil = Time.time + 1.6f; lookYaw = want * 75f; }   // shoulder check as it starts
        lastIndicate = want;
        signals.Set(want < 0 ? TurnSignal.Left : want > 0 ? TurnSignal.Right : TurnSignal.Off);
    }

    void ShoulderLook()
    {
        if (cam == null || Time.time > lookUntil) return;
        cam.SetLook(lookYaw, 0f);
    }

    /// <summary>A quick look over a shoulder (-1 left, +1 right) for <paramref name="seconds"/>.</summary>
    public void LookOver(int side, float seconds = 1.6f)
    {
        if (cam == null) Bind();
        lookUntil = Time.time + seconds;
        lookYaw = side * 80f;
    }

    void PointsStep(float v, bool reverse)
    {
        if (points == null || pointIndex >= points.Count) { Arrived = true; SpeedTo(0f, v); CarInput.ScriptSteer = 0f; return; }
        Vector3 pos = car.Position;
        Vector3 target = points[pointIndex];
        Vector3 d = target - pos; d.y = 0f;
        Vector3 fwd = car.Forward * (reverse ? -1f : 1f);
        bool passed = Vector3.Dot(d, fwd) < 0.5f && pointIndex < points.Count - 1;
        if (d.magnitude < (reverse ? 1.2f : 3f) || passed) { pointIndex++; return; }
        bool last = pointIndex == points.Count - 1;
        float remaining = d.magnitude;
        for (int i = pointIndex; i + 1 < points.Count; i++) remaining += Vector3.Distance(points[i], points[i + 1]);
        float vWant = Mathf.Min(pointsKmh / 3.6f, Mathf.Sqrt(2f * 2.2f * Mathf.Max(0f, remaining - (last ? 0.3f : 0f))));
        if (reverse)
        {
            ReverseSpeedTo(vWant, -v);
            SteerAt(target, Mathf.Max(3f, d.magnitude), true);
            if (remaining < 0.35f) { pointIndex = points.Count; }
        }
        else
        {
            SpeedTo(vWant, v);
            SteerAt(target, Mathf.Max(4f, d.magnitude), false);
            if (last && remaining < 0.8f) pointIndex = points.Count;
        }
    }

    void HoldStep(float v)
    {
        SpeedTo(holdKmh / 3.6f, v);
        float err = Mathf.DeltaAngle(car.HeadingDeg, holdYaw);
        SteerTo(err * 0.8f);
    }

    /// <summary>Throttle and brake towards a forward speed (m/s). Never presses the brake once stopped (it would reverse).</summary>
    void SpeedTo(float vRef, float v)
    {
        float err = vRef - v;
        float throttle = 0f, brake = 0f;
        if (vRef > 0.05f && vRef < 2f)
        {
            // creeping (a few km/h): gentle pedals, or it overshoots
            if (err > 0f) throttle = Mathf.Clamp01(0.05f + 0.2f * err);
            else if (err < -0.3f) brake = Mathf.Clamp01(0.08f - 0.1f * err);
        }
        else if (vRef < 0.05f)
        {
            if (v > 0.4f) brake = Mathf.Clamp01(0.25f + 0.12f * v);
        }
        else if (err > 0f) throttle = Mathf.Clamp01(0.18f + 0.22f * err + 0.012f * vRef);
        else if (err < -0.6f) brake = Mathf.Clamp01(0.12f * -err);
        else throttle = Mathf.Clamp01(0.1f + 0.006f * vRef);
        CarInput.ScriptThrottle = throttle;
        CarInput.ScriptBrake = brake;
    }

    /// <summary>Reverse: the brake pedal drives backwards once stopped. <paramref name="back"/> is the backward speed (m/s).</summary>
    void ReverseSpeedTo(float vRef, float back)
    {
        float err = vRef - back;
        if (back < -0.3f) { CarInput.ScriptThrottle = 0f; CarInput.ScriptBrake = 0.6f; return; }   // still rolling forward: stop first
        if (vRef < 0.05f) { CarInput.ScriptBrake = 0f; CarInput.ScriptThrottle = back > 0.3f ? 0.5f : 0f; return; }   // throttle brakes a backward roll
        CarInput.ScriptThrottle = err < -0.5f ? Mathf.Clamp01(0.3f * -err) : 0f;
        CarInput.ScriptBrake = err > 0f ? Mathf.Clamp01(0.25f + 0.35f * err) : 0f;
    }

    /// <summary>Pure pursuit: front wheels towards <paramref name="aim"/>, <paramref name="look"/> metres away.</summary>
    void SteerAt(Vector3 aim, float look, bool reverse)
    {
        Vector3 to = aim - car.Position; to.y = 0f;
        Vector3 fwd = car.Forward; fwd.y = 0f;
        if (reverse) fwd = -fwd;
        float alpha = Vector3.SignedAngle(fwd, to, Vector3.up) * Mathf.Deg2Rad;
        const float wheelBase = 2.6f;
        float delta = Mathf.Atan2(2f * wheelBase * Mathf.Sin(alpha), Mathf.Max(2f, look)) * Mathf.Rad2Deg;
        SteerTo(reverse ? -delta : delta);
    }

    void SteerTo(float degrees)
    {
        VehicleDrive d = Drive;
        float limit = d != null ? Mathf.Max(4f, d.SteerLimit) : 30f;
        float want = Mathf.Clamp(degrees / limit, -1f, 1f);
        steerNow = Mathf.MoveTowards(steerNow, want, Time.fixedDeltaTime * 3f);
        CarInput.ScriptSteer = steerNow;
    }

    // ------------------------------------------------------------------ helpers

    AICar FindTemplate()
    {
        foreach (AICar c in FindObjectsByType<AICar>(FindObjectsSortMode.None))
            if (!c.IsBus && !c.IsEmergency && c.ChaseTarget == null && c != pacer) return c;
        return null;
    }

    /// <summary>The lane point nearest <paramref name="p"/> going the way of <paramref name="dir"/>.</summary>
    public bool FindLane(Vector3 p, Vector3 dir, out int bestLane, out float bestS)
    {
        bestLane = -1; bestS = 0f;
        float best = 8f;
        for (int lane = 0; lane < network.LaneCount; lane++)
        {
            float len = network.Path(lane).Length;
            for (float s = 0f; s <= len; s += 1f)
            {
                Vector3 q = network.PointOn(lane, s, out Vector3 d);
                if (Vector3.Dot(d, dir) < 0.85f) continue;
                Vector3 r = q - p; r.y = 0f;
                float m = r.magnitude;
                if (m < best) { best = m; bestLane = lane; bestS = s; }
            }
        }
        return bestLane >= 0;
    }
}
