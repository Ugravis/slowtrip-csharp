using System.Numerics;

namespace Slowtrip.Render.Holograms;

/// <summary>What a <see cref="GridHologram"/> covers, from its origin: the front right corner of what is measured, on the ground. So its lines tell lengths from there.</summary>
public readonly record struct GridSize(Vector3 Min, Vector3 Max)
{
    private const float Before = 1f; // m kept clear on the side of the origin.

    /// <param name="size">Width, height and length of what is measured.</param>
    /// <param name="room">Kept clear on the other side, m.</param>
    /// <param name="reach">What it has more behind, m.</param>
    public static GridSize Around(Vector3 size, float room, float reach) => new(
        new Vector3(-Whole(size.X + room), 0f, -Before),
        new Vector3(Before, Whole(size.Y), Whole(size.Z + room + reach)));

    private static float Whole(float length) => MathF.Ceiling(length * 2f) * 0.5f;
}

/// <summary>
/// Graph paper behind what a plan shows: squares of 10 cm, stronger lines every 50 cm and every metre. One sheet for each
/// plan, on the ground, on the right and at the back. Allocates only to grow, in <see cref="Build"/>.
/// </summary>
public static class GridHologram
{
    /// <summary>Side of the smallest squares, m...</summary>
    public const float Fine = 0.1f;

    /// <summary>...and of the next ones.</summary>
    public const float Half = 0.5f;

    private const int Sheets = 3; // Ground, right, back.
    private const int Levels = 3; // Lines every 10 cm, 50 cm, 1 m: one part each, per sheet.
    private const float SeenFrom = 0.8f; // Cosine from which a sheet starts to show: it must face the eye.

    private static ReadOnlySpan<float> Brightness => [0.10f, 0.20f, 0.36f];

    public static void Build(HologramMesh mesh, in GridSize size)
    {
        mesh.Clear();
        var (min, max) = (size.Min, size.Max);
        AddSheet(mesh, 0, Vector3.UnitX, min.X, max.X, Vector3.UnitZ, min.Z, max.Z, Vector3.Zero);
        AddSheet(mesh, 1, Vector3.UnitZ, min.Z, max.Z, Vector3.UnitY, 0f, max.Y, new Vector3(max.X, 0f, 0f));
        AddSheet(mesh, 2, Vector3.UnitX, min.X, max.X, Vector3.UnitY, 0f, max.Y, new Vector3(0f, 0f, max.Z));
    }

    /// <param name="towards">The eye, unit.</param>
    /// <param name="opacity">0 to 1.</param>
    /// <param name="fine">Same, of the smallest squares.</param>
    public static void Place(Vector3 origin, Vector3 towards, Vector3 color, float opacity, float fine, Span<HologramPart> parts)
    {
        var world = Matrix4x4.CreateTranslation(origin);
        for (var i = 0; i < Sheets * Levels; i++)
        {
            var facing = (i / Levels) switch { 0 => towards.Y, 1 => -towards.X, _ => -towards.Z };
            var level = i % Levels;
            var shown = opacity * (level == 0 ? fine : 1f) * Math.Clamp((facing - SeenFrom) / (1f - SeenFrom), 0f, 1f);
            parts[i].World = world;
            parts[i].Color = new Vector4(color, shown * Brightness[level]);
            parts[i].State = new Vector4(0f, 0f, 0f, 1f);
        }
    }

    private static void AddSheet(HologramMesh mesh, int sheet, Vector3 u, float fromU, float toU, Vector3 v, float fromV, float toV, Vector3 at)
    {
        AddLines(mesh, sheet, u, fromU, toU, v, fromV, toV, at);
        AddLines(mesh, sheet, v, fromV, toV, u, fromU, toU, at);
    }

    /// <summary>Lines along <paramref name="v"/>, spread over <paramref name="u"/>.</summary>
    private static void AddLines(HologramMesh mesh, int sheet, Vector3 u, float fromU, float toU, Vector3 v, float fromV, float toV, Vector3 at)
    {
        var last = (int)MathF.Round(toU / Fine);
        for (var i = (int)MathF.Round(fromU / Fine); i <= last; i++)
        {
            var level = i % 10 == 0 ? 2 : i % 5 == 0 ? 1 : 0;
            var foot = at + (u * (i * Fine));
            mesh.AddLine((sheet * Levels) + level, foot + (v * fromV), foot + (v * toV));
        }
    }
}
