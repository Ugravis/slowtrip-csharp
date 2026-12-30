using System.Numerics;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>What switches a beacon on by itself. The driver may flip it at any time, until the next change.</summary>
public enum BeaconTrigger
{
    /// <summary>On from the start.</summary>
    Always,

    /// <summary>With the work mode of a <see cref="TurretMode.Work"/> turret.</summary>
    WorkMode,

    /// <summary>While it is an exceptional convoy: heavier than <see cref="RoadLimits"/> allow.</summary>
    ExceptionalConvoy,
}

/// <summary>Amber rotating beacon, on the bodywork: it turns with it. Glows only (no light cast, for performance), while the engine runs.</summary>
public sealed record BeaconDefinition
{
    /// <summary>Lateral distance from the centreline, positive to the right.</summary>
    public float Offset { get; init; }

    /// <summary>Height above the ground of what it stands on.</summary>
    public required float Height { get; init; }

    /// <summary>Distance ahead of the origin (negative behind).</summary>
    public required float Forward { get; init; }

    /// <summary>Two of them: the other one mirrored.</summary>
    public bool Paired { get; init; }

    public int Count => Paired ? 2 : 1;

    public BeaconTrigger Trigger { get; init; }

    /// <summary>Foot of a beacon in vehicle space (X right, Y up, -Z forward). <paramref name="index"/>: 1 for the mirrored one.</summary>
    public Vector3 Position(int index) => new(index == 0 ? Offset : -Offset, Height, -Forward);
}
