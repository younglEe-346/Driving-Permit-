using System;
using System.Collections.Generic;

namespace DrivingPermit.Rules
{
    /// <summary>What the badges look at (the saved records plus the run that just ended).</summary>
    public struct BadgeStats
    {
        public int Exams, Passes, CleanPasses;
        public float Kilometres;
        public int MissionsWithThreeStars, MissionCount;
        public int CleanHillStarts, ParallelParks;
        public int AmbulancesLetPast, ChildStops;
        // the run that just ended
        public bool PassedNow, CleanNow, RainNow, NightNow;
    }

    /// <summary>
    /// The badge list and the test for each. Pure C#: tested without Play.
    /// Ids never change (they are saved).
    /// </summary>
    public static class Badges
    {
        public sealed class Badge
        {
            public readonly string Id, En, Fr, HowEn, HowFr;
            public readonly Func<BadgeStats, bool> Earned;
            public Badge(string id, string en, string fr, string howEn, string howFr, Func<BadgeStats, bool> earned)
            { Id = id; En = en; Fr = fr; HowEn = howEn; HowFr = howFr; Earned = earned; }
        }

        public static readonly Badge[] All =
        {
            new Badge("first_pass", "Licensed!", "Permis en poche !", "Pass the exam", "Réussir l'examen", s => s.Passes >= 1),
            new Badge("clean", "Spotless", "Sans faute", "Pass with no fault at all", "Réussir sans aucune faute", s => s.CleanPasses >= 1),
            new Badge("five_passes", "Old hand", "Habitué", "Pass the exam 5 times", "Réussir 5 examens", s => s.Passes >= 5),
            new Badge("rain", "Rain master", "Roi de la pluie", "Pass with no fault in the rain", "Réussir sans faute sous la pluie", s => s.PassedNow && s.CleanNow && s.RainNow),
            new Badge("night", "Night owl", "Oiseau de nuit", "Pass an exam at night", "Réussir un examen de nuit", s => s.PassedNow && s.NightNow),
            new Badge("missions", "Mission ace", "As des missions", "Three stars on every mission", "Trois étoiles à toutes les missions", s => s.MissionCount > 0 && s.MissionsWithThreeStars >= s.MissionCount),
            new Badge("hill", "Handbrake hero", "Héros du frein à main", "3 hill starts with no roll back", "3 démarrages en côte sans reculer", s => s.CleanHillStarts >= 3),
            new Badge("parallel", "Tight spot", "Créneau parfait", "Finish the parallel park", "Réussir le créneau", s => s.ParallelParks >= 1),
            new Badge("ambulance", "Good citizen", "Bon citoyen", "Let an ambulance pass", "Laisser passer une ambulance", s => s.AmbulancesLetPast >= 1),
            new Badge("child", "Quick feet", "Bons réflexes", "Stop in time for a child", "S'arrêter à temps pour un enfant", s => s.ChildStops >= 1),
            new Badge("km100", "Road trip", "Grand voyage", "Drive 100 km in total", "Rouler 100 km au total", s => s.Kilometres >= 100f),
        };

        /// <summary>Badges earned now that were not in <paramref name="owned"/> yet.</summary>
        public static List<Badge> NewlyEarned(in BadgeStats stats, ICollection<string> owned)
        {
            var result = new List<Badge>();
            foreach (Badge b in All)
                if (!owned.Contains(b.Id) && b.Earned(stats)) result.Add(b);
            return result;
        }
    }
}
