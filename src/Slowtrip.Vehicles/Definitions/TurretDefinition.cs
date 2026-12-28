using System.Numerics;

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

    /// <summary><see cref="TurretMode.View"/>: locked until the driver frees it.</summary>
    public bool LockedAtFirst { get; init; }

    /// <summary>The axis, distance ahead of the origin.</summary>
    public float Forward { get; init; }

    /// <summary>Fastest it turns, degrees per second.</summary>
    public float Rate { get; set; } = 60f;

    /// <summary>How fast it gets there, and stops, degrees per second squared.</summary>
    public float Acceleration { get; set; } = 90f;

    /// <summary>Furthest it turns either way, degrees; 180 for all the way round.</summary>
    public float MaxAngle { get; set; } = 180f;

    /// <summary>What keeps a body it carries level; null for one that leans with the vehicle.</summary>
    public LevelingDefinition? Leveling { get; init; }

    /// <summary>
    /// The body, the cab, the engine and the driver turn with it: all but the undercarriage. On tracks, or on the
    /// <see cref="ChassisDefinition.Undercarriage"/> of a vehicle in two frames: only the cab and the driver then.
    /// </summary>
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

/// <summary>
/// What keeps a cab close to level as the vehicle leans, and takes the shocks: a plate on three feet, one fixed that it pivots on, two rams. The ring the cab turns on
/// is on top of the plate, level already. How it moves is in <see cref="Simulation.CabLeveling"/>.
/// </summary>
public sealed record LevelingDefinition
{
    /// <summary>Most it makes up for uphill and downhill, degrees.</summary>
    public required float MaxPitch { get; init; }

    /// <summary>The same on a bank.</summary>
    public required float MaxRoll { get; init; }

    /// <summary>Fastest it goes, degrees per second.</summary>
    public float Rate { get; set; } = 12f;

    /// <summary>The fixed foot, on the middle of the width, distance ahead of the origin.</summary>
    public required float PivotForward { get; init; }

    /// <summary>The two rams, distance ahead of the origin...</summary>
    public required float RamForward { get; init; }

    /// <summary>...and from the centreline.</summary>
    public required float RamOffset { get; init; }

    /// <summary>Height of the frame they stand on.</summary>
    public required float Base { get; init; }

    /// <summary>Height the ring starts at, level: it fills what is left up to the cab.</summary>
    public required float Plate { get; init; }

    /// <summary>Thickness of the plate, m.</summary>
    public const float PlateThickness = 0.05f;

    /// <summary>What it tilts about, in vehicle space: the ball on the fixed foot, right under the plate.</summary>
    public Vector3 Pivot => new(0f, Plate - PlateThickness, -PivotForward);

    /// <summary>One of the two rams, 0 left, 1 right, in vehicle space: its foot on the frame and its top under the plate, level.</summary>
    public (Vector3 Foot, Vector3 Top) Ram(int side)
    {
        var foot = new Vector3(side == 0 ? -RamOffset : RamOffset, Base, -RamForward);
        return (foot, foot with { Y = Pivot.Y });
    }

    /// <summary>Radius of the barrel of a ram, m.</summary>
    public const float RamRadius = 0.05f;
}
