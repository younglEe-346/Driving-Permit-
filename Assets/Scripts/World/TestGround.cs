using System;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// The test ground south of the start: a hill with a stop line (hill start) and a kerb with two
/// parked cars (parallel parking). Judges both everywhere (exam, free drive, missions):
///   * hill: <see cref="HillStartRule"/> (rolling back) while the car is on the up slope;
///   * hill mission: stop with the car's middle near the line, then drive over the top;
///   * parallel: stopped in the gap with the handbrake on, judged by <see cref="ParkingJudge"/>
///     (whole car inside, straight, facing the way of the traffic, no cone touched).
/// </summary>
public class TestGround : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] CarState car;
    [SerializeField] CarInput input;
    [SerializeField] CarCollisionReporter collisions;
    [Header("Hill (up slope along +x)")]
    [SerializeField] Vector3 slopeStart = new Vector3(-30f, 0f, -186f);
    [SerializeField] float slopeLength = 12f;
    [SerializeField] float slopeWidth = 5f;
    [SerializeField] float stopLineAlong = 7f;
    [Header("Parallel bay")]
    [SerializeField] Vector2 bayCenter = new Vector2(17.2f, -206.3f);
    [SerializeField] Vector2 baySize = new Vector2(2.6f, 6.6f);
    [SerializeField] Vector2 carSize = new Vector2(2.0f, 4.1f);

    readonly HillStartRule hill = new HillStartRule();
    readonly ParkingTestRule parallelRule = new ParkingTestRule();
    float stoppedFor;
    bool conesTouched, parkJudged;

    public HillStartRule Hill => hill;
    /// <summary>The car stopped at the hill line (the hill mission needs it).</summary>
    public bool StoppedAtLine { get; private set; }
    public bool OnSlope { get; private set; }
    public ParkingResult? LastParallel { get; private set; }
    public Vector3 LinePoint => slopeStart + Vector3.right * stopLineAlong;

    public static event Action<ParkingResult> ParallelJudged;
    public static event Action HillStopped;

    void Awake()
    {
        Guard.Present(this, runner, nameof(runner));
        Guard.Present(this, car, nameof(car));
        Guard.Present(this, input, nameof(input));
        Guard.Present(this, collisions, nameof(collisions));
    }

    void Start()
    {
        if (runner == null || car == null) { enabled = false; return; }
        runner.Register(hill);
        runner.Register(parallelRule);
    }

    void OnEnable() { if (collisions != null) collisions.Hit += OnHit; }
    void OnDisable() { if (collisions != null) collisions.Hit -= OnHit; }
    void OnHit(CarHit h) { if (h.Other.TryGetComponent(out Cone _) && InParallelArea(car.Position, 6f)) conesTouched = true; }

    void FixedUpdate()
    {
        if (runner.IsFinished) return;
        Vector3 p = car.Position;
        float along = p.x - slopeStart.x;
        OnSlope = along > 0.5f && along < slopeLength && Mathf.Abs(p.z - slopeStart.z) < slopeWidth * 0.5f + 0.5f;
        DrivingSnapshot snap = runner.Snapshot();
        int clean = hill.CleanStarts;
        hill.Track(OnSlope, Vector3.right, snap);
        if (hill.CleanStarts > clean) { Records.AddCount("hill"); DriverHud.Hint(GameSession.T("Clean hill start!", "Démarrage en côte réussi !"), 3f); }
        if (OnSlope && car.IsStopped && Mathf.Abs(along - stopLineAlong) < 2.2f && !StoppedAtLine)
        {
            StoppedAtLine = true;
            HillStopped?.Invoke();
            DriverHud.Hint(GameSession.T("Good. Now: hold the handbrake (Space), press W, let go of Space",
                                         "Bien. Maintenant : frein à main (Espace), accélérez, relâchez Espace"), 6f);
        }

        // parallel parking: judged once per visit, when stopped with the handbrake on
        if (!InParallelArea(p, 1.5f)) { stoppedFor = 0f; if (!InParallelArea(p, 12f)) { parkJudged = false; conesTouched = false; } return; }
        stoppedFor = car.IsStopped ? stoppedFor + Time.fixedDeltaTime : 0f;
        if (!parkJudged && stoppedFor > 0.5f && input != null && input.Handbrake) JudgeParallel();
    }

    bool InParallelArea(Vector3 p, float margin) =>
        Mathf.Abs(p.x - bayCenter.x) < baySize.y * 0.5f + margin && Mathf.Abs(p.z - bayCenter.y) < baySize.x * 0.5f + margin;

    public ParkingResult JudgeParallel()
    {
        parkJudged = true;
        Vector3 f = car.Forward;
        var s = new ParkingSituation(bayCenter, Vector2.right, baySize, new Vector2(car.Position.x, car.Position.z),
                                     new Vector2(f.x, f.z), carSize, conesTouched);
        ParkingResult r = ParkingJudge.Judge(s, 8f);
        LastParallel = r;
        if (r.Passed) Records.AddCount("parallel");
        parallelRule.Judged(r, runner.Snapshot());
        DriverHud.Hint(r.Passed ? GameSession.T("Parallel park: passed!", "Créneau : réussi !") : GameSession.T("Parallel park: ", "Créneau : ") + r.Summary, 5f);
        ParallelJudged?.Invoke(r);
        return r;
    }
}
