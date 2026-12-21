namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// Driver inputs for one simulation step. The automatic gearbox decides what pedal an axis is:
/// <see cref="Drive"/> &gt; 0 means "go forward" (throttle in drive, brake while rolling back).
/// </summary>
public struct VehicleControls
{
    /// <summary>-1 (backwards) to 1 (forwards).</summary>
    public float Drive;

    /// <summary>-1 (full left) to 1 (full right).</summary>
    public float Steer;

    public static VehicleControls None => default;
}
