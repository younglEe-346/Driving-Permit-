using DrivingPermit.Rules;
using TMPro;
using UnityEngine;

/// <summary>Shows the running exam: minor and serious fault counts and the exam clock.</summary>
public class ExamStatusDisplay : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] TextMeshProUGUI label;

    int shownSecond = -1;

    void Awake()
    {
        bool ok = Guard.Assigned(this, runner, nameof(runner))
                & Guard.Assigned(this, label, nameof(label));
        if (!ok) enabled = false;
    }

    void OnEnable() => runner.FaultRecorded += OnFault;
    void OnDisable() { if (runner != null) runner.FaultRecorded -= OnFault; }

    void OnFault(Fault _) => Refresh();

    void Update()
    {
        int second = (int)runner.Elapsed;
        if (second != shownSecond) Refresh();
    }

    void Refresh()
    {
        shownSecond = (int)runner.Elapsed;
        label.text = $"<color=#B3C2D1>EXAM</color>  <b>{ReportFormatter.Clock(shownSecond)}</b>" +
                     $"<space=1.1em><color=#FFC832>\u25CF</color> {runner.MinorCount} minor" +
                     $"<space=0.9em><color=#FF5050>\u25CF</color> {runner.SeriousCount} serious";
    }
}
