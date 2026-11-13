using UnityEngine;

namespace DrivingPermit.Rules
{
    /// <summary>Everything needed to judge a parking attempt, flattened to the ground plane (x, z).</summary>
    public readonly struct ParkingSituation
    {
        public readonly Vector2 BayCenter;
        /// <summary>Unit vector pointing OUT of the bay, towards the aisle. A reversed-in car faces this way.</summary>
        public readonly Vector2 BayForward;
        /// <summary>x = width, y = length (along BayForward).</summary>
        public readonly Vector2 BaySize;
        public readonly Vector2 CarCenter;
        public readonly Vector2 CarForward;
        /// <summary>x = width, y = length.</summary>
        public readonly Vector2 CarSize;
        public readonly bool ConesTouched;

        public ParkingSituation(Vector2 bayCenter, Vector2 bayForward, Vector2 baySize,
                                Vector2 carCenter, Vector2 carForward, Vector2 carSize, bool conesTouched)
        {
            BayCenter = bayCenter;
            BayForward = bayForward.normalized;
            BaySize = baySize;
            CarCenter = carCenter;
            CarForward = carForward.normalized;
            CarSize = carSize;
            ConesTouched = conesTouched;
        }
    }

    public readonly struct ParkingResult
    {
        public readonly bool Passed;
        public readonly bool Inside;
        public readonly bool Straight;
        public readonly float AngleDeg;
        public readonly bool ConesTouched;
        public readonly string Summary;

        public ParkingResult(bool inside, bool straight, float angleDeg, bool conesTouched, string summary)
        {
            Inside = inside;
            Straight = straight;
            AngleDeg = angleDeg;
            ConesTouched = conesTouched;
            Passed = inside && straight && !conesTouched;
            Summary = summary;
        }
    }

    /// <summary>
    /// Reverse parking test: passed if the whole car footprint is inside the bay, the car is
    /// straight within maxAngleDeg AND faces out of the bay (so it reversed in), and no cone
    /// was touched. Pure function: no Unity objects, testable without Play.
    /// </summary>
    public static class ParkingJudge
    {
        public static ParkingResult Judge(in ParkingSituation s, float maxAngleDeg = 10f)
        {
            float angle = Vector2.Angle(s.CarForward, s.BayForward);
            bool straight = angle <= maxAngleDeg;
            bool inside = FootprintInside(s);

            string summary;
            if (inside && straight && !s.ConesTouched)
            {
                summary = $"PASSED: inside the bay, {angle:0.0} deg off straight, no cone touched";
            }
            else
            {
                summary = "FAILED:";
                if (!inside) summary += " car not fully inside the bay;";
                if (angle >= 180f - maxAngleDeg) summary += " car drove in forwards (must reverse in);";
                else if (!straight) summary += $" {angle:0.0} deg off straight (max {maxAngleDeg:0});";
                if (s.ConesTouched) summary += " a cone was touched;";
                summary = summary.TrimEnd(';');
            }

            return new ParkingResult(inside, straight, angle, s.ConesTouched, summary);
        }

        static bool FootprintInside(in ParkingSituation s)
        {
            Vector2 carRight = new Vector2(s.CarForward.y, -s.CarForward.x);
            Vector2 bayRight = new Vector2(s.BayForward.y, -s.BayForward.x);
            Vector2 halfCar = s.CarSize * 0.5f;
            Vector2 halfBay = s.BaySize * 0.5f;

            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector2 corner = s.CarCenter + carRight * (sx * halfCar.x) + s.CarForward * (sz * halfCar.y);
                    Vector2 local = corner - s.BayCenter;
                    float lx = Vector2.Dot(local, bayRight);
                    float lz = Vector2.Dot(local, s.BayForward);
                    if (Mathf.Abs(lx) > halfBay.x || Mathf.Abs(lz) > halfBay.y) return false;
                }
            }
            return true;
        }
    }
}
