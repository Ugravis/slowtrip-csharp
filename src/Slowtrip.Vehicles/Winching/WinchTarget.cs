using System.Numerics;
using Slowtrip.Sim.Anchors;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Winching;

/// <summary>What a cable is hooked to: nothing (default), a fixed anchor, or a tow point of a vehicle.</summary>
public readonly record struct WinchTarget
{
    private readonly Vector3 _position; // World space for an anchor, vehicle space for a tow point.

    private WinchTarget(Vehicle? vehicle, int towPoint, AnchorKind anchor, Vector3 position, float radius)
    {
        Exists = true;
        Vehicle = vehicle;
        TowPoint = towPoint;
        Anchor = anchor;
        _position = position;
        Radius = radius;
    }

    public bool Exists { get; }

    /// <summary>Null for a fixed anchor.</summary>
    public Vehicle? Vehicle { get; }

    /// <summary>Index into <see cref="VehicleDefinition.TowPoints"/> of <see cref="Vehicle"/>.</summary>
    public int TowPoint { get; }

    /// <summary>Kind of a fixed anchor.</summary>
    public AnchorKind Anchor { get; }

    /// <summary>Of the prop a fixed anchor is in the middle of, m; 0 for a tow point.</summary>
    public float Radius { get; }

    /// <summary>Distance around it where only what the cable is tied to can be met, m.</summary>
    public float Clearance => Vehicle != null ? 0.15f : (Radius * 1.3f) + 0.1f;

    public VehicleSide Side => Vehicle!.Definition.TowPoints[TowPoint].Side;

    public static WinchTarget Fixed(in AnchorPoint anchor) => new(null, -1, anchor.Kind, anchor.Position, anchor.Radius);

    public static WinchTarget On(Vehicle vehicle, int towPoint) => new(vehicle, towPoint, default, vehicle.Definition.TowPoints[towPoint].Hook, 0f);

    /// <summary>World position now, as the physics has it.</summary>
    public Vector3 Position() => Vehicle?.BodyAt(Side) is { } body ? body.Position + Vector3.Transform(_position, body.Rotation) : _position;

    /// <summary>World position between the last two steps, as drawn.</summary>
    public Vector3 Position(float alpha) => Vehicle is { } v ? v.InterpolatePoint(_position, Side, alpha) : _position;
}
