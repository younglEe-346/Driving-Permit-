using DrivingPermit.Rules;
using TMPro;
using UnityEngine;

/// <summary>Pops up each new fault on screen for a few seconds.</summary>
public class FaultToast : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] TextMeshProUGUI label;
    [SerializeField] float showSeconds = 3.5f;
    [SerializeField] Color minorColor = new Color(1f, 0.8f, 0.2f);
    [SerializeField] Color seriousColor = new Color(1f, 0.3f, 0.3f);

    float hideIn;

    void Awake()
    {
        bool ok = Guard.Assigned(this, runner, nameof(runner))
                & Guard.Assigned(this, label, nameof(label));
        if (!ok) { enabled = false; return; }
        label.text = string.Empty;
    }

    void OnEnable() => runner.FaultRecorded += Show;
    void OnDisable() { if (runner != null) runner.FaultRecorded -= Show; }

    void Show(Fault f)
    {
        if (DemoMode.On) return;   // the demo video draws its own verdicts
        bool serious = f.Severity == Severity.Serious;
        label.color = serious ? seriousColor : minorColor;
        label.text = $"{(serious ? "SERIOUS" : "MINOR")} FAULT - {f.Rule}\n<size=70%>{f.Description}</size>";
        hideIn = showSeconds;
    }

    void Update()
    {
        if (hideIn <= 0f) return;
        hideIn -= Time.unscaledDeltaTime;
        if (hideIn <= 0f) label.text = string.Empty;
    }
}
