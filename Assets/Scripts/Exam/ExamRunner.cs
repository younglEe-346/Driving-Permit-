using System;
using System.Collections.Generic;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Hosts the plain C# Examiner and runs every registered IRule's Check once per physics
/// step with a snapshot of the car. Rule adapters register their rule in Start.
/// Runs after CarState (execution order) so the snapshot is always fresh.
/// </summary>
[DefaultExecutionOrder(100)]
public class ExamRunner : MonoBehaviour
{
    [SerializeField] CarState car;
    [Tooltip("This many minor faults fails the exam (one serious fault always fails).")]
    [SerializeField] int minorFaultsToFail = 5;

    readonly List<IRule> rules = new List<IRule>();
    Examiner examiner;

    /// <summary>Seconds since the exam started (physics clock).</summary>
    public float Elapsed { get; private set; }
    public bool IsFinished => Examiner.IsFinished;
    public int MinorCount => Examiner.MinorCount;
    public int SeriousCount => Examiner.SeriousCount;
    public IReadOnlyList<Fault> Faults => Examiner.Faults;
    public ExamReport Report { get; private set; }

    public event Action<Fault> FaultRecorded;
    public event Action<ExamReport> Finished;

    Examiner Examiner
    {
        get
        {
            if (examiner == null)
            {
                examiner = new Examiner(new ExamPolicy(minorFaultsToFail));
                examiner.FaultRecorded += f =>
                {
                    Debug.Log($"[Examiner] {f}");
                    FaultRecorded?.Invoke(f);
                };
            }
            return examiner;
        }
    }

    void Awake()
    {
        if (!Guard.Assigned(this, car, nameof(car))) enabled = false;
    }

    public void Register(IRule rule)
    {
        if (rule == null || rules.Contains(rule)) return;
        rules.Add(rule);
        Examiner.Listen(rule);
    }

    public void AddNote(string note) => Examiner.AddNote(note);

    public DrivingSnapshot Snapshot()
    {
        return new DrivingSnapshot(Elapsed, car.Position, car.HeadingDeg, car.SpeedKmh,
                                   car.ForwardSpeedKmh, car.IsStopped, car.Indicator);
    }

    void FixedUpdate()
    {
        if (Examiner.IsFinished) return;
        Elapsed += Time.fixedDeltaTime;
        DrivingSnapshot snapshot = Snapshot();
        for (int i = 0; i < rules.Count; i++) rules[i].Check(snapshot);
    }

    /// <summary>Ends the exam (once) and publishes the report.</summary>
    public void Finish()
    {
        if (Examiner.IsFinished) return;
        Report = Examiner.Finish(Elapsed);
        Finished?.Invoke(Report);
    }
}
