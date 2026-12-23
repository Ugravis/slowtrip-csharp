using System.Numerics;

namespace Slowtrip.Render.Props;

/// <summary>Fuel seen through the walls of a tank, filled up to a level.</summary>
public static class FuelMesh
{
    /// <summary>#D9A21B.</summary>
    public static readonly Vector3 Color = new(0xD9 / 255f, 0xA2 / 255f, 0x1B / 255f);

    private const float Alpha = 0.28f;
    private const float Gap = 0.985f; // Just inside the walls.

    /// <summary>Vertices of <see cref="AddCylinder"/>.</summary>
    public static int CylinderVertexCount(int segments) => (segments * 12) + 6;

    /// <summary>Fuel in a box centred on the origin of <paramref name="transform"/>, <paramref name="height"/> deep.</summary>
    public static void AddBox(ref PropMeshBuilder shell, in Matrix4x4 transform, Vector3 halfExtents, float height)
    {
        if (height <= 0f)
        {
            return;
        }

        var alpha = shell.Alpha;
        shell.Alpha = Alpha;
        var center = new Vector3(0f, (height * 0.5f) - halfExtents.Y, 0f);
        shell.AddBox(Matrix4x4.CreateTranslation(center * Gap) * transform, new Vector3(halfExtents.X, height * 0.5f, halfExtents.Z) * Gap, Color);
        shell.Alpha = alpha;
    }

    /// <summary>
    /// Fuel in a cylinder lying along the local X axis of <paramref name="transform"/>, centred on its origin,
    /// <paramref name="height"/> deep.
    /// </summary>
    public static void AddCylinder(ref PropMeshBuilder shell, in Matrix4x4 transform, float radius, float halfLength, float height, int segments)
    {
        if (height <= 0f)
        {
            return;
        }

        var alpha = shell.Alpha;
        shell.Alpha = Alpha;
        var r = radius * Gap;
        var x = halfLength * Gap;
        var half = MathF.Acos(Math.Clamp(1f - (height / radius), -1f, 1f)); // Angle from the bottom to the surface.
        var surface = -MathF.Cos(half) * r;
        var middle = (surface - r) * 0.5f;
        var inside = Vector3.Transform(new Vector3(0f, middle, 0f), transform);
        var left = Vector3.Transform(new Vector3(-x, surface, 0f), transform);
        var right = Vector3.Transform(new Vector3(x, surface, 0f), transform);
        for (var s = 0; s < segments; s++)
        {
            var (sin0, cos0) = MathF.SinCos(half * ((2f * s / segments) - 1f));
            var (sin1, cos1) = MathF.SinCos(half * ((2f * (s + 1) / segments) - 1f));
            var a0 = Vector3.Transform(new Vector3(-x, -cos0 * r, sin0 * r), transform);
            var a1 = Vector3.Transform(new Vector3(-x, -cos1 * r, sin1 * r), transform);
            var b0 = Vector3.Transform(new Vector3(x, -cos0 * r, sin0 * r), transform);
            var b1 = Vector3.Transform(new Vector3(x, -cos1 * r, sin1 * r), transform);
            shell.AddQuad(a0, a1, b1, b0, inside, Color);
            shell.AddTriangle(left, a0, a1, inside, Color);
            shell.AddTriangle(right, b0, b1, inside, Color);
        }

        var z = MathF.Sin(half) * r;
        shell.AddQuad(
            Vector3.Transform(new Vector3(-x, surface, -z), transform), Vector3.Transform(new Vector3(-x, surface, z), transform),
            Vector3.Transform(new Vector3(x, surface, z), transform), Vector3.Transform(new Vector3(x, surface, -z), transform), inside, Color);
        shell.Alpha = alpha;
    }
}
