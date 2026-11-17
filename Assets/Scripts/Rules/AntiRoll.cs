namespace DrivingPermit.Rules
{
    /// <summary>
    /// Anti-roll bar maths. Suspension travel is 0 (fully compressed) .. 1 (fully extended).
    /// In a corner the outer wheel compresses and the inner one extends; the bar pushes the outer
    /// side up and pulls the inner side down by the same amount, so the body leans less and the
    /// inner wheel stays on the road.
    /// </summary>
    public static class AntiRoll
    {
        /// <returns>Force (N) along each wheel's up axis: positive pushes the body up at that wheel.</returns>
        public static (float left, float right) Forces(float travelLeft, float travelRight, float stiffness)
        {
            float f = (travelLeft - travelRight) * stiffness;
            return (-f, f);
        }
    }
}
