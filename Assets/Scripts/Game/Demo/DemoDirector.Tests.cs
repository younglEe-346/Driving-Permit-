using System.Collections;
using System.Reflection;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Demo chapters: the eight testing points of the project brief, each staged in the real town
/// with the real examiner (only the classic rules: <see cref="DemoMode.Classic"/>).
///   rules  : 1 speeding, 2 STOP, 3 amber and red, 4 indicators, then 7 the report and a fault replay
///   checks : 5 the three parking poses, 6 the trip meter and a full-lock turn without sliding
///   fps30 / fps144 : 8 the same drive at both frame rates (put side by side in the edit)
/// </summary>
public partial class DemoDirector
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    // ------------------------------------------------------------------ helpers

    /// <summary>The northbound light on the Avenue at the main crossroad, and its stop line z.</summary>
    TrafficLight NorthLight(out float lineZ)
    {
        TrafficLightLine best = null;
        float bestD = float.PositiveInfinity;
        foreach (TrafficLightLine l in FindObjectsByType<TrafficLightLine>(FindObjectsSortMode.None))
        {
            if (Vector3.Dot(l.transform.forward, Vector3.forward) < 0.9f) continue;
            float d = Vector3.Distance(l.transform.position, new Vector3(2f, 1.5f, -4.75f));
            if (d < bestD) { bestD = d; best = l; }
        }
        lineZ = best != null ? best.transform.position.z - 0.25f : -5f;
        return best != null ? best.Light : null;
    }

    static float LightField(TrafficLight l, string name) => (float)typeof(TrafficLight).GetField(name, Hidden).GetValue(l);

    static TrafficLightCycle CycleOf(TrafficLight l) => (TrafficLightCycle)typeof(TrafficLight).GetProperty("Cycle", Hidden).GetValue(l);

    /// <summary>
    /// Moves every traffic light in town forward by the same time, so that <paramref name="light"/>
    /// shows <paramref name="color"/> with <paramref name="inColor"/> s gone. All the junctions stay
    /// consistent (each light moves by the same amount): this only skips the wait.
    /// </summary>
    void SetLightPhase(TrafficLight light, LightColor color, float inColor)
    {
        float green = LightField(light, "greenSeconds"), amber = LightField(light, "amberSeconds");
        TrafficLightCycle c = CycleOf(light);
        float Phase(LightColor col) => col == LightColor.Green ? 0f : col == LightColor.Amber ? green : green + amber;
        float now = Phase(c.Color) + c.TimeInColor;
        float want = Phase(color) + inColor;
        float delta = ((want - now) % c.Period + c.Period) % c.Period;
        foreach (TrafficLight l in FindObjectsByType<TrafficLight>(FindObjectsSortMode.None)) CycleOf(l).Advance(delta);
        Cue($"lights moved {delta:0.0} s");
    }

    /// <summary>The STOP line on East Street (southbound), z.</summary>
    float EastStopLineZ()
    {
        float best = float.PositiveInfinity, z = 7f;
        foreach (StopLine s in FindObjectsByType<StopLine>(FindObjectsSortMode.None))
        {
            float d = Flat(s.transform.position - new Vector3(158f, 0f, 7f));
            if (d < best) { best = d; z = s.transform.position.z + 0.25f; }
        }
        return z;
    }

    /// <summary>How far the front of the car is ahead of its centre.</summary>
    float NoseAhead()
    {
        float nose = 2.1f;
        foreach (Collider c in car.GetComponentsInChildren<Collider>())
        {
            if (!c.enabled || c.isTrigger || c is WheelCollider) continue;
            Bounds b = c.bounds;
            Vector3 f = car.Forward;
            float reach = Vector3.Dot(b.center - car.Position, f) + Mathf.Abs(b.extents.x * f.x) + Mathf.Abs(b.extents.z * f.z);
            nose = Mathf.Max(nose, reach);
        }
        return nose;
    }

    void ResetTrip()
    {
        var hud = FindFirstObjectByType<DebugHud>();
        if (hud != null) typeof(DebugHud).GetMethod("ResetTrip", Hidden).Invoke(hud, null);
    }

    string TripText()
    {
        var hud = FindFirstObjectByType<DebugHud>();
        if (hud == null) return "";
        var label = typeof(DebugHud).GetField("label", Hidden).GetValue(hud) as TMPro.TextMeshProUGUI;
        return label != null ? label.text.Replace("\n", " | ") : "";
    }

    int FaultsFrom(int start) => runner.Faults.Count - start;

    // ------------------------------------------------------------------ testing points 1-4 and 7

    IEnumerator Rules()
    {
        View(CameraFollow.View.Chase);
        pilot.Signals = false;
        yield return Wait(0.3f);
        yield return Card("Chapter 2", "Testing points 1 to 4", "Speed · STOP sign · traffic lights · indicators");
        yield return SayWait("rules_1");

        // ---- 1: 55 in a 50 zone for 3 s -> exactly one minor fault
        Cue("segment\ttp1");
        ClearTraffic(new Vector3(2f, 0f, -90f), 80f);
        Launch(new Vector3(2f, 0.6f, -146f), 0f, 55f);
        pilot.Hold(55f);
        yield return Wait(0.5f);
        Label("Testing point 1 · Speeding", "55 km/h in a 50 zone for 3 s  →  exactly one minor fault");
        int f0 = runner.Faults.Count;
        yield return Say("tp1");
        yield return Wait(4.8f);
        pilot.Hold(42f);
        yield return Wait(2.5f);
        pilot.Stop();
        yield return Until(() => car.IsStopped, 5f);
        Cue($"TP1 faults {FaultsFrom(f0)}");
        yield return Quiet();
        NoLabel();

        // ---- 2: STOP: a full stop is fine, rolling at 3 km/h is serious
        Cue("segment\ttp2");
        float stopZ = EastStopLineZ();
        ClearTraffic(new Vector3(158f, 0f, stopZ), 55f);
        Launch(new Vector3(158f, 0.6f, stopZ + 26f), 180f, 20f);
        float nose = NoseAhead();
        pilot.DriveThrough(new[] { new Vector3(158f, 0f, stopZ + 12f), new Vector3(158f, 0f, stopZ + nose + 0.8f) }, 20f);
        Still(new Vector3(164.5f, 2.3f, stopZ - 5f), new Vector3(158f, 1f, stopZ + 6f), 42f);
        Label("Testing point 2 · STOP sign", "A full stop before the line  →  no fault");
        f0 = runner.Faults.Count;
        yield return Say("tp2a");
        yield return Until(() => pilot.Arrived && car.IsStopped, 12f);
        yield return Wait(1.6f);
        pilot.DriveThrough(new[] { new Vector3(158f, 0f, stopZ - 25f) }, 18f);
        yield return Until(() => car.Position.z < stopZ - 26f, 10f);
        Cue($"TP2 full stop faults {FaultsFrom(f0)}");
        yield return Quiet();

        Launch(new Vector3(158f, 0.6f, stopZ + nose + 5.5f), 180f, 3f);
        pilot.Hold(3f);
        Label("Testing point 2 · STOP sign", "Rolling over the line at 3 km/h  →  serious fault");
        f0 = runner.Faults.Count;
        yield return Say("tp2b");
        yield return Until(() => car.Position.z < stopZ - 3f, 14f);
        Cue($"TP2 rolling crossed at {car.SpeedKmh:0.0} km/h");
        pilot.Hold(22f);
        yield return Until(() => car.Position.z < stopZ - 26f, 10f);
        pilot.Stop();
        yield return Wait(1f);
        Cue($"TP2 rolling faults {FaultsFrom(f0)}");
        yield return Quiet();
        NoLabel();

        // ---- 3: amber close to the line is allowed, red is serious
        Cue("segment\ttp3");
        TrafficLight light = NorthLight(out float lineZ);
        View(CameraFollow.View.Chase);
        yield return Wait(0.1f);
        ClearTraffic(new Vector3(0f, 0f, -10f), 65f);
        SetLightPhase(light, LightColor.Green, LightField(light, "greenSeconds") - 3.6f);
        nose = NoseAhead();
        Launch(new Vector3(2f, 0.6f, lineZ - nose - 11.1f * 4.2f), 0f, 40f);
        pilot.Hold(40f);
        // follows the car up to the line, with the light's face in view
        film.Glide(new Vector3(-2.5f, 5f, lineZ - 42f), new Vector3(2f, 2f, lineZ + 2f),
                   new Vector3(-1.5f, 4.2f, lineZ - 16f), new Vector3(2.5f, 2f, lineZ + 6f), 5f, 48f);
        Label("Testing point 3 · Traffic lights", "Amber comes on as the car reaches the line  →  allowed");
        f0 = runner.Faults.Count;
        yield return Say("tp3a");
        yield return Until(() => car.Position.z > lineZ + 3f, 9f);
        Cue($"TP3 amber at line: light {light.Color} {light.TimeInColor:0.0}s");
        yield return Until(() => car.Position.z > lineZ + 32f, 9f);
        Cue($"TP3 amber faults {FaultsFrom(f0)}");
        pilot.Stop();
        yield return Quiet();

        ClearTraffic(new Vector3(0f, 0f, -10f), 65f);
        SetLightPhase(light, LightColor.Red, 0.3f);
        Launch(new Vector3(2f, 0.6f, lineZ - nose - 8.3f * 2.6f), 0f, 30f);
        pilot.Hold(30f);
        film.Glide(new Vector3(-2.5f, 5f, lineZ - 36f), new Vector3(2f, 2f, lineZ + 2f),
                   new Vector3(-1.5f, 4.2f, lineZ - 16f), new Vector3(2.5f, 2f, lineZ + 6f), 4.5f, 48f);
        Label("Testing point 3 · Traffic lights", "Driving in on red  →  serious fault");
        f0 = runner.Faults.Count;
        yield return Say("tp3b");
        yield return Until(() => car.Position.z > lineZ + 32f, 9f);
        pilot.Stop();
        yield return Wait(1.2f);
        Cue($"TP3 red faults {FaultsFrom(f0)}");
        yield return Quiet();
        NoLabel();

        // ---- 4: indicators at the north-east corner (right turn)
        Cue("segment\ttp4");
        View(CameraFollow.View.Chase);
        yield return TurnAtCorner("tp4a", "No indicator  →  minor fault", 0);
        yield return TurnAtCorner("tp4b", "Indicator on, cancelled after the turn  →  no fault", 1);
        yield return TurnAtCorner("tp4c", "Indicator left on after the turn  →  minor fault", 2);
        NoLabel();

        // ---- 7: the report (moved after testing point 6 in the edit)
        Cue("segment\ttp7");
        pilot.Off();
        CarInput.Scripted = true;
        CarInput.ScriptHandbrake = true;
        runner.Finish();
        yield return Wait(1.2f);
        Label("Testing point 7 · The report", "Every fault with its time and place  ·  1 serious or 5 minor  →  FAIL");
        yield return SayWait("tp7");
        NoLabel();
        var replay = FindFirstObjectByType<FaultReplay>();
        if (replay != null && runner.Report != null && runner.Report.Faults.Count > 0)
        {
            bool ok = replay.Play(runner.Report.Faults[0], 1);
            Cue("replay " + ok);
            Label("Fault replay", "Click a numbered dot: the moment plays again");
            yield return Say("tp7b");
            yield return Wait(8f);
            NoLabel();
        }
        yield return Wait(1f);
    }

    /// <summary>
    /// The right turn at the north-east corner (Rue East into East Street).
    /// mode 0: no indicator. 1: indicator on before, off after the turn. 2: indicator left on.
    /// </summary>
    IEnumerator TurnAtCorner(string line, string what, int mode)
    {
        ClearTraffic(new Vector3(145f, 0f, 100f), 55f);
        Launch(new Vector3(118f, 0.6f, 108f), 90f, 20f);
        pilot.Signals = false;
        pilot.Follow(pilot.Turns(1, 1, 1), 0.7f);
        pilot.MaxKmh = 24f;
        if (mode > 0) signals.Set(TurnSignal.Right); else signals.Set(TurnSignal.Off);
        Label("Testing point 4 · Indicators", what);
        int f0 = runner.Faults.Count;
        yield return Say(line);
        yield return Until(() => Mathf.Abs(Mathf.DeltaAngle(car.HeadingDeg, 180f)) < 12f, 14f);
        Cue("turned");
        if (mode == 1) { yield return Wait(1f); signals.Set(TurnSignal.Off); yield return Wait(3.5f); }
        else yield return Wait(4.5f);
        pilot.Stop();
        yield return Until(() => car.IsStopped, 4f);
        signals.Set(TurnSignal.Off);
        pilot.MaxKmh = 200f;
        Cue($"TP4 mode {mode} faults {FaultsFrom(f0)}");
        yield return Quiet();
    }

    // ------------------------------------------------------------------ testing points 5 and 6

    IEnumerator Checks()
    {
        View(CameraFollow.View.Chase);
        yield return Wait(0.3f);
        yield return Card("Chapter 3", "Testing points 5 to 8", "Parking · physics · the report · frame rate");

        // ---- 5: three placed parking poses, judged by the real checker
        Cue("segment\ttp5");
        var flow = FindFirstObjectByType<ExamFlow>();
        if (flow != null) flow.FinishOnParking = false;
        var parking = FindFirstObjectByType<ParkingChecker>();
        Still(new Vector3(-73.5f, 8.5f, -27.5f), new Vector3(-80f, 0.3f, -39.5f), 42f);
        string[] poses = { "Pose A · 3° off, centred", "Pose B · 15° off", "Pose C · 2.5 m out of the bay" };
        string[] lines = { "tp5", "tp5b", "tp5c" };
        for (int i = 0; i < 3; i++)
        {
            int f0 = runner.Faults.Count;
            teleporter.PlaceParkingPose(i);
            Cue($"segment\tpose{i}");
            pilot.Stop();
            CarInput.ScriptHandbrake = true;
            Label("Testing point 5 · Parking test", poses[i]);
            yield return Say(lines[i]);
            yield return Until(() => parking != null && parking.HasJudged, 5f);
            if (parking != null && parking.HasJudged)
            {
                ParkingResult r = parking.LastResult;
                Label("Testing point 5 · Parking test", $"{poses[i]}  →  {(r.Passed ? "PASS" : "FAIL")}");
                Cue($"TP5 pose {i} {(r.Passed ? "PASS" : "FAIL")} {r.Summary} faults {FaultsFrom(f0)}");
            }
            yield return Quiet();
            yield return Wait(1.2f);
            CarInput.ScriptHandbrake = false;
        }
        NoLabel();

        // ---- 6: the trip meter agrees with the speedometer; full lock without sliding
        Cue("segment\ttp6");
        ShowDebug(true);
        View(CameraFollow.View.Chase);
        ClearTraffic(new Vector3(2f, 0f, -100f), 70f);
        Launch(new Vector3(2f, 0.6f, -150f), 0f, 48f);
        pilot.Hold(48f);
        yield return Wait(1.2f);
        ResetTrip();
        Label("Testing point 6 · Honest physics", "Trip meter (bottom left): distance ÷ time = the speed shown");
        yield return Say("tp6a");
        yield return Wait(6.5f);
        Cue("TP6 trip " + TripText() + $" speed {car.SpeedKmh:0.0}");
        pilot.Stop();
        yield return Quiet();
        ShowDebug(false);

        Launch(new Vector3(20f, 0.6f, -190f), 0f, 20f);
        pilot.Circle(20f, 1f);
        overlay.Hud(false);
        film.Glide(new Vector3(13f, 8.5f, -177f), new Vector3(25f, 0f, -190f), new Vector3(19f, 7f, -175f), new Vector3(25f, 0f, -190f), 14f, 44f);
        yield return Say("tp6b");
        Label("Testing point 6 · Full lock at 20 km/h", "The car turns on its wheels, without sliding");
        float worst = 0f;
        float end = Now + 9f;
        while (Now < end)
        {
            // sideways speed at the rear axle: a car that grips turns about it, a sliding one does not
            Rigidbody body = car.GetComponent<Rigidbody>();
            Vector3 rear = car.transform.TransformPoint(new Vector3(0f, 0f, -1.3f));
            float side = Mathf.Abs(Vector3.Dot(body.GetPointVelocity(rear), car.transform.right));
            if (Now > end - 6f) worst = Mathf.Max(worst, side);
            yield return null;
        }
        Cue($"TP6 full lock worst side slip {worst:0.00} m/s");
        Label("Testing point 6 · Full lock at 20 km/h", $"Worst sideways slide at the rear wheels: {worst:0.00} m/s");
        yield return Wait(3f);
        pilot.Stop();
        yield return Quiet();
        NoLabel();
        yield return Wait(0.5f);
    }

    // ------------------------------------------------------------------ testing point 8

    /// <summary>The same scripted drive (pedal by pedal, on the film clock) at 30 or 144 fps.</summary>
    IEnumerator Fps(int fps)
    {
        var switcher = FindFirstObjectByType<FrameRateSwitcher>();
        if (switcher != null) switcher.Apply(fps);
        ShowDebug(false);
        View(CameraFollow.View.Chase);
        ClearTraffic(new Vector3(2f, 0f, -90f), 80f);
        Place(new Vector3(2f, 0.6f, -150f), 0f);
        pilot.Off();
        CarInput.Scripted = true;
        CarInput.ScriptThrottle = CarInput.ScriptBrake = CarInput.ScriptSteer = 0f;
        Label($"Testing point 8 · {fps} fps", "Full throttle for 5 s, then brake to a stop");
        yield return Wait(1.5f);
        ResetTrip();
        if (fps == 30) yield return Say("tp8");
        float t0 = Now;
        float odo0 = car.OdometerMetres;
        CarInput.ScriptThrottle = 1f;
        yield return Wait(5f);
        float v5 = car.SpeedKmh, d5 = car.OdometerMetres - odo0;
        Cue($"after 5 s: {v5:0.0} km/h, {d5:0.0} m | {TripText()}");
        Label($"Testing point 8 · {fps} fps", $"After 5 s:  {v5:0.0} km/h  ·  {d5:0.0} m");
        CarInput.ScriptThrottle = 0f;
        CarInput.ScriptBrake = 0.7f;
        yield return Until(() => car.IsStopped, 8f);
        CarInput.ScriptBrake = 0f;
        CarInput.ScriptHandbrake = true;
        float d = car.OdometerMetres - odo0;
        Cue($"stopped after {Now - t0:0.00} s, {d:0.0} m | {TripText()}");
        Label($"Testing point 8 · {fps} fps", $"After 5 s:  {v5:0.0} km/h  ·  {d5:0.0} m      Stopped after  {d:0.0} m");
        yield return Wait(6f);
        NoLabel();
        yield return Wait(0.5f);
    }
}
