using System.Collections.Generic;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// The examiner talks: the next instruction of the route, a serious fault, the result, and the
/// mission and free-drive starts. The lines are made offline with Microsoft's neural voices
/// (Tools/voice_neural.py), English and French (clips named voice_fr_*).
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class ExaminerVoice : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] RouteNavigator navigator;
    [SerializeField] FuelSystem fuel;
    [SerializeField] RadioPlayer radio;
    [Tooltip("Clip names (without the 'voice_' prefix) and the clips, in the same order.")]
    [SerializeField] string[] keys;
    [SerializeField] AudioClip[] clips;

    AudioSource source;
    bool lowFuelSaid;
    float quietUntil;

    public static ExaminerVoice Instance { get; private set; }

    /// <summary>Say a line from anywhere (no-op without a voice).</summary>
    public static void Line(string key, float delay = 0f) { if (Instance != null) Instance.Say(key, delay); }

    void OnDestroy() { if (Instance == this) Instance = null; }

    void Awake()
    {
        Guard.Present(this, runner, nameof(runner));
        Guard.Present(this, navigator, nameof(navigator));
        Guard.Present(this, fuel, nameof(fuel));
        Guard.Present(this, radio, nameof(radio));
        Guard.Filled(this, clips, nameof(clips));
        Instance = this;
        source = GetComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.volume = 0.9f;
    }

    void OnEnable()
    {
        if (runner != null) { runner.FaultRecorded += OnFault; runner.Finished += OnFinished; }
        if (navigator != null) navigator.ManeuverChanged += OnManeuver;
    }

    void OnDisable()
    {
        if (runner != null) { runner.FaultRecorded -= OnFault; runner.Finished -= OnFinished; }
        if (navigator != null) navigator.ManeuverChanged -= OnManeuver;
    }

    void Start()
    {
        var mode = ModeDirector.Instance != null ? ModeDirector.Instance.Mode : GameSession.Mode.Exam;
        Say(mode == GameSession.Mode.Exam ? "exam_start" : mode == GameSession.Mode.Mission ? "mission_start" : "free_drive", 1.2f);
        if (mode == GameSession.Mode.Exam && ExtraChecks.On) Say("start_check", 1.5f);
        Missions.Mission m = mode == GameSession.Mode.Mission ? ModeDirector.Instance?.Mission : null;
        if (m != null && m.Goal == Missions.Goal.Hill) Say("hill_start", 1.5f);
        if (m != null && m.Goal == Missions.Goal.Parallel) Say("parallel", 1.5f);   // queued after the first line
    }

    void Update()
    {
        if (radio != null) radio.Duck(source.isPlaying);
        if (queue.Count > 0 && Time.time >= queue[0].at && !source.isPlaying) { string k = queue[0].key; queue.RemoveAt(0); Say(k); }
        if (fuel != null && fuel.enabled && !lowFuelSaid && fuel.Percent < 12f) { lowFuelSaid = true; Say("fuel_low"); }
        if (fuel != null && fuel.Percent > 30f) lowFuelSaid = false;
    }

    readonly List<(string key, float at)> queue = new List<(string key, float at)>();

    void OnManeuver(Maneuver m, string text)
    {
        if (navigator == null || !navigator.enabled) return;
        string key = KeyFor(text);
        if (key != null) Say(key);
    }

    static string KeyFor(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        string t = text.ToLowerInvariant();
        if (t.StartsWith("off route")) return "off_route";
        if (t.Contains("south road")) return "straight_south_road";
        if (t.Contains("zebra")) return "zebra";
        if (t.Contains("roundabout")) return "roundabout_first";
        if (t.Contains("east street")) return "right_east_street";
        if (t.StartsWith("stop")) return "stop_then_right";
        if (t.Contains("car park")) return "left_car_park";
        if (t.Contains("drive past")) return "park_bay";
        if (t.StartsWith("reverse into")) return "park_now";
        if (t.Contains("traffic lights")) return "straight_lights";
        return null;
    }

    void OnFault(Fault f)
    {
        if (f.Severity == Severity.Serious) Say("serious");
        else if (Time.time > quietUntil) { Say("minor"); quietUntil = Time.time + 8f; }
    }

    void OnFinished(ExamReport report)
    {
        var mode = ModeDirector.Instance != null ? ModeDirector.Instance.Mode : GameSession.Mode.Exam;
        if (mode == GameSession.Mode.Exam) Say(report.Decision.Passed ? "passed" : "failed");
        else if (mode == GameSession.Mode.Mission && ModeDirector.Instance.MissionDone) Say("mission_done");
    }

    /// <summary>Plays a line now (it cuts the one playing), or after <paramref name="delay"/> seconds.</summary>
    public void Say(string key, float delay = 0f)
    {
        if (!GameSession.Voice || keys == null) return;
        if (delay > 0f)
        {
            queue.Add((key, Time.time + delay));
            queue.Sort((a, b) => a.at.CompareTo(b.at));
            return;
        }
        int i = GameSession.French ? System.Array.IndexOf(keys, "fr_" + key) : -1;      // French clip if there is one, else English
        if (i < 0) i = System.Array.IndexOf(keys, key);
        if (i < 0 || clips == null || i >= clips.Length || clips[i] == null) return;
        source.Stop();
        source.clip = clips[i];
        source.Play();
    }

    public bool Speaking => source != null && source.isPlaying;
    public string Playing => source != null && source.isPlaying && source.clip != null ? source.clip.name : "";
}
