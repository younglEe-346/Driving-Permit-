using DrivingPermit.Rules;
using UnityEngine;

namespace DrivingPermit.Tests
{
    /// <summary>Builds DrivingSnapshots for tests.</summary>
    static class Snap
    {
        public static DrivingSnapshot At(float time, float speedKmh, float heading = 0f,
                                         TurnSignal indicator = TurnSignal.Off)
        {
            return new DrivingSnapshot(time, Vector3.zero, heading, speedKmh, speedKmh,
                                       speedKmh < 0.5f, indicator);
        }
    }
}
