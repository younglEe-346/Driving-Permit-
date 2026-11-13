using DrivingPermit.Rules;
using TMPro;
using UnityEngine;

/// <summary>Shows the final report (text + fault map) when the exam finishes.</summary>
public class ReportScreen : MonoBehaviour
{
    [SerializeField] ExamRunner runner;
    [SerializeField] ReportFileWriter fileWriter;
    [SerializeField] GameObject panel;
    [SerializeField] TextMeshProUGUI reportText;
    [SerializeField] FaultMapView faultMap;

    string body;

    void Awake()
    {
        bool ok = Guard.Assigned(this, runner, nameof(runner))
                & Guard.Assigned(this, panel, nameof(panel))
                & Guard.Assigned(this, reportText, nameof(reportText))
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
        body = ReportFormatter.Format(report, richText: true) + "\n<size=80%>[R] restart</size>";
        reportText.text = body;
        panel.SetActive(true);
        faultMap.Show(report.Faults);
    }

    void ShowPath(string path)
    {
        reportText.text = body + $"\n<size=60%>Saved: {path}</size>";
    }
}
