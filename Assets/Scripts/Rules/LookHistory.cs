using System;

namespace DrivingPermit.Rules
{
    /// <summary>
    /// Remembers when the driver last looked over each shoulder (free look far enough to the
    /// side). Fed every step with the look yaw (degrees, relative to the car, positive = right).
    /// Pure C#: tested without Play.
    /// </summary>
    public sealed class LookHistory
    {
        /// <summary>A look this far to one side counts as a shoulder check.</summary>
        public const float ShoulderDeg = 50f;

        public float LastLeft { get; private set; } = float.NegativeInfinity;
        public float LastRight { get; private set; } = float.NegativeInfinity;

        public void Track(float lookYawDeg, float time)
        {
            if (lookYawDeg <= -ShoulderDeg) LastLeft = time;
            else if (lookYawDeg >= ShoulderDeg) LastRight = time;
        }

        /// <summary>Did the driver look over that shoulder in the last <paramref name="seconds"/>?</summary>
        public bool LookedWithin(TurnSignal side, float now, float seconds)
        {
            float last = side == TurnSignal.Left ? LastLeft : side == TurnSignal.Right ? LastRight : float.NegativeInfinity;
            return now - last <= seconds;
        }
    }
}
