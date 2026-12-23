using System.Numerics;
using Slowtrip.Sim.Interactables;

namespace Slowtrip.Render.Props;

/// <summary>A wooden crate: a box with a lighter plank round each edge of its front and back, a finger proud.</summary>
public static class CrateMesh
{
    /// <summary>Boxes <see cref="Add"/> draws.</summary>
    public const int Boxes = 5;

    private const float Plank = 0.05f;
    private const float Proud = 0.012f;

    private static readonly Vector3 WoodColor = new(0.58f, 0.43f, 0.25f);
    private static readonly Vector3 PlankColor = new(0.70f, 0.54f, 0.33f);

    /// <param name="world">From the space of <paramref name="box"/> to the world's.</param>
    public static void Add(ref PropMeshBuilder solid, in LocalBox box, in Matrix4x4 world)
    {
        var half = box.HalfExtents;
        Box(ref solid, box.Center, half - new Vector3(Proud), WoodColor, world);
        for (var side = -1f; side <= 1f; side += 2f)
        {
            Box(ref solid, box.Center + new Vector3(0f, side * (half.Y - Plank), 0f), new Vector3(half.X, Plank, half.Z), PlankColor, world);
            Box(ref solid, box.Center + new Vector3(side * (half.X - Plank), 0f, 0f), new Vector3(Plank, half.Y - (2f * Plank), half.Z), PlankColor, world);
        }
    }

    private static void Box(ref PropMeshBuilder solid, Vector3 center, Vector3 half, Vector3 color, in Matrix4x4 world) =>
        solid.AddBox(Matrix4x4.CreateTranslation(center) * world, half, color);
}
