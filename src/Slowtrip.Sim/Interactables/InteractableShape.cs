using System.Numerics;
using Slowtrip.Sim.Courses;

namespace Slowtrip.Sim.Interactables;

/// <summary>A box in the space of an <see cref="Interactable"/>.</summary>
public readonly record struct LocalBox(Vector3 Center, Vector3 HalfExtents);

/// <summary>Shape of any <see cref="Interactable"/>, whatever its kind.</summary>
public static class InteractableShape
{
    /// <summary>Boxes that block people on foot; the first one is what the player uses.</summary>
    public static ReadOnlySpan<LocalBox> Boxes(InteractableKind kind) => kind switch
    {
        InteractableKind.FuelPump => FuelStation.Boxes,
        InteractableKind.RepairStation => RepairStation.Boxes,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Its markings on the ground. Allocates.</summary>
    public static CourseMesh BuildPaint(in Interactable station, bool grid) => station.Kind switch
    {
        InteractableKind.FuelPump => FuelStation.BuildPaint(station, grid),
        InteractableKind.RepairStation => RepairStation.BuildPaint(station, grid),
        _ => throw new ArgumentOutOfRangeException(nameof(station)),
    };

    /// <summary>What vehicles bump into. Allocates.</summary>
    public static CourseMesh BuildSolid(in Interactable station) => station.Kind switch
    {
        InteractableKind.FuelPump => FuelStation.BuildSolid(station),
        InteractableKind.RepairStation => RepairStation.BuildSolid(station),
        _ => throw new ArgumentOutOfRangeException(nameof(station)),
    };
}
