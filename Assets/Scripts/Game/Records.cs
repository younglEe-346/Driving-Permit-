using System.Collections.Generic;
using System.Linq;
using System.Text;
using DrivingPermit.Rules;
using UnityEngine;

/// <summary>
/// The player's saved history (PlayerPrefs): exams taken and passed, best stars and times,
/// the faults made most often, the best result of each mission and the distance driven.
/// </summary>
public static class Records
{
    static string P => DemoMode.On ? "dp.demo.rec." : "dp.rec.";   // the demo video keeps its own records

    public static int Exams => PlayerPrefs.GetInt(P + "exams", 0);
    public static int Passes => PlayerPrefs.GetInt(P + "passes", 0);
    public static int BestExamStars => PlayerPrefs.GetInt(P + "examStars", 0);
    public static float BestPassTime => PlayerPrefs.GetFloat(P + "passTime", 0f);
    public static float Kilometres => PlayerPrefs.GetFloat(P + "km", 0f);

    public static int MissionStars(int i) => PlayerPrefs.GetInt(P + "m" + i + ".stars", 0);
    public static float MissionTime(int i) => PlayerPrefs.GetFloat(P + "m" + i + ".time", 0f);

    public static int Fines => PlayerPrefs.GetInt(P + "fines", 0);
    public static int CleanPasses => PlayerPrefs.GetInt(P + "cleanPasses", 0);
    public static void AddFine(int dirhams) { if (!Application.isBatchMode) PlayerPrefs.SetInt(P + "fines", Fines + dirhams); }

    /// <summary>Counters for the badges: "hill", "parallel", "ambulance", "child".</summary>
    public static int Count(string key) => PlayerPrefs.GetInt(P + "count." + key, 0);
    public static void AddCount(string key, int n = 1) { if (!Application.isBatchMode && n > 0) PlayerPrefs.SetInt(P + "count." + key, Count(key) + n); }

    public static HashSet<string> Badges()
    {
        return new HashSet<string>(PlayerPrefs.GetString(P + "badges", "").Split('|').Where(s => s.Length > 0));
    }

    /// <summary>Checks the badges after a run; saves and returns the new ones.</summary>
    public static List<DrivingPermit.Rules.Badges.Badge> CheckBadges(bool passedNow, bool cleanNow, bool rainNow, bool nightNow)
    {
        int three = 0;
        for (int i = 0; i < Missions.All.Length; i++) if (MissionStars(i) >= 3) three++;
        var stats = new BadgeStats
        {
            Exams = Exams, Passes = Passes, CleanPasses = CleanPasses, Kilometres = Kilometres,
            MissionsWithThreeStars = three, MissionCount = Missions.All.Length,
            CleanHillStarts = Count("hill"), ParallelParks = Count("parallel"),
            AmbulancesLetPast = Count("ambulance"), ChildStops = Count("child"),
            PassedNow = passedNow, CleanNow = cleanNow, RainNow = rainNow, NightNow = nightNow,
        };
        HashSet<string> owned = Badges();
        var fresh = DrivingPermit.Rules.Badges.NewlyEarned(stats, owned);
        if (fresh.Count > 0)
        {
            foreach (var b in fresh) owned.Add(b.Id);
            PlayerPrefs.SetString(P + "badges", string.Join("|", owned));
            PlayerPrefs.Save();
        }
        return fresh;
    }

    public static void AddDistance(float km) => PlayerPrefs.SetFloat(P + "km", Kilometres + Mathf.Max(0f, km));

    public static void ExamDone(ExamReport report, int stars)
    {
        PlayerPrefs.SetInt(P + "exams", Exams + 1);
        if (report.Decision.Passed)
        {
            PlayerPrefs.SetInt(P + "passes", Passes + 1);
            if (report.Faults.Count == 0) PlayerPrefs.SetInt(P + "cleanPasses", CleanPasses + 1);
            if (BestPassTime <= 0f || report.DurationSeconds < BestPassTime) PlayerPrefs.SetFloat(P + "passTime", report.DurationSeconds);
        }
        if (stars > BestExamStars) PlayerPrefs.SetInt(P + "examStars", stars);
        CountFaults(report);
        PlayerPrefs.Save();
    }

    /// <summary>Saves the mission result; true when it beats the old best.</summary>
    public static bool MissionDone(int i, int stars, float seconds, ExamReport report)
    {
        bool better = stars > MissionStars(i) || (stars == MissionStars(i) && stars > 0 && (MissionTime(i) <= 0f || seconds < MissionTime(i)));
        if (better)
        {
            PlayerPrefs.SetInt(P + "m" + i + ".stars", stars);
            PlayerPrefs.SetFloat(P + "m" + i + ".time", seconds);
        }
        CountFaults(report);
        PlayerPrefs.Save();
        return better;
    }

    static void CountFaults(ExamReport report)
    {
        foreach (Fault f in report.Faults)
        {
            string key = P + "fault." + f.Rule;
            PlayerPrefs.SetInt(key, PlayerPrefs.GetInt(key, 0) + 1);
            string names = PlayerPrefs.GetString(P + "faultNames", "");
            if (!names.Split('|').Contains(f.Rule)) PlayerPrefs.SetString(P + "faultNames", names.Length == 0 ? f.Rule : names + "|" + f.Rule);
        }
    }

    public static List<(string rule, int count)> TopFaults(int n)
    {
        string names = PlayerPrefs.GetString(P + "faultNames", "");
        return names.Split('|').Where(s => s.Length > 0)
                    .Select(r => (r, PlayerPrefs.GetInt(P + "fault." + r, 0)))
                    .OrderByDescending(x => x.Item2).Take(n).ToList();
    }

    /// <summary>Stars as coloured dots: gold for earned, grey for missing.</summary>
    public static string Stars(int stars, int of = 3)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < of; i++) sb.Append(i < stars ? "<color=#FFD24D>●</color>" : "<color=#55606B>●</color>");
        return sb.ToString();
    }

    public static string Summary()
    {
        string T(string en, string fr) => GameSession.T(en, fr);
        var sb = new StringBuilder();
        sb.Append($"<b>{T("Exams taken", "Examens passés")}</b>  {Exams}      <b>{T("Passed", "Réussis")}</b>  {Passes}");
        if (Exams > 0) sb.Append($"  ({100f * Passes / Exams:0}%)");
        sb.Append($"\n<b>{T("Best exam", "Meilleur examen")}</b>  {Stars(BestExamStars)}");
        if (BestPassTime > 0f) sb.Append($"      <b>{T("Fastest pass", "Réussite la plus rapide")}</b>  {ReportFormatter.Clock(BestPassTime)}");
        sb.Append($"\n<b>{T("Distance driven", "Distance parcourue")}</b>  {Kilometres:0.0} km");
        sb.Append($"\n\n<b>{T("Missions", "Missions")}</b>");
        for (int i = 0; i < Missions.All.Length; i++)
        {
            sb.Append($"\n  {Missions.All[i].Title}   {Stars(MissionStars(i))}");
            if (MissionTime(i) > 0f) sb.Append($"   {ReportFormatter.Clock(MissionTime(i))}");
        }
        if (Fines > 0) sb.Append($"\n<b>{T("Police fines", "Amendes")}</b>  {Fines} DH");
        HashSet<string> owned = Badges();
        sb.Append($"\n\n<b>{T("Badges", "Badges")}</b>  {owned.Count} / {DrivingPermit.Rules.Badges.All.Length}");
        foreach (var b in DrivingPermit.Rules.Badges.All)
        {
            bool has = owned.Contains(b.Id);
            sb.Append(has ? $"\n  <color=#FFD24D>★</color> {T(b.En, b.Fr)}" : $"\n  <color=#55606B>☆ {T(b.En, b.Fr)} — {T(b.HowEn, b.HowFr)}</color>");
        }
        var top = TopFaults(4);
        sb.Append($"\n\n<b>{T("Faults made most often", "Fautes les plus fréquentes")}</b>");
        if (top.Count == 0) sb.Append($"\n  {T("None yet", "Aucune pour l'instant")}");
        foreach (var (rule, count) in top) sb.Append($"\n  {rule}  ×{count}");
        return sb.ToString();
    }
}
