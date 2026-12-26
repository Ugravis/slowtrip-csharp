using System.Numerics;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>
/// The inside of a body people walk in: a room, its doors, windows and what furnishes it. To the physics the body stays
/// solid; only people on foot find it hollow. Heights above the ground, distances ahead of the origin, like the rest of the vehicle.
/// </summary>
public sealed record InteriorDefinition
{
    /// <summary>What lies between the floor one walks on and the frame that carries it.</summary>
    public const float FloorThickness = 0.02f;

    /// <summary>Height of what one walks on.</summary>
    public required float Floor { get; init; }

    public required float Ceiling { get; init; }

    /// <summary>Forward end of the room: the bulkhead over the pedals, or the front wall of a trailer.</summary>
    public required float Front { get; init; }

    public required float Rear { get; init; }

    /// <summary>From the centreline to the inside of the side walls.</summary>
    public required float HalfWidth { get; init; }

    /// <summary>Where someone who leaves the wheel for the room stands.</summary>
    public required FloorPointDefinition Standing { get; init; }

    /// <summary>The room goes on in the <see cref="ChassisDefinition.Neck"/> of a trailer, higher up; null without one.</summary>
    public AlcoveDefinition? Alcove { get; init; }

    public DoorDefinition[] Doors { get; set; } = [];

    /// <summary>In the side walls. Those of the doors are theirs.</summary>
    public WindowDefinition[] Windows { get; set; } = [];

    public FurnitureDefinition[] Furniture { get; set; } = [];

    /// <summary>A point of vehicle space, in the room, is over the floor of the <see cref="Alcove"/>: no height to stand up.</summary>
    public bool IsInAlcove(Vector3 point) => Alcove != null && -point.Z > Front;

    /// <summary>A bed up in the <see cref="Alcove"/>: one climbs into it from the room.</summary>
    public bool IsRaisedBed(FurnitureDefinition piece) => piece.Kind == FurnitureKind.Bed && IsInAlcove(piece.Center);

    /// <summary>A point of vehicle space is in the room.</summary>
    public bool Contains(Vector3 point)
    {
        const float Slack = 0.1f; // Feet a little into the floor, or on its edge.
        var forward = -point.Z;
        var (floor, front) = Alcove is { } alcove && forward > Front ? (alcove.Floor, alcove.Front) : (Floor, Front);
        return MathF.Abs(point.X) <= HalfWidth && forward <= front && forward >= Rear && point.Y >= floor - Slack && point.Y <= Ceiling;
    }
}

/// <summary>The raised front of a room, open to it over its whole width, under the same ceiling: from <see cref="InteriorDefinition.Front"/> on.</summary>
public sealed record AlcoveDefinition
{
    public required float Floor { get; init; }

    public required float Front { get; init; }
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

    /// <summary>One leaf in a side wall, hinged at the front end of its opening: outwards. The wind of the drive shuts it.</summary>
    HingedSide,

    /// <summary>One leaf inside the room, hinged at the rear end of its opening, or the front one (<see cref="DoorDefinition.HingedAhead"/>): a quarter turn towards the middle of the room.</summary>
    Hinged,
}

public sealed record DoorDefinition
{
    public required DoorKind Kind { get; init; }

    /// <summary>Wall it is in. Not for a <see cref="DoorKind.Hinged"/> one, which stands at <see cref="Offset"/>.</summary>
    public VehicleSide Side { get; init; }

    /// <summary>Hinged only: where it stands across the room, positive to the right.</summary>
    public float Offset { get; init; }

    /// <summary>Hinged only: its hinges are at the front end of its opening.</summary>
    public bool HingedAhead { get; init; }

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

    /// <summary>Its leaves hang free on their hinges outside: jolts shake them, and what comes against them folds them back.</summary>
    public bool Swings => Kind is DoorKind.HingedPair or DoorKind.HingedSide;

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
    /// a <see cref="Partition"/> closes what the door does not. What stands inside it goes with it: a longer one is a bathroom.
    /// </summary>
    Shower,
    Partition,

    /// <summary>On the ceiling.</summary>
    Lamp,

    Toilet,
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

    /// <summary>End where the head of a bed is, side where the back of a bench or the tank of a toilet is.</summary>
    public VehicleSide Back { get; set; } = VehicleSide.Rear;

    /// <summary>Benches only: height of the seat; 0 for a share of its height.</summary>
    public float Seat { get; init; }

    /// <summary>Benches only: the back goes on round both ends, to meet those of the benches beside it.</summary>
    public bool Wraps { get; init; }

    /// <summary>Showers only: distance of the head ahead of the origin, the tray as far around it as the nearest end; null for the middle.</summary>
    public float? HeadForward { get; init; }

    /// <summary>Sinks and hobs only: set in the worktop of a counter, which goes on under it.</summary>
    public bool Inset { get; init; }

    /// <summary>Can be turned on and off.</summary>
    public bool IsSwitched => Kind is FurnitureKind.Sink or FurnitureKind.Hob or FurnitureKind.Shower or FurnitureKind.Lamp;

    public Vector3 Center => new(Offset, (Bottom + Top) * 0.5f, -Forward);

    public Vector3 HalfExtents => new(Width * 0.5f, (Top - Bottom) * 0.5f, Length * 0.5f);
}
