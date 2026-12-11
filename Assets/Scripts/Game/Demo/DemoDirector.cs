using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Plays one chapter of the demo video (<see cref="DemoMode.Chapter"/>). Game time only: the
/// recorder runs the game at a constant frame rate, so real-time waits would drift from the video.
/// Writes a timeline next to the take: when each narration line starts (seconds from the start),
/// so the edit can lay the voice exactly where the scene was timed for it.
/// Chapters live in the other DemoDirector.*.cs files.
/// </summary>
public partial class DemoDirector : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void BeforeScene()
    {
        if (!DemoMode.On) return;
        GameSession.ShowMainMenu = false;      // the director opens the menu itself when a chapter needs it
        DemoMode.Graphics = 3;
        ChapterSetup(DemoMode.Chapter);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!DemoMode.On || FindFirstObjectByType<DemoDirector>() != null) return;
        var go = new GameObject("Demo director");
        DontDestroyOnLoad(go);
        go.AddComponent<DemoDirector>();
    }

    readonly StringBuilder timeline = new StringBuilder();
    readonly Dictionary<string, float> durations = new Dictionary<string, float>();
    float clock, voiceFreeAt;

    /// <summary>Film time: one capture frame per frame, whatever the time scale (the report pauses the game).</summary>
    void Update()
    {
        clock += Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime;
        // every fault the examiner records goes into the timeline (the edit checks the takes with it)
        if (runner != null && runner.Faults.Count > faultsLogged)
            for (; faultsLogged < runner.Faults.Count; faultsLogged++)
            {
                Fault f = runner.Faults[faultsLogged];
                Cue($"FAULT\t{f.Severity} {f.Rule}: {f.Description}");
            }
    }
    int faultsLogged;
    protected DemoPilot pilot;
    protected DemoCamera film;
    protected DemoOverlay overlay;
    protected CarState car;
    protected CarInput input;
    protected CameraFollow cam;
    protected ExamRunner runner;
    protected TurnSignals signals;
    protected DebugTeleporter teleporter;

    IEnumerator Start()
    {
        Application.runInBackground = true;
        // the film drives itself: a key typed while the recording window has focus must not reach the game
        foreach (var device in UnityEngine.InputSystem.InputSystem.devices)
            if (device is UnityEngine.InputSystem.Keyboard || device is UnityEngine.InputSystem.Pointer || device is UnityEngine.InputSystem.Gamepad)
                UnityEngine.InputSystem.InputSystem.DisableDevice(device);
        LoadDurations();
        pilot = gameObject.AddComponent<DemoPilot>();
        film = gameObject.AddComponent<DemoCamera>();
        overlay = gameObject.AddComponent<DemoOverlay>();
        yield return null;
        Rebind();
        if (DemoMode.Chapter != "exam" && DemoMode.Chapter != "intro") input.PressBelt();
        clock = 0f;
        IEnumerator chapter = Chapter(DemoMode.Chapter);
        if (chapter != null) yield return chapter;
        else Cue("unknown chapter " + DemoMode.Chapter);
        Cue("end");
        Directory.CreateDirectory(DemoMode.OutDir);
        File.WriteAllText(Path.Combine(DemoMode.OutDir, DemoMode.Chapter + ".timeline.txt"), timeline.ToString());
        DemoMode.Finished = true;
    }

    /// <summary>Find the scene objects again (after a scene load) and set the look for filming.</summary>
    protected void Rebind()
    {
        car = FindFirstObjectByType<CarState>();
        input = FindFirstObjectByType<CarInput>();
        cam = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
        runner = FindFirstObjectByType<ExamRunner>();
        signals = FindFirstObjectByType<TurnSignals>();
        teleporter = FindFirstObjectByType<DebugTeleporter>();
        faultsLogged = 0;
        pilot.Bind();
        var gfx = FindFirstObjectByType<GraphicsQuality>();
        if (gfx != null) gfx.Set(GraphicsTier.High, "demo video");
        ShowDebug(false);
        FilmLook();
        var help = FindFirstObjectByType<HelpPanel>();
        if (help != null && help.IsOpen) help.Toggle();
        var weather = FindFirstObjectByType<WeatherSystem>();
        if (weather != null) weather.ApplyNow(DemoMode.Rain);
    }

    /// <summary>The testing read-outs card (FPS, trip meter...): hidden except for the testing points.</summary>
    protected void ShowDebug(bool on) => debugOn = on;
    bool debugOn;
    GameObject debugCard, controlsCard;

    void LateUpdate()
    {
        // keep the testing read-outs and the "F10 Show controls" tip off the film (the HUD can switch them back on)
        if (debugCard == null || controlsCard == null)
            foreach (RectTransform t in FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t.name == "Debug readouts card") debugCard = t.gameObject;
                else if (t.name == "Controls (folded) card") controlsCard = t.gameObject;
            }
        if (debugCard != null && debugCard.activeSelf != debugOn) debugCard.SetActive(debugOn);
        if (controlsCard != null && controlsCard.activeSelf) controlsCard.SetActive(false);
    }

    // ------------------------------------------------------------------ timeline and narration

    void LoadDurations()
    {
        string dir = DemoMode.Arg("-demoNarration") ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(DemoMode.OutDir)) ?? ".", "narration");
        string file = Path.Combine(dir, "durations.txt");
        if (!File.Exists(file)) { Debug.LogWarning("[Demo] no narration durations at " + file); return; }
        foreach (string line in File.ReadAllLines(file))
        {
            string[] p = line.Split('\t');
            if (p.Length == 2 && float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float d))
                durations[p[0]] = d;
        }
    }

    protected float Now => clock;

    /// <summary>Marks a moment in the take.</summary>
    protected void Cue(string text)
    {
        string line = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.00}\t{1}", Now, text);
        timeline.AppendLine(line);
        Debug.Log("[Demo] " + line);
    }

    /// <summary>Starts a narration line as soon as the previous one is over (does not wait for it to end).</summary>
    protected IEnumerator Say(string key)
    {
        while (clock < voiceFreeAt) yield return null;
        float d = durations.TryGetValue(key, out float x) ? x : 4f;
        Cue("say\t" + key);
        voiceFreeAt = clock + d + 0.5f;
    }

    /// <summary>Says a line and waits until it is over.</summary>
    protected IEnumerator SayWait(string key)
    {
        yield return Say(key);
        while (clock < voiceFreeAt) yield return null;
    }

    /// <summary>Waits until the narrator is quiet.</summary>
    protected IEnumerator Quiet() { while (clock < voiceFreeAt) yield return null; }

    /// <summary>Says a line in the background (the scene goes on).</summary>
    protected void SayLater(string key) => StartCoroutine(Say(key));

    protected bool Speaking => clock < voiceFreeAt;

    /// <summary>Waits in film time (also while the game is paused).</summary>
    protected IEnumerator Wait(float seconds)
    {
        float end = clock + seconds;
        while (clock < end) yield return null;
    }

    protected IEnumerator Until(Func<bool> done, float timeout)
    {
        float end = clock + timeout;
        while (!done() && clock < end) yield return null;
    }

    /// <summary>Chapter card over the scene for a few seconds.</summary>
    protected IEnumerator Card(string number, string title, string line, float seconds = 3.2f, float veil = 0.82f)
    {
        Cue($"card\t{number}|{title}|{line}");
        yield return Wait(seconds);
        Cue("endcard");
    }

    protected void Label(string title, string line = "") => Cue($"label\t{title}|{line}");
    protected void NoLabel() => Cue("nolabel");

    protected void View(CameraFollow.View v) { film.Release(v); }

    /// <summary>Puts the car at a spot, stopped, pointing along <paramref name="yaw"/>.</summary>
    protected void Place(Vector3 pos, float yaw)
    {
        pilot.Off();
        var body = car.GetComponent<Rigidbody>();
        var rot = Quaternion.Euler(0f, yaw, 0f);
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = pos;
        body.rotation = rot;
        body.transform.SetPositionAndRotation(pos, rot);
        SnapCamera();
    }

    protected void SnapCamera()
    {
        if (cam != null && cam.enabled) cam.Select(cam.Current);
    }

    /// <summary>Puts the car at a spot already moving at <paramref name="kmh"/> (a flying start between two shots).</summary>
    protected void Launch(Vector3 pos, float yaw, float kmh)
    {
        Place(pos, yaw);
        car.GetComponent<Rigidbody>().linearVelocity = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (kmh / 3.6f);
    }

    /// <summary>Removes the AI cars near a spot (a clear road for a testing point).</summary>
    protected void ClearTraffic(Vector3 centre, float radius)
    {
        foreach (AICar a in FindObjectsByType<AICar>(FindObjectsSortMode.None))
            if (a != pilot.Pacer && a.ChaseTarget == null && !a.IsEmergency && Flat(a.transform.position - centre) < radius)
                Destroy(a.gameObject);
    }

    protected static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

    /// <summary>A still camera at <paramref name="pos"/> looking at a point.</summary>
    protected void Still(Vector3 pos, Vector3 at, float fov = 45f) => film.Glide(pos, at, pos, at, 0.1f, fov);

    /// <summary>The whole floating island from outside, town on top and rock underneath: sinks slowly from
    /// high up to a lower angle while turning past it. Bearings are degrees east of due south.</summary>
    protected void IslandView(float fromBearing, float toBearing, float seconds)
    {
        var aim = new Vector3(0f, -50f, 40f);
        film.Glide(Beside(fromBearing, 1150f, 330f), aim, Beside(toBearing, 1100f, 170f), aim, seconds, 40f);
    }

    static Vector3 Beside(float bearing, float distance, float height) =>
        new Vector3(Mathf.Sin(bearing * Mathf.Deg2Rad) * distance, height, 40f - Mathf.Cos(bearing * Mathf.Deg2Rad) * distance);

    /// <summary>Clicks the menu button whose text starts with <paramref name="label"/>.</summary>
    protected bool Click(string label)
    {
        foreach (UnityEngine.UI.Button b in FindObjectsByType<UnityEngine.UI.Button>(FindObjectsSortMode.None))
        {
            if (!b.isActiveAndEnabled) continue;
            var text = b.GetComponentInChildren<TMPro.TextMeshProUGUI>();
            if (text == null || !text.text.StartsWith(label, StringComparison.OrdinalIgnoreCase)) continue;
            Cue("click\t" + label);
            b.onClick.Invoke();
            return true;
        }
        Cue("no button\t" + label);
        return false;
    }

    // ------------------------------------------------------------------ chapters

    /// <summary>Settings before the scene loads (mode, weather...).</summary>
    static void ChapterSetup(string name)
    {
        GameSession.Current = GameSession.Mode.Exam;
        switch (name)
        {
            case "rules": case "checks": case "fps30": case "fps144":
                DemoMode.Classic = true;
                break;
            case "town": case "vehicles": case "weather": case "island": case "outro":
                GameSession.Current = GameSession.Mode.FreeDrive;
                break;
            case "events":
                GameSession.Current = GameSession.Mode.FreeDrive;
                DemoMode.RoadEvents = true;
                break;
            case "police":
                GameSession.Current = GameSession.Mode.FreeDrive;
                DemoMode.RoadEvents = true;
                DemoMode.Emergency = true;
                break;
        }
    }

    IEnumerator Chapter(string name)
    {
        switch (name)
        {
            case "proof": return Proof();
            case "exam": return Exam();
            case "intro": return Intro();
            case "rules": return Rules();
            case "checks": return Checks();
            case "fps30": return Fps(30);
            case "fps144": return Fps(144);
            case "town": return Town();
            case "vehicles": return Vehicles();
            case "weather": return Weather();
            case "events": return Events();
            case "police": return Police();
            case "island": return Island();
            case "menu": return Menu();
            case "outro": return Outro();
            default: return null;
        }
    }

    IEnumerator Proof()
    {
        View(CameraFollow.View.Chase);
        yield return Wait(1.5f);
        Cue("drive");
        pilot.Hold(30f);
        yield return Wait(6f);
        pilot.Stop();
        yield return Wait(2f);
    }
}
