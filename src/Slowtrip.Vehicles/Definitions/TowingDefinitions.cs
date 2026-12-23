using System.Numerics;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>Side of a vehicle something is fitted on.</summary>
public enum VehicleSide
{
    Front,
    Rear,
    Left,
    Right,
}

/// <summary>Directions of <see cref="VehicleSide"/>s in vehicle space (X right, Y up, -Z forward).</summary>
public static class VehicleSides
{
    /// <summary>Unit vector out of the vehicle on that side.</summary>
    public static Vector3 Outward(this VehicleSide side) => side switch
    {
        VehicleSide.Front => -Vector3.UnitZ,
        VehicleSide.Rear => Vector3.UnitZ,
        VehicleSide.Left => -Vector3.UnitX,
        _ => Vector3.UnitX,
    };

    /// <summary>Turns a part modelled facing forward (-Z) to face out of that side.</summary>
    public static Matrix4x4 Facing(this VehicleSide side) => side switch
    {
        VehicleSide.Front => Matrix4x4.Identity,
        VehicleSide.Rear => Matrix4x4.CreateRotationY(MathF.PI),
        VehicleSide.Left => Matrix4x4.CreateRotationY(MathF.PI * 0.5f),
        _ => Matrix4x4.CreateRotationY(-MathF.PI * 0.5f),
    };
}

/// <summary>Make of a tow point, one size each whatever the vehicle.</summary>
public enum TowPointKind
{
    /// <summary>A ring on a block.</summary>
    Basic,

    /// <summary>A thin towing eye, for road cars.</summary>
    Light,
}

/// <summary>A cable winch: its drum lies across the face of a bumper, half out of it. One size for every vehicle.</summary>
public sealed record WinchDefinition
{
    /// <summary><see cref="VehicleSide.Front"/> or <see cref="VehicleSide.Rear"/>.</summary>
    public required VehicleSide Side { get; init; }

    /// <summary>Radius of the drum, m.</summary>
    public const float DrumRadius = 0.1f;

    /// <summary>Half the width of the drum, m.</summary>
    public const float DrumHalfWidth = 0.26f;

    /// <summary>Height of the drum above the ground.</summary>
    public required float Height { get; init; }

    /// <summary>Distance of the bumper's face ahead of the origin (negative behind).</summary>
    public required float Forward { get; init; }

    /// <summary>Strongest pull of the motor, N: it stalls there.</summary>
    public required float Pull { get; init; }

    /// <summary>Cable on the drum, m.</summary>
    public required float CableLength { get; init; }

    /// <summary>Cable speed with a light load, m/s; it falls as the load grows. Slack comes in and out faster.</summary>
    public float ReelSpeed { get; set; } = 0.7f;

    /// <summary>Where the cable comes out, in vehicle space.</summary>
    public Vector3 Position => new(0f, Height, -Forward);
}

/// <summary>A point of the body made to be pulled on. It stands on one of the body's faces, clear of its edges.</summary>
public sealed record TowPointDefinition
{
    public required VehicleSide Side { get; init; }

    public TowPointKind Kind { get; init; }

    /// <summary>Distance to the right of the centreline (negative on the left).</summary>
    public float Offset { get; init; }

    /// <summary>Height above the ground.</summary>
    public required float Height { get; init; }

    /// <summary>Distance ahead of the origin (negative behind).</summary>
    public required float Forward { get; init; }

    /// <summary>Half the room it takes on the body, up and across, m.</summary>
    public float HalfSize => Kind == TowPointKind.Light ? 0.045f : 0.06f;

    /// <summary>Distance from the body to the middle of its ring, m.</summary>
    public float Reach => Kind == TowPointKind.Light ? 0.062f : 0.075f;

    /// <summary>On the body, in vehicle space.</summary>
    public Vector3 Position => new(Offset, Height, -Forward);

    /// <summary>Where a cable hooks: the middle of the ring, in vehicle space.</summary>
    public Vector3 Hook => Position + (Side.Outward() * Reach);
}
