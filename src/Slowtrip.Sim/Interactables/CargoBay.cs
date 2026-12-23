using System.Numerics;
using Slowtrip.Sim.Courses;

namespace Slowtrip.Sim.Interactables;

/// <summary>Where a vehicle stops to load or unload, the same at every cargo site: a painted bay along X, in front (-Z) of its goods.</summary>
public static class CargoBay
{
    /// <summary>From the goods to a vehicle's body: anywhere in the bay.</summary>
    public const float Reach = 7f;

    /// <summary>The bay, along and across X. As long as the longest truck, with room to stop.</summary>
    public const float HalfLength = 8f;

    public const float Near = 1.4f;
    public const float Far = 6.4f;

    /// <summary>From the goods to the middle of the bay.</summary>
    public const float Middle = (Near + Far) * 0.5f;

    public static readonly Vector3 Color = new(0.95f, 0.55f, 0.12f);

    /// <summary>Outline of the bay. <paramref name="grid"/>: on ground showing the 1 m grid. Allocates.</summary>
    public static CourseMesh BuildPaint(in Interactable site, bool grid)
    {
        var f = site.Along();
        var paint = new GroundPaint(f.Ground);
        paint.Mesh.Grid = grid;
        paint.Outline(f, Near, Far, -HalfLength, HalfLength, Color);
        return paint.Mesh;
    }

    /// <summary>Place and style of the site's name on the ground, at the bay's entry, read by a driver coming in. Its words are the caller's.</summary>
    public static CourseLabel Label(in Interactable site)
    {
        var f = site.Along();
        return new CourseLabel(f.Point(Middle, -HalfLength - 1.2f, GroundPaint.LineLift), -f.Direction(1f, 0f, 0f), f.Direction(0f, 1f, 0f),
            GroundPaint.NameHeight, Far - Near, GroundPaint.White, null, null);
    }
}
