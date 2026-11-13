using System;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// Runs the reverse-parking test. When the car is inside the bay area, stopped, and the
/// driver pulls the handbrake ("I'm done"), the attempt is judged by the plain C#
/// ParkingJudge. Touching any cone during the exam fails the test.
/// </summary>
public class ParkingChecker : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] RoadSensor sensor;
    [SerializeField] CarState car;
    [SerializeField] CarInput input;
    [SerializeField] CarCollisionReporter collisions;
    [Tooltip("Car footprint used for the 'inside the bay' check: x = width (with wheels), y = length.")]
    [SerializeField] Vector2 carSize = new Vector2(2.2f, 4f);
    [SerializeField] float maxAngleDeg = 10f;
    [SerializeField] float settleSeconds = 0.5f;

    readonly ParkingTestRule rule = new ParkingTestRule();
    ParkingBay bay;
    bool conesTouched;
    float stoppedFor;

    public bool HasJudged { get; private set; }
    public ParkingResult LastResult { get; private set; }
    public bool IsInBayArea => bay != null;
    public event Action<ParkingResult> Judged;

    void Awake()
    {
        bool ok = Guard.Assigned(this, runner, nameof(runner))
                & Guard.Assigned(this, sensor, nameof(sensor))
                & Guard.Assigned(this, car, nameof(car))
                & Guard.Assigned(this, input, nameof(input))
                & Guard.Assigned(this, collisions, nameof(collisions));
        if (!ok) enabled = false;
    }

    void Start() => runner.Register(rule);

    void OnEnable()
    {
        sensor.Entered += OnEntered;
        sensor.Exited += OnExited;
        collisions.Hit += OnHit;
    }

    void OnDisable()
    {
        if (sensor != null)
        {
            sensor.Entered -= OnEntered;
            sensor.Exited -= OnExited;
        }
        if (collisions != null) collisions.Hit -= OnHit;
    }

    void OnEntered(RoadMarker marker)
    {
        if (marker is ParkingBay b) bay = b;
    }

    void OnExited(RoadMarker marker)
    {
        if (marker is ParkingBay b && b == bay) bay = null;
    }

    void OnHit(CarHit hit)
    {
        if (hit.Other.TryGetComponent(out Cone _)) conesTouched = true;
    }

    void FixedUpdate()
    {
        if (HasJudged || bay == null || runner.IsFinished) return;

        stoppedFor = car.IsStopped ? stoppedFor + Time.fixedDeltaTime : 0f;
        if (stoppedFor >= settleSeconds && input.Handbrake) JudgeNow();
    }

    /// <summary>Judges the car where it is now (also used by tests and the debug poses).</summary>
    public ParkingResult JudgeNow()
    {
        ParkingBay target = bay;
        if (target == null)
        {
            Debug.LogWarning("[ParkingChecker] JudgeNow called while the car is not in a bay area.", this);
            return default;
        }

        Vector3 p = car.Position;
        Vector3 f = car.Forward;
        var situation = new ParkingSituation(target.Center2D, target.Forward2D, target.Size,
                                             new Vector2(p.x, p.z), new Vector2(f.x, f.z), carSize, conesTouched);
        ParkingResult result = ParkingJudge.Judge(situation, maxAngleDeg);

        HasJudged = true;
        LastResult = result;
        runner.AddNote("Parking test " + result.Summary);
        rule.Judged(result, runner.Snapshot());
        Debug.Log("[ParkingChecker] " + result.Summary);
        Judged?.Invoke(result);
        return result;
    }

    /// <summary>Allows a new attempt (debug poses).</summary>
    public void ResetAttempt(bool clearCones)
    {
        HasJudged = false;
        stoppedFor = 0f;
        if (clearCones) conesTouched = false;
    }
}
