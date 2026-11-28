using System.IO;
using System.Text;
using DrivingPermit.Rules;
using TMPro;
using UnityEngine;

/// <summary>
/// The end-of-exam screen. Hides the driving HUD and shows the result in fixed places that cannot
/// run into each other: verdict and reason, three tiles (time, minor, serious), the fault list
/// (its text shrinks to fit however many faults there are), a footer with the restart key and where
/// the report was saved, and the fault map on the right.
/// </summary>
public class ReportScreen : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] ReportFileWriter fileWriter;
    [SerializeField] GameObject panel;
    [Tooltip("The driving HUD (speed, minimap...): faded out under the report.")]
    [SerializeField] CanvasGroup hudWidgets;
    [SerializeField] TextMeshProUGUI verdictText;
    [SerializeField] TextMeshProUGUI reasonText;
    [SerializeField] TextMeshProUGUI durationText;
    [SerializeField] TextMeshProUGUI minorText;
    [SerializeField] TextMeshProUGUI seriousText;
    [SerializeField] TextMeshProUGUI faultsText;
    [SerializeField] TextMeshProUGUI savedText;
    [SerializeField] FaultMapView faultMap;

    public string FaultList => faultsText != null ? faultsText.text : "";

    void Awake()
    {
        bool ok = Guard.Assigned(this, runner, nameof(runner))
                & Guard.Assigned(this, panel, nameof(panel))
                & Guard.Assigned(this, verdictText, nameof(verdictText))
                & Guard.Assigned(this, reasonText, nameof(reasonText))
                & Guard.Assigned(this, durationText, nameof(durationText))
                & Guard.Assigned(this, minorText, nameof(minorText))
                & Guard.Assigned(this, seriousText, nameof(seriousText))
                & Guard.Assigned(this, faultsText, nameof(faultsText))
                & Guard.Assigned(this, savedText, nameof(savedText))
                & Guard.Assigned(this, faultMap, nameof(faultMap));
        if (!ok) { enabled = false; return; }
        panel.SetActive(false);
    }

    void OnEnable()
    {
        runner.Finished += Show;
        if (fileWriter != null) fileWriter.Saved += ShowPath;
    }

    void OnDisable()
    {
        if (runner != null) runner.Finished -= Show;
        if (fileWriter != null) fileWriter.Saved -= ShowPath;
    }

    void Show(ExamReport report)
    {
        ExamDecision d = report.Decision;
        verdictText.text = d.Passed ? "PASSED" : "FAILED";
        verdictText.color = d.Passed ? new Color(0.30f, 0.90f, 0.45f) : new Color(1f, 0.33f, 0.33f);
        reasonText.text = d.Reason;
        if (ModeDirector.Instance != null)
        {
            var (verdict, color, reason) = ModeDirector.Instance.Describe(report);
            verdictText.text = verdict;
            verdictText.color = color;
            reasonText.text = reason;
        }
        durationText.text = ReportFormatter.Clock(report.DurationSeconds);
        minorText.text = d.MinorCount.ToString();
        seriousText.text = d.SeriousCount.ToString();
        faultsText.text = FaultLines(report);
        savedText.text = "";
        // the file writer also listens to Finished and may have saved (and announced) this report already
        if (fileWriter != null && fileWriter.LastReport == report && fileWriter.LastPath != null) ShowPath(fileWriter.LastPath);
        if (hudWidgets != null) { hudWidgets.alpha = 0f; hudWidgets.blocksRaycasts = false; }
        panel.SetActive(true);
        faultMap.Show(report.Faults);
    }

    static string FaultLines(ExamReport report)
    {
        var sb = new StringBuilder();
        if (report.Faults.Count == 0) sb.Append("<color=#4CE673>No faults. Well driven!</color>");
        for (int i = 0; i < report.Faults.Count; i++)
        {
            Fault f = report.Faults[i];
            bool serious = f.Severity == Severity.Serious;
            if (i > 0) sb.Append('\n');
            sb.Append($"<color=#8796A5>{i + 1,2}</color>  <color=#B3C2D1>{ReportFormatter.Clock(f.Time)}</color>  ");
            sb.Append(serious ? "<color=#FF5454><b>SERIOUS</b></color>" : "<color=#FFC832><b>minor</b></color>");
            sb.Append($"  <b>{f.Rule}</b> — {f.Description}");
        }
        if (report.Notes.Count > 0)
        {
            sb.Append("\n\n<color=#B3C2D1>Notes</color>");
            foreach (string n in report.Notes) sb.Append("\n• " + n);
        }
        return sb.ToString();
    }

    void ShowPath(string path)
    {
        // The full path is long (and in the log): show the folder and file name.
        string file = Path.GetFileName(path);
        string folder = Path.GetFileName(Path.GetDirectoryName(path));
        savedText.text = $"Report saved: <color=#FFFFFF>{folder}/{file}</color>  <color=#8796A5>(in the game's data folder)</color>";
    }
}
