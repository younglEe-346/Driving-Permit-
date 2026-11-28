using DrivingPermit.Rules;
using TMPro;
using UnityEngine;

/// <summary>
/// Sets the town up for the mode chosen in the menu and scores the drive:
///   Exam       - the normal exam (route, parking test, pass or fail); stars by faults;
///   Free drive - no route, no end: drive around, faults still pop up as tips, fuel counts;
///   Mission    - a short job (park, deliver...) against a target time; stars by time and faults.
/// It also writes the top-left status line in free drive and missions, and keeps the records.
/// </summary>
public class ModeDirector : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] ExamFlow flow;
    [SerializeField] CarState car;
    [SerializeField] Rigidbody body;
    [SerializeField] VehicleSwitcher switcher;
    [SerializeField] RouteNavigator navigator;
    [SerializeField] GameObject satnav;
    [SerializeField] ExamStatusDisplay examStatus;
    [SerializeField] TextMeshProUGUI statusLabel;
    [SerializeField] GameObject marker;
    [SerializeField] FuelSystem fuel;
    [SerializeField] ParkingChecker parking;

    public static ModeDirector Instance { get; private set; }
    public GameSession.Mode Mode { get; private set; }
    public Missions.Mission Mission { get; private set; }
    public bool MissionDone { get; private set; }
    public float MissionSeconds { get; private set; }

    float startTime, km, shownAt = -1f;
    TestGround testGround;
    bool scored;

    void Awake()
    {
        Instance = this;
        bool ok = Guard.Assigned(this, runner, nameof(runner)) & Guard.Assigned(this, car, nameof(car))
                & Guard.Assigned(this, body, nameof(body)) & Guard.Assigned(this, switcher, nameof(switcher));
        if (!ok) { enabled = false; return; }
        Mode = Application.isBatchMode && !GameSession.Autoplay && !forceModeInBatch ? GameSession.Mode.Exam : GameSession.Current;
    }

    /// <summary>Tests: use GameSession's mode even in batch mode.</summary>
    public static bool forceModeInBatch;

    void OnDestroy() { if (Instance == this) Instance = null; }

    void OnEnable()
    {
        if (runner != null) runner.Finished += OnFinished;
        if (parking != null) parking.Judged += OnParked;
        TestGround.ParallelJudged += OnParallel;
    }

    void OnDisable()
    {
        if (runner != null) runner.Finished -= OnFinished;
        if (parking != null) parking.Judged -= OnParked;
        TestGround.ParallelJudged -= OnParallel;
    }

    void Start()
    {
        if (marker != null) marker.SetActive(false);
        if (fuel != null) fuel.enabled = Mode == GameSession.Mode.FreeDrive;
        if (Mode == GameSession.Mode.Exam) return;

        // no route to follow outside the exam
        if (navigator != null) navigator.Hide();
        if (satnav != null) satnav.SetActive(false);
        if (examStatus != null) examStatus.enabled = false;
        if (flow != null) flow.FinishOnParking = Mode == GameSession.Mode.Mission;

        if (Mode == GameSession.Mode.Mission)
        {
            int i = Mathf.Clamp(GameSession.MissionIndex, 0, Missions.All.Length - 1);
            Mission = Missions.All[i];
            Teleport(Mission.Start, Mission.StartYaw);
            if (switcher.Index != Mission.Vehicle) switcher.Select(Mission.Vehicle);
            if (marker != null && Mission.Goal == Missions.Goal.Reach)
            {
                marker.transform.position = new Vector3(Mission.Target.x, 0f, Mission.Target.z);
                marker.SetActive(true);
            }
            runner.AddNote(GameSession.T("Mission: ", "Mission : ") + Mission.Title);
        }
        startTime = Time.time;
    }

    void Teleport(Vector3 pos, float yaw)
    {
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = pos;
        body.rotation = rot;
        body.transform.SetPositionAndRotation(pos, rot);
    }

    void Update()
    {
        if (!runner.IsFinished) km += Mathf.Abs(car.SpeedKmh) / 3600f * Time.deltaTime;
        if (Mode == GameSession.Mode.Exam || runner.IsFinished) return;
        float t = Time.time - startTime;

        if (Mode == GameSession.Mode.Mission && Mission.Goal == Missions.Goal.Hill && !MissionDone)
        {
            if (testGround == null) testGround = FindFirstObjectByType<TestGround>();
            Vector3 d = Mission.Target - car.transform.position;
            d.y = 0f;
            if (testGround != null && testGround.StoppedAtLine && !testGround.Hill.Tracking && d.magnitude < Mission.Radius)
            {
                MissionDone = true;
                MissionSeconds = t;
                runner.Finish();
                return;
            }
        }
        if (Mode == GameSession.Mode.Mission && Mission.Goal == Missions.Goal.Reach && !MissionDone)
        {
            Vector3 d = Mission.Target - car.transform.position;
            d.y = 0f;
            if (d.magnitude < Mission.Radius && Mathf.Abs(car.SpeedKmh) < 12f)
            {
                MissionDone = true;
                MissionSeconds = t;
                runner.Finish();
                return;
            }
        }
        if (statusLabel != null && (int)(t * 4f) != (int)(shownAt * 4f))
        {
            shownAt = t;
            statusLabel.text = Status(t);
        }
    }

    string Status(float t)
    {
        string faults = $"<space=1.1em><color=#FFC832>●</color> {runner.MinorCount}" +
                        $"<space=0.6em><color=#FF5050>●</color> {runner.SeriousCount}";
        if (Mode == GameSession.Mode.FreeDrive)
        {
            string f = fuel != null ? $"<space=1.1em><color=#B3C2D1>{GameSession.T("FUEL", "ESSENCE")}</color> {fuel.Percent:0}%" : "";
            if (fuel != null && fuel.Refuelling) f += GameSession.T(" <color=#4DA8FF>filling…</color>", " <color=#4DA8FF>plein…</color>");
            return $"<color=#B3C2D1>{GameSession.T("FREE DRIVE", "CONDUITE LIBRE")}</color>  <b>{ReportFormatter.Clock(t)}</b>{faults}{f}";
        }
        string dist = "";
        if (Mission.Goal == Missions.Goal.Reach || Mission.Goal == Missions.Goal.Hill)
        {
            Vector3 d = Mission.Target - car.transform.position;
            d.y = 0f;
            dist = $"<space=1.1em>{d.magnitude:0} m";
        }
        string clock = t <= Mission.Seconds ? $"<b>{ReportFormatter.Clock(t)}</b>" : $"<b><color=#FF8A50>{ReportFormatter.Clock(t)}</color></b>";
        return $"<color=#B3C2D1>{Mission.Title.ToUpperInvariant()}</color>  {clock}<color=#8796A5> / {ReportFormatter.Clock(Mission.Seconds)}</color>{dist}{faults}";
    }

    // A judged parking ends the parking mission (ExamFlow then finishes the run).
    void OnParked(ParkingResult r)
    {
        if (Mode != GameSession.Mode.Mission || Mission == null || Mission.Goal != Missions.Goal.Park || MissionDone) return;
        MissionDone = r.Passed;
        MissionSeconds = Time.time - startTime;
    }

    void OnParallel(ParkingResult r)
    {
        if (Mode != GameSession.Mode.Mission || Mission == null || Mission.Goal != Missions.Goal.Parallel || MissionDone || runner.IsFinished) return;
        MissionDone = r.Passed;
        MissionSeconds = Time.time - startTime;
        runner.Finish();
    }

    public int Stars(ExamReport report)
    {
        ExamDecision d = report.Decision;
        switch (Mode)
        {
            case GameSession.Mode.Exam: return Scoring.ExamStars(d.Passed, d.MinorCount, d.SeriousCount);
            case GameSession.Mode.Mission:
                return Scoring.MissionStars(MissionDone, MissionSeconds, Mission.Seconds, d.MinorCount, d.SeriousCount);
            default: return 0;
        }
    }

    void OnFinished(ExamReport report)
    {
        if (scored) return;
        scored = true;
        if (Application.isBatchMode || GameSession.Autoplay) return;   // tests and the self-test tour keep the records clean
        Records.AddDistance(km);
        if (Mode == GameSession.Mode.Exam) Records.ExamDone(report, Stars(report));
        else if (Mode == GameSession.Mode.Mission) Records.MissionDone(GameSession.MissionIndex, Stars(report), MissionSeconds, report);
        else PlayerPrefs.Save();
        bool rain = GameSession.Rain;
        var dn = FindFirstObjectByType<DayNightCycle>();
        bool passed = Mode == GameSession.Mode.Exam && report.Decision.Passed;
        var fresh = Records.CheckBadges(passed, passed && report.Faults.Count == 0, rain, dn != null && dn.IsNight);
        if (fresh.Count > 0)
        {
            string names = string.Join(", ", fresh.ConvertAll(b => GameSession.T(b.En, b.Fr)));
            DriverHud.Hint(GameSession.T("New badge: ", "Nouveau badge : ") + names, 8f);
        }
    }

    /// <summary>Title, colour and line for the report screen in this mode.</summary>
    public (string verdict, Color color, string reason) Describe(ExamReport report)
    {
        int stars = Stars(report);
        ExamDecision d = report.Decision;
        Color green = new Color(0.30f, 0.90f, 0.45f), red = new Color(1f, 0.33f, 0.33f), blue = new Color(0.30f, 0.66f, 1f);
        switch (Mode)
        {
            case GameSession.Mode.Exam:
                return (d.Passed ? GameSession.T("PASSED", "RÉUSSI") : GameSession.T("FAILED", "ÉCHOUÉ"), d.Passed ? green : red,
                        $"{Records.Stars(stars)}   {d.Reason}");
            case GameSession.Mode.Mission:
                string time = MissionDone ? $"{ReportFormatter.Clock(MissionSeconds)} ({GameSession.T("target", "objectif")} {ReportFormatter.Clock(Mission.Seconds)})"
                                          : GameSession.T("not finished", "pas terminée");
                return (MissionDone ? GameSession.T("MISSION DONE", "MISSION RÉUSSIE") : GameSession.T("MISSION NOT DONE", "MISSION RATÉE"),
                        MissionDone ? green : red, $"{Records.Stars(stars)}   {Mission.Title}: {time}");
            default:
                return (GameSession.T("FREE DRIVE", "CONDUITE LIBRE"), blue,
                        $"{km:0.0} km {GameSession.T("driven", "parcourus")} — {GameSession.T("faults here are tips, not a verdict", "les fautes sont des conseils, pas un verdict")}");
        }
    }
}
