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

    /// <summary>Held: the tail slides out on the side the driver steers from (see <see cref="Definitions.HandlingDefinition.DriftAngle"/>).</summary>
    public bool Drift;

    /// <summary>The ignition key is held: the starter does not let go of an engine that cannot run. <see cref="Vehicle.ToggleIgnition"/> starts it.</summary>
    public bool Ignition;

    public static VehicleControls None => default;
}
