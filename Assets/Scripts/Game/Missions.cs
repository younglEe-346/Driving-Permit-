using UnityEngine;

/// <summary>Short driving jobs with a target time, picked from the menu.</summary>
public static class Missions
{
    public enum Goal { Reach, Park }

    public sealed class Mission
    {
        public string En, Fr, BriefEn, BriefFr;
        /// <summary>0 car, 1 truck, 2 motorcycle.</summary>
        public int Vehicle;
        public Vector3 Start;
        public float StartYaw;
        public Goal Goal;
        public Vector3 Target;
        public float Radius = 7f;
        /// <summary>Target time for three stars, seconds.</summary>
        public float Seconds;

        public string Title => GameSession.T(En, Fr);
        public string Brief => GameSession.T(BriefEn, BriefFr);
    }

    public static readonly Mission[] All =
    {
        new Mission
        {
            En = "Park it", Fr = "Le créneau",
            BriefEn = "Reverse into the coned bay, stop, pull the handbrake",
            BriefFr = "Garez-vous en marche arrière entre les cônes, arrêtez-vous, frein à main",
            Vehicle = 0, Start = new Vector3(-88f, 0.7f, -28f), StartYaw = 90f, Goal = Goal.Park, Seconds = 40f,
        },
        new Mission
        {
            En = "Market delivery", Fr = "Livraison au marché",
            BriefEn = "Drive the truck to the market street", BriefFr = "Conduisez le camion jusqu'à la rue du marché",
            Vehicle = 1, Start = new Vector3(2f, 0.7f, -130f), StartYaw = 0f,
            Goal = Goal.Reach, Target = new Vector3(82f, 0f, -70f), Seconds = 75f,
        },
        new Mission
        {
            En = "Bike courier", Fr = "Coursier à moto",
            BriefEn = "Ride to the STOP on East Street", BriefFr = "Allez jusqu'au STOP de la rue Est",
            Vehicle = 2, Start = new Vector3(-45f, 0.7f, -102f), StartYaw = 90f,
            Goal = Goal.Reach, Target = new Vector3(158f, 0f, 55f), Seconds = 60f,
        },
    };
}
