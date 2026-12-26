using System.Numerics;

namespace Slowtrip.Render.Holograms;

/// <summary>
/// The projector's floor: a grid of 1 m squares in a graduated ring. It may grow and shift from frame to frame, its squares stay where they are: one part per
/// line, no upload. Allocation-free after <see cref="Build"/>.
/// </summary>
public static class FloorHologram
{
    /// <summary>Out of the ring with its graduations, m.</summary>
    public const float Graduations = 0.35f;

    private const int Ring = 0;
    private const int Graduated = 1;
    private const int Lines = 2; // First part of those along the vehicle, then come those across it.
    private const int LineCount = (HologramRenderer.MaxParts - Lines) / 2; // Each way.

    /// <summary>For something that long, m.</summary>
    public static float RadiusFor(float length) => MathF.Ceiling(length + 1.2f) * 0.5f;

    public static void Build(HologramMesh mesh)
    {
        mesh.Clear();
        mesh.AddCircle(Ring, Vector3.Zero, Vector3.UnitY, 1f, 96, 0.9f);
        mesh.AddCircle(Graduated, Vector3.Zero, Vector3.UnitY, 1f, 96, 0.35f);
        for (var i = 0; i < 72; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / 72f);
            var outwards = new Vector3(sin, 0f, cos);
            mesh.AddLine(Graduated, outwards * (i % 6 == 0 ? 0.968f : 0.984f), outwards, i % 6 == 0 ? 0.8f : 0.4f);
        }

        for (var i = 0; i < LineCount; i++)
        {
            mesh.AddLine(Lines + i, -Vector3.UnitZ, Vector3.UnitZ);
            mesh.AddLine(Lines + LineCount + i, -Vector3.UnitX, Vector3.UnitX);
        }
    }

    /// <param name="origin">Where two lines of the grid cross, for good.</param>
    /// <param name="middle">Of the ring.</param>
    /// <param name="opacity">0 to 1.</param>
    /// <param name="squares">Same, of the squares in the ring: they give way to a <see cref="GridHologram"/>.</param>
    public static void Place(Vector3 origin, Vector3 middle, float radius, Vector3 color, float opacity, float squares, Span<HologramPart> parts)
    {
        Set(ref parts[Ring], Matrix4x4.CreateScale(radius) * Matrix4x4.CreateTranslation(middle), 1f);
        Set(ref parts[Graduated], Matrix4x4.CreateScale(radius + Graduations) * Matrix4x4.CreateTranslation(middle), 1f);
        const int Half = LineCount / 2;
        for (var i = 0; i < LineCount; i++)
        {
            var step = i - Half;
            var bright = squares * (step == 0 ? 0.45f : 0.2f);
            var x = origin.X + step;
            var z = origin.Z + step;
            Set(ref parts[Lines + i], Matrix4x4.CreateScale(1f, 1f, Reach(x - middle.X)) * Matrix4x4.CreateTranslation(x, middle.Y, middle.Z), bright);
            Set(ref parts[Lines + LineCount + i], Matrix4x4.CreateScale(Reach(z - middle.Z), 1f, 1f) * Matrix4x4.CreateTranslation(middle.X, middle.Y, z), bright);
        }

        float Reach(float off) => MathF.Sqrt(MathF.Max((radius * radius) - (off * off), 0f));

        void Set(ref HologramPart part, in Matrix4x4 world, float bright)
        {
            part.World = world;
            part.Color = new Vector4(color, world.M11 * world.M33 > 0f ? opacity * bright : 0f);
            part.State = new Vector4(0f, 0f, 0f, 1f);
        }
    }
}
