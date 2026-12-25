using System.Numerics;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>
/// The inside of a body people walk in: a room, its doors, windows and what furnishes it. To the physics the body stays
/// solid; only people on foot find it hollow. Heights above the ground, distances ahead of the origin, like the rest of the vehicle.
/// </summary>
public sealed record InteriorDefinition
{
    /// <summary>Height of what one walks on.</summary>
    public required float Floor { get; init; }

    public required float Ceiling { get; init; }

    /// <summary>Forward end of the room: the bulkhead over the pedals.</summary>
    public required float Front { get; init; }

    public required float Rear { get; init; }

    /// <summary>From the centreline to the inside of the side walls.</summary>
    public required float HalfWidth { get; init; }

    /// <summary>Where someone who leaves the wheel for the room stands.</summary>
    public required FloorPointDefinition Standing { get; init; }

    public DoorDefinition[] Doors { get; set; } = [];

    /// <summary>In the side walls. Those of the doors are theirs.</summary>
    public WindowDefinition[] Windows { get; set; } = [];

    public FurnitureDefinition[] Furniture { get; set; } = [];

    /// <summary>A point of vehicle space is in the room.</summary>
    public bool Contains(Vector3 point)
    {
        const float Slack = 0.1f; // Feet a little into the floor, or on its edge.
        return MathF.Abs(point.X) <= HalfWidth && -point.Z <= Front && -point.Z >= Rear && point.Y >= Floor - Slack && point.Y <= Ceiling;
    }
}

/// <summary>A place on the floor of an <see cref="InteriorDefinition"/>.</summary>
public sealed record FloorPointDefinition
{
    /// <summary>Positive to the right.</summary>
    public float Offset { get; init; }

    public required float Forward { get; init; }
}

public enum DoorKind
{
    /// <summary>One leaf in a side wall: steps out, then slides to the rear along the body.</summary>
    Sliding,

    /// <summary>Two leaves in the rear wall, each hinged on its side.</summary>
    HingedPair,

    /// <summary>One leaf inside the room, hinged at the rear end of its opening: a quarter turn towards the middle of the room.</summary>
    Hinged,
}

public sealed record DoorDefinition
{
    public required DoorKind Kind { get; init; }

    /// <summary>Wall it is in. Not for a <see cref="DoorKind.Hinged"/> one, which stands at <see cref="Offset"/>.</summary>
    public VehicleSide Side { get; init; }

    /// <summary>Hinged only: where it stands across the room, positive to the right.</summary>
    public float Offset { get; init; }

    /// <summary>Middle of the opening of a door along the vehicle.</summary>
    public float Forward { get; init; }

    public required float Width { get; init; }

    /// <summary>Height of the top of the opening, which goes down to the floor.</summary>
    public required float Top { get; init; }

    /// <summary>People walk up from the ground into it, no step to climb: over a slope that nobody sees, there while it is open.</summary>
    public bool WalkUp { get; init; }

    /// <summary>Its glass, in each leaf; null for none.</summary>
    public PaneDefinition? Window { get; init; }

    /// <summary>In the body's walls, not inside.</summary>
    public bool IsExterior => Kind != DoorKind.Hinged;

    public int LeafCount => Kind == DoorKind.HingedPair ? 2 : 1;
}

/// <summary>Glass of a door, a margin from the sides of its leaf.</summary>
public sealed record PaneDefinition
{
    public required float Bottom { get; init; }

    public required float Top { get; init; }

    public float Margin { get; set; } = 0.1f;
}

public sealed record WindowDefinition
{
    /// <summary>Left or right.</summary>
    public required VehicleSide Side { get; init; }

    public required float Forward { get; init; }

    public required float Width { get; init; }

    public required float Bottom { get; init; }

    public required float Top { get; init; }
}

public enum FurnitureKind
{
    Bed,
    Counter,
    Sink,
    Hob,
    Table,
    Bench,
    Cabinet,

    /// <summary>
    /// Its two ends and a tray; its door is the <see cref="DoorKind.Hinged"/> one of the <see cref="InteriorDefinition.Doors"/>, and
    /// a <see cref="Partition"/> closes what the door does not.
    /// </summary>
    Shower,
    Partition,

    /// <summary>On the ceiling.</summary>
    Lamp,
}

/// <summary>A piece of furniture: a box that people walk round.</summary>
public sealed record FurnitureDefinition
{
    public required FurnitureKind Kind { get; init; }

    /// <summary>Middle, across the vehicle, positive to the right.</summary>
    public float Offset { get; init; }

    public required float Forward { get; init; }

    public required float Length { get; init; }

    public required float Width { get; init; }

    public required float Bottom { get; init; }

    public required float Top { get; init; }

    /// <summary>Can be turned on and off.</summary>
    public bool IsSwitched => Kind is FurnitureKind.Sink or FurnitureKind.Hob or FurnitureKind.Shower or FurnitureKind.Lamp;

    public Vector3 Center => new(Offset, (Bottom + Top) * 0.5f, -Forward);

    public Vector3 HalfExtents => new(Width * 0.5f, (Top - Bottom) * 0.5f, Length * 0.5f);
}
