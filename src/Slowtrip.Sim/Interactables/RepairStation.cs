using System.Numerics;
using Slowtrip.Sim.Courses;

namespace Slowtrip.Sim.Interactables;

/// <summary>
/// Shape of a <see cref="InteractableKind.RepairStation"/>, in its own space: an open-air bay along X, in front (-Z) of a
/// crate with a toolbox, at the origin. More crates and a container of spare parts stand behind. No walls, no roof.
/// </summary>
public static class RepairStation
{
    /// <summary>From the toolbox to a vehicle's body: anywhere in the bay.</summary>
    public const float Reach = 6f;

    /// <summary>The bay, along and across X.</summary>
    public const float BayHalfLength = 7f;

    public const float BayNear = 1.4f;
    public const float BayFar = 6.4f;

    /// <summary>In <see cref="Boxes"/>: the crate with the toolbox, the container, then the other crates.</summary>
    public const int Workbench = 0;

    public const int Container = 1;

    public const int FirstCrate = 2;

    private static readonly LocalBox[] Shapes =
    [
        new(new Vector3(0f, 0.42f, 0f), new Vector3(0.6f, 0.42f, 0.4f)),
        new(new Vector3(0f, 1.3f, 3f), new Vector3(3.03f, 1.3f, 1.22f)), // A 20-foot one.
        new(new Vector3(-2.1f, 0.45f, 0.9f), new Vector3(0.45f)),
        new(new Vector3(-3.1f, 0.4f, 1f), new Vector3(0.4f)),
        new(new Vector3(-2.2f, 1.2f, 0.95f), new Vector3(0.3f)),
        new(new Vector3(2.2f, 0.35f, 0.9f), new Vector3(0.7f, 0.35f, 0.4f)),
    ];

    /// <summary>Everything that stands there, for collisions and drawing.</summary>
    public static ReadOnlySpan<LocalBox> Boxes => Shapes;

    public static Interactable Create(Vector3 ground, Vector2 heading) => new(InteractableKind.RepairStation, ground, heading, Reach);

    /// <summary>Outline of the bay. <paramref name="grid"/>: on ground showing the 1 m grid. Allocates.</summary>
    public static CourseMesh BuildPaint(in Interactable station, bool grid)
    {
        var f = station.Along();
        var paint = new GroundPaint(f.Ground);
        paint.Mesh.Grid = grid;
        paint.Outline(f, BayNear, BayFar, -BayHalfLength, BayHalfLength, GroundPaint.White);
        return paint.Mesh;
    }

    /// <summary>Place and style of its name on the ground, at the bay's entry, read by a driver coming in. Its words are the caller's.</summary>
    public static CourseLabel Label(in Interactable station)
    {
        var f = station.Along();
        return new CourseLabel(f.Point((BayNear + BayFar) * 0.5f, -BayHalfLength - 1.2f, GroundPaint.LineLift), -f.Direction(1f, 0f, 0f), f.Direction(0f, 1f, 0f),
            GroundPaint.NameHeight, BayFar - BayNear, GroundPaint.White, null, null);
    }

    /// <summary>What vehicles bump into. Allocates.</summary>
    public static CourseMesh BuildSolid(in Interactable station)
    {
        var mesh = new CourseMesh();
        var axes = Matrix4x4.CreateFromQuaternion(station.Rotation);
        foreach (var box in Shapes)
        {
            mesh.AddBox(station.ToWorld(box.Center), axes, box.HalfExtents, Vector3.One);
        }

        return mesh;
    }
}
