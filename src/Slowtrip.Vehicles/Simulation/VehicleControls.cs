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

    /// <summary>On a two-wheeler: -1 lifts the rear wheel, 1 the front one; in a jump, turns it forwards or back.</summary>
    public float Lift;

    /// <summary>On a bicycle: pressed, hops.</summary>
    public bool Jump;

    /// <summary>Held: the rider of a bicycle stands on the pedals.</summary>
    public bool Sprint;

    /// <summary>Held: all the engine can give, on a vehicle with a <see cref="Definitions.BoostDefinition"/>.</summary>
    public bool Boost;

    /// <summary>The ignition key is held: the starter does not let go of an engine that cannot run. <see cref="Vehicle.ToggleIgnition"/> starts it.</summary>
    public bool Ignition;

    /// <summary>The driver looks somewhere: a turret that follows them turns to <see cref="Aim"/>.</summary>
    public bool Aims;

    /// <summary>Heading they look to, radians, clockwise from -Z seen from above.</summary>
    public float Aim;

    /// <summary>-1 (left) to 1 (right): turns a turret in work mode.</summary>
    public float Swing;

    /// <summary>1 raises a tipping bed, -1 lowers it, 0 holds it where it is.</summary>
    public float Tip;

    public static VehicleControls None => default;
}
