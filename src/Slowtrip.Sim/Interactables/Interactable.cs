using System.Numerics;
using Slowtrip.Sim.Courses;

namespace Slowtrip.Sim.Interactables;

/// <summary>What the player can use on a map.</summary>
public enum InteractableKind
{
    /// <summary>Fills the tank of a vehicle in range while used: see <see cref="FuelStation"/>.</summary>
    FuelPump,

    /// <summary>Repairs a vehicle in range at once: see <see cref="RepairStation"/>.</summary>
    RepairStation,

    /// <summary>Goods to load into a vehicle: see <see cref="SupplyDepot"/>.</summary>
    SupplyDepot,

    /// <summary>Where to deliver them: see <see cref="BaseCamp"/>.</summary>
    BaseCamp,
}

/// <summary>Something fixed on a map the player uses from nearby, at the wheel.</summary>
/// <param name="Position">Its foot, on the ground, in world space.</param>
/// <param name="Heading">Unit XZ direction it faces: where it is used from.</param>
/// <param name="Range">A vehicle can use it this near, in meters.</param>
public readonly record struct Interactable(InteractableKind Kind, Vector3 Position, Vector2 Heading, float Range)
{
    /// <summary>From its own space (X right, Y up, -Z where it faces, origin at its foot) to the world's.</summary>
    public Quaternion Rotation => Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-Heading.X, -Heading.Y));

    /// <summary>World position of a point of its own space.</summary>
    public Vector3 ToWorld(Vector3 local) => Position + Vector3.Transform(local, Rotation);

    /// <summary>Ground frame along its lanes as they are driven: origin at its foot, the side it faces on the left.</summary>
    internal CourseFrame Along() => new(new Vector2(Position.X, Position.Z), new Vector2(-Heading.Y, Heading.X), Position.Y);
}
