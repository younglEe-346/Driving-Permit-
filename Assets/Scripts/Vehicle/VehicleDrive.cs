using UnityEngine;

/// <summary>
/// What every drivable vehicle's controller tells the rest of the game (engine sound, brake lamps,
/// debug HUD), whether it has four wheels (CarController: car, truck) or two (BikeController).
/// </summary>
public abstract class VehicleDrive : MonoBehaviour
{
    /// <summary>The driver is pressing the brake while moving.</summary>
    public abstract bool IsBraking { get; }
    /// <summary>Driving backwards (or rolling backwards off the throttle).</summary>
    public abstract bool IsReversing { get; }
    /// <summary>Throttle actually sent to the engine, 0..1.</summary>
    public abstract float EngineLoad { get; }
    /// <summary>How hard the foot brake is braking, 0..1 (0 when not braking, also while reversing): brake sounds.</summary>
    public abstract float BrakeEffort { get; }
    /// <summary>Handbrake / parking brake (bike: rear brake lever) held.</summary>
    public abstract bool Handbrake { get; }
    public abstract bool AbsActive { get; }
    public abstract int AbsPulses { get; }
    /// <summary>Steering lock allowed at the current speed, degrees.</summary>
    public abstract float SteerLimit { get; }
    /// <summary>Current steering angle of the front wheel(s), degrees, positive = right.</summary>
    public abstract float SteerAngle { get; }
    /// <summary>How far the vehicle (model) leans into a turn, degrees, positive = right. Only a motorcycle leans.</summary>
    public virtual float LeanDegrees => 0f;
}
