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
        label.text = $"EXAM {ReportFormatter.Clock(shownSecond)}   " +
                     $"<color=#FFC832>minor {runner.MinorCount}</color>   " +
                     $"<color=#FF5050>serious {runner.SeriousCount}</color>";
    }
}
