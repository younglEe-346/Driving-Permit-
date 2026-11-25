using System;
using System.IO;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>Saves the final report as a .txt file and prints it to the Console.</summary>
public class ReportFileWriter : MonoBehaviour
{
    [SerializeField] ExamRunner runner;

    public string LastPath { get; private set; }
    /// <summary>The report behind <see cref="LastPath"/> (listeners of runner.Finished run in any order).</summary>
    public ExamReport LastReport { get; private set; }
    public event Action<string> Saved;

    void Awake() => Guard.Assigned(this, runner, nameof(runner));
    void OnEnable() => runner.Finished += Write;
    void OnDisable() { if (runner != null) runner.Finished -= Write; }

    void Write(ExamReport report)
    {
        string text = ReportFormatter.Format(report);
        Debug.Log("[Report]\n" + text);
        try
        {
            string dir = Path.Combine(Application.persistentDataPath, "Reports");
            Directory.CreateDirectory(dir);
            LastPath = Path.Combine(dir, $"report_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            File.WriteAllText(LastPath, text);
            LastReport = report;
            Debug.Log("[Report] saved to " + LastPath);
            Saved?.Invoke(LastPath);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Report] could not save the report file: " + e.Message);
        }
    }
}
