namespace Slowtrip.Vehicles.Definitions;

/// <summary>
/// Steel tracks the driver may lay over the two wheels of each side of its <see cref="SuspensionKind.WheelBogie"/> axles, and take off: the tires stay on and carry
/// the vehicle through them. They grip soft ground, roll hard, weigh, and do not go fast. How is in <see cref="Simulation.BogieTracks"/>.
/// </summary>
public sealed record BogieTracksDefinition
{
    /// <summary>Of a pair, one each side of a bogie, kg.</summary>
    public required float PairMass { get; init; }

    public required float Width { get; init; }

    /// <summary>From the tires to the ground.</summary>
    public required float Thickness { get; init; }

    /// <summary>Looks only: from a plate to the next.</summary>
    public float LinkPitch { get; set; } = 0.16f;

    /// <summary>Seconds they take to grow round the wheels once the vehicle is up, or to go.</summary>
    public float FitTime { get; set; } = 3f;

    /// <summary>Fastest the transmission goes with them on, m/s: faster, they would shake themselves loose.</summary>
    public required float MaxSpeed { get; init; }

    /// <summary>Added to the rolling resistance of the tires on hard ground: the plates bend round the wheels at each turn. Soft ground, which they float on, gives part of it back.</summary>
    public float Rolling { get; set; } = 0.05f;

    /// <summary>Friction, times that of the bare tires: on asphalt, where steel slides...</summary>
    public float HardGrip { get; set; } = 0.8f;

    /// <summary>...on earth, which the cleats bite...</summary>
    public float SoilGrip { get; set; } = 1.35f;

    /// <summary>...on rock...</summary>
    public float RockGrip { get; set; } = 0.95f;

    /// <summary>...and on sand and snow.</summary>
    public float SandGrip { get; set; } = 1.5f;
}
