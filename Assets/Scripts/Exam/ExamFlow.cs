using DrivingPermit.Rules;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Decides when the exam ends and restarts: [Enter] finishes at any time, a judged parking
/// test finishes it automatically, [R] restarts the scene. The game pauses on the report.
/// </summary>
public class ExamFlow : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] SessionInput session;
    [SerializeField] ParkingChecker parking;
    [SerializeField] float finishDelayAfterParking = 1.5f;
    [SerializeField] bool pauseOnReport = true;

    float finishAt = -1f;

    /// <summary>A judged parking finishes the run (off in free drive).</summary>
    public bool FinishOnParking { get; set; } = true;

    void Awake()
    {
        bool ok = Guard.Assigned(this, runner, nameof(runner))
                & Guard.Assigned(this, session, nameof(session))
                & Guard.Assigned(this, parking, nameof(parking));
        if (!ok) enabled = false;
        Time.timeScale = 1f;
    }

    void OnEnable()
    {
        session.FinishPressed += FinishNow;
        session.RestartPressed += Restart;
        parking.Judged += OnParkingJudged;
        runner.Finished += OnFinished;
    }

    void OnDisable()
    {
        if (session != null)
        {
            session.FinishPressed -= FinishNow;
            session.RestartPressed -= Restart;
        }
        if (parking != null) parking.Judged -= OnParkingJudged;
        if (runner != null) runner.Finished -= OnFinished;
    }

    void OnDestroy() => Time.timeScale = 1f;

    void OnParkingJudged(ParkingResult _)
    {
        if (FinishOnParking) finishAt = Time.time + finishDelayAfterParking;
    }

    void Update()
    {
        if (finishAt < 0f || Time.time < finishAt) return;
        finishAt = -1f;
        FinishNow();
    }

    void FinishNow() => runner.Finish();

    void OnFinished(ExamReport _)
    {
        if (pauseOnReport) Time.timeScale = 0f;
    }

    void Restart()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
}
