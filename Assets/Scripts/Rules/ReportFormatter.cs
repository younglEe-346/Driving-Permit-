using System.Text;

namespace DrivingPermit.Rules
{
    /// <summary>Turns an ExamReport into readable text (report screen and .txt file).</summary>
    public static class ReportFormatter
    {
        public static string Format(ExamReport report, bool richText = false)
        {
            var sb = new StringBuilder();
            ExamDecision d = report.Decision;

            string verdict = d.Passed ? "PASS" : "FAIL";
            if (richText) verdict = d.Passed ? "<color=#3CDC64>PASS</color>" : "<color=#FF5050>FAIL</color>";

            sb.AppendLine($"DRIVING PERMIT - RESULT: {verdict}");
            sb.AppendLine($"Reason: {d.Reason}");
            sb.AppendLine($"Duration: {Clock(report.DurationSeconds)}   Minor: {d.MinorCount}   Serious: {d.SeriousCount}");
            sb.AppendLine();

            if (report.Faults.Count == 0)
            {
                sb.AppendLine("No faults. Well driven!");
            }
            else
            {
                sb.AppendLine("Faults (number = marker on the map):");
                for (int i = 0; i < report.Faults.Count; i++)
                {
                    Fault f = report.Faults[i];
                    string sev = f.Severity == Severity.Serious ? "SERIOUS" : "minor";
                    if (richText)
                        sev = f.Severity == Severity.Serious ? "<color=#FF5050>SERIOUS</color>" : "<color=#FFC832>minor</color>";
                    sb.AppendLine($"{i + 1,2}. {Clock(f.Time)}  {sev}  {f.Rule}: {f.Description}  @ (x {f.Position.x:0}, z {f.Position.z:0})");
                }
            }

            if (report.Notes.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Notes:");
                foreach (string n in report.Notes) sb.AppendLine(" - " + n);
            }

            return sb.ToString();
        }

        public static string Clock(float seconds)
        {
            if (seconds < 0f) seconds = 0f;
            int m = (int)(seconds / 60f);
            float s = seconds - m * 60;
            return $"{m:00}:{s:00.0}";
        }
    }
}
