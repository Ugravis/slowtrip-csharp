using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Render.Vehicles;

/// <summary>Dev solids of winches and tow points, as few triangles as they read with, modelled facing forward (-Z) and turned to their side.</summary>
internal static class TowingMesh
{
    private const int DrumSegments = 12;
    private const int RingPoints = 11;
    private const int RingSides = 5;

    private static readonly Vector3 DrumColor = new(0.13f, 0.14f, 0.16f);
    private static readonly Vector3 BasicColor = new(0.55f, 0.06f, 0.06f);
    private static readonly Vector3 LightColor = new(0.62f, 0.63f, 0.65f);

    /// <summary>A drum across the bumper, half out of it.</summary>
    public static void AddWinch(ref PropMeshBuilder solid, WinchDefinition winch, in Matrix4x4 body) =>
        solid.AddCylinder(Matrix4x4.CreateTranslation(winch.Position) * body, WinchDefinition.DrumRadius, WinchDefinition.DrumHalfWidth, DrumSegments, DrumColor, DrumColor, DrumColor);

    /// <summary>A ring, on a block or at the end of a thin rod.</summary>
    public static void AddTowPoint(ref PropMeshBuilder solid, TowPointDefinition point, in Matrix4x4 body)
    {
        var world = point.Side.Facing() * Matrix4x4.CreateTranslation(point.Position) * body;
        var center = new Vector3(0f, 0f, -point.Reach);
        if (point.Kind == TowPointKind.Light)
        {
            solid.AddRod(Vector3.Transform(Vector3.Zero, world), Vector3.Transform(center + new Vector3(0f, 0f, 0.032f), world), 0.01f, RingSides, LightColor);
            Ring(ref solid, world, center, 0.032f, 0.01f, LightColor);
            return;
        }

        solid.AddBox(Matrix4x4.CreateTranslation(0f, 0f, -0.0125f) * world, new Vector3(point.HalfSize, point.HalfSize, 0.0125f), BasicColor);
        Ring(ref solid, world, center, 0.052f, 0.014f, BasicColor);
    }

    private static void Ring(ref PropMeshBuilder solid, in Matrix4x4 world, Vector3 center, float radius, float thickness, Vector3 color)
    {
        Span<Vector3> ring = stackalloc Vector3[RingPoints];
        for (var i = 0; i < RingPoints; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / (RingPoints - 1));
            ring[i] = Vector3.Transform(center + new Vector3(0f, sin * radius, cos * radius), world);
        }

        solid.AddTube(ring, thickness, RingSides, color);
    }
}
