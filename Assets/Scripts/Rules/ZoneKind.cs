namespace DrivingPermit.Rules
{
    /// <summary>Kind of area where the indicator rule watches the driver.</summary>
    public enum ZoneKind
    {
        /// <summary>Crossroad or T-junction: indicate before turning left or right.</summary>
        Junction,
        /// <summary>Roundabout: right indicator on when leaving.</summary>
        Roundabout
    }
}
