namespace Slowtrip.Vehicles.Definitions;

/// <summary>What a turret turns after.</summary>
public enum TurretMode
{
    /// <summary>Where the driver looks, with the lag of its own weight, unless they lock it.</summary>
    View,

    /// <summary>Two keys, once the driver has gone to work mode.</summary>
    Work,
}

/// <summary>
/// Something that turns about an upright axis on the middle of a vehicle's width: a few boxes on its roof, or its whole body on the undercarriage. Any
/// vehicle may have one; how it moves is in <see cref="Simulation.Turret"/>.
/// </summary>
public sealed record TurretDefinition
{
    public required TurretMode Mode { get; init; }

    /// <summary>The axis, distance ahead of the origin.</summary>
    public float Forward { get; init; }

    /// <summary>Fastest it turns, degrees per second.</summary>
    public float Rate { get; set; } = 60f;

    /// <summary>How fast it gets there, and stops, degrees per second squared.</summary>
    public float Acceleration { get; set; } = 90f;

    /// <summary>The body, the cab, the engine and the driver turn with it: all but the undercarriage. On tracks only.</summary>
    public bool CarriesBody { get; init; }

    /// <summary>What it is made of, when not of the body, as it points straight ahead: <see cref="BodyBoxDefinition.Forward"/> is from the axis.</summary>
    public BodyBoxDefinition[] Boxes { get; set; } = [];

    /// <summary>Looks only: height of the ring its boxes turn on, under them, m.</summary>
    public const float RingHeight = 0.08f;

    /// <summary>A box for its barrel, placed as they are, looks only: it runs into nothing. Null for none.</summary>
    public BodyBoxDefinition? Barrel { get; init; }

    /// <summary>Highest point of its boxes.</summary>
    public float Top
    {
        get
        {
            var top = 0f;
            foreach (var box in Boxes)
            {
                top = MathF.Max(top, box.Top);
            }

            return top;
        }
    }
}
