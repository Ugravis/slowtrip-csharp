using System.Numerics;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>How the engine and its gearbox are mounted, hence what takes the drive to the axles.</summary>
public enum EngineLayout
{
    /// <summary>Along the vehicle, ahead: the gearbox behind it, then propshafts, from a transfer case when axles ahead are driven too.</summary>
    Longitudinal,

    /// <summary>Across, at a driven axle: the gearbox at its left end, half-shafts straight from it.</summary>
    Transverse,

    /// <summary>Along, just ahead of the driven rear axle: the gearbox behind that axle, a clutch shaft to it under the differential.</summary>
    Mid,

    /// <summary>Along, at the rear: the gearbox ahead of it, then a transfer case that sends the drive both ways.</summary>
    Rear,
}

/// <summary>
/// Engine and what stands around it: looks only, nothing here collides or changes how the vehicle drives. The
/// gearbox, transfer case and shafts follow from it (<see cref="Display.DrivetrainLayout"/>).
/// </summary>
public sealed record EngineDefinition
{
    private static readonly PartBoxDefinition NoPart = new() { Height = 0f, Forward = 0f, Length = 0f, Width = 0f, Thickness = 0f };

    /// <summary>That of a trailer.</summary>
    public static readonly EngineDefinition None = new()
    {
        Block = NoPart,
        Bay = NoPart,
        Radiator = NoPart,
        Battery = NoPart,
        Exhaust = new() { Radius = 0f, Path = [], MufflerLength = 0f, MufflerRadius = 0f },
    };

    public EngineLayout Layout { get; init; }

    /// <summary>The engine with its sump and manifolds. <see cref="PartBoxDefinition.Length"/> goes along the vehicle, whatever the layout.</summary>
    public required PartBoxDefinition Block { get; init; }

    /// <summary>Engine compartment, around the block.</summary>
    public required PartBoxDefinition Bay { get; init; }

    /// <summary>A fan stands behind it, ahead of it for an engine at the <see cref="EngineLayout.Rear"/>.</summary>
    public required PartBoxDefinition Radiator { get; init; }

    public required PartBoxDefinition Battery { get; init; }

    public required ExhaustDefinition Exhaust { get; init; }

    /// <summary>How far below the crankshaft the transfer case's outputs are; unused without one.</summary>
    public float TransferDrop { get; init; }
}

/// <summary>A box-shaped part, at ride height.</summary>
public sealed record PartBoxDefinition
{
    /// <summary>Distance of the centre from the centreline, positive on the right.</summary>
    public float Offset { get; init; }

    /// <summary>Height of the centre above the ground.</summary>
    public required float Height { get; init; }

    /// <summary>Distance of the centre ahead of the origin (negative behind).</summary>
    public required float Forward { get; init; }

    /// <summary>Size along the vehicle.</summary>
    public required float Length { get; init; }

    /// <summary>Size across the vehicle.</summary>
    public required float Width { get; init; }

    /// <summary>Size upwards.</summary>
    public required float Thickness { get; init; }

    /// <summary>Centre in vehicle space (X right, Y up, -Z forward).</summary>
    public Vector3 Position => new(Offset, Height, -Forward);

    /// <summary>Half sizes in vehicle space.</summary>
    public Vector3 HalfExtents => new Vector3(Width, Thickness, Length) * 0.5f;
}

/// <summary>Exhaust pipe, from the engine to its open end, with one muffler.</summary>
public sealed record ExhaustDefinition
{
    public required float Radius { get; init; }

    /// <summary>At least two points, the engine's first.</summary>
    public required PathPointDefinition[] Path { get; init; }

    /// <summary>The muffler is in the middle of the pipe between this point of the path and the next.</summary>
    public int MufflerAfter { get; init; }

    public required float MufflerLength { get; init; }

    public required float MufflerRadius { get; init; }

    /// <summary>How dark and thick its smoke is, 0 (petrol: a light haze) to 1 (big diesel).</summary>
    public float Soot { get; init; }

    /// <summary>A second one, mirrored on the other side.</summary>
    public bool Mirrored { get; init; }
}

/// <summary>A point of a pipe's axis, at ride height.</summary>
public sealed record PathPointDefinition
{
    /// <summary>Distance from the centreline, positive on the right.</summary>
    public required float Offset { get; init; }

    public required float Height { get; init; }

    /// <summary>Distance ahead of the origin (negative behind).</summary>
    public required float Forward { get; init; }

    /// <summary>In vehicle space (X right, Y up, -Z forward).</summary>
    public Vector3 Position => new(Offset, Height, -Forward);
}
