using System;
using UnityEngine;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// Stopping on a slope, then moving off: the car must not roll back. Tracked from the moment
    /// the car stops on the hill until it has climbed <see cref="ClearMetres"/> past that point.
    /// Rolling back more than <see cref="MinorMetres"/> is Minor, more than
    /// <see cref="SeriousMetres"/> is Serious (the car behind would be hit). Once per stop.
    /// Pure C#: tested without Play.
    /// </summary>
    public sealed class HillStartRule : RuleBase
    {
        public const string RuleName = "Hill start";
        public override string Name => RuleName;

        public const float MinorMetres = 0.5f;
        public const float SeriousMetres = 2.5f;
        public const float ClearMetres = 3f;

        bool tracking;
        Vector3 stopPoint, uphill;
        float worst;

        public bool Tracking => tracking;
        /// <summary>Furthest roll back of the last (or current) hill start, metres.</summary>
        public float WorstRollback => worst;
        /// <summary>Hill starts finished without a fault.</summary>
        public int CleanStarts { get; private set; }

        /// <param name="onHill">The car is on a slope zone.</param>
        /// <param name="uphillDir">Uphill direction of that slope (flat, normalised).</param>
        public void Track(bool onHill, Vector3 uphillDir, in DrivingSnapshot car)
        {
            if (!tracking)
            {
                if (!onHill || !car.IsStopped) return;
                tracking = true;
                stopPoint = car.Position;
                uphill = uphillDir;
                worst = 0f;
                return;
            }
            float along = Vector3.Dot(car.Position - stopPoint, uphill);
            worst = Math.Max(worst, -along);
            if (along >= ClearMetres || (!onHill && along > 0f)) Finish(car);
            else if (!onHill && along < -ClearMetres) Finish(car);     // rolled right off the hill
        }

        void Finish(in DrivingSnapshot car)
        {
            tracking = false;
            if (worst > SeriousMetres) Raise(Severity.Serious, $"Rolled back {worst:0.0} m on the hill start", car);
            else if (worst > MinorMetres) Raise(Severity.Minor, $"Rolled back {worst:0.0} m on the hill start", car);
            else CleanStarts++;
        }
    }
}
