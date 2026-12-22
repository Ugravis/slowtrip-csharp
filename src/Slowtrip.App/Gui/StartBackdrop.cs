using System.Numerics;
using Hexa.NET.ImGui;

namespace Slowtrip.App.Gui;

/// <summary>
/// Static wireframe illustration behind the start menu: a dot grid, a large wireframe globe cut by
/// the bottom-right corner and a cluster of contour lines in the top-left one. Procedural, on
/// ImGui's background draw list. Allocation-free.
/// </summary>
public static unsafe class StartBackdrop
{
    private const float DotSpacing = 28f; // At a 900 px tall screen.
    private const int RingSegments = 72;
    private const int GlobeParallels = 9;
    private const int GlobeMeridians = 12;
    private const int ContourLevels = 8;

    private static readonly uint DotU32 = Rgba(0xA0A4AE, 0.10f);
    private static readonly uint GlobeFrontU32 = Rgba(0x3B82F6, 0.42f);
    private static readonly uint GlobeBackU32 = Rgba(0x3B82F6, 0.10f);
    private static readonly uint GlobeOutlineU32 = Rgba(0x5B97F8, 0.55f);
    private static readonly uint ContourU32 = Rgba(0xA0A4AE, 0.22f);
    private static readonly uint ContourMajorU32 = Rgba(0xF59E0B, 0.45f);

    private static readonly Matrix4x4 GlobeTilt =
        Matrix4x4.CreateRotationY(0.5f) * Matrix4x4.CreateRotationX(-0.42f) * Matrix4x4.CreateRotationZ(0.18f);

    public static void Draw()
    {
        var size = ImGui.GetIO().DisplaySize;
        if (size.X <= 0f || size.Y <= 0f)
        {
            return;
        }

        var draw = ImGui.GetBackgroundDrawList();
        var scale = size.Y / 900f;
        DrawDots(draw, size, DotSpacing * scale);
        DrawGlobe(draw, new Vector2(size.X * 0.84f, size.Y * 0.88f), 430f * scale);
        DrawContours(draw, new Vector2(size.X * 0.12f, size.Y * 0.16f), 300f * scale);
    }

    private static void DrawDots(ImDrawListPtr draw, Vector2 size, float spacing)
    {
        var dot = MathF.Max(1f, spacing * 0.05f);
        for (var y = spacing * 0.5f; y < size.Y; y += spacing)
        {
            for (var x = spacing * 0.5f; x < size.X; x += spacing)
            {
                draw.AddRectFilled(new Vector2(x, y), new Vector2(x + dot, y + dot), DotU32);
            }
        }
    }

    /// <summary>Parallels and meridians of a tilted sphere, orthographic: the far side is faint.</summary>
    private static void DrawGlobe(ImDrawListPtr draw, Vector2 center, float radius)
    {
        for (var i = 1; i < GlobeParallels; i++)
        {
            var lat = MathF.PI * ((i / (float)GlobeParallels) - 0.5f);
            var (s, c) = MathF.SinCos(lat);
            DrawRing(draw, center, radius, new Vector3(0f, s, 0f), new Vector3(c, 0f, 0f), new Vector3(0f, 0f, c));
        }

        for (var i = 0; i < GlobeMeridians; i++)
        {
            var lon = MathF.PI * i / GlobeMeridians;
            var (s, c) = MathF.SinCos(lon);
            DrawRing(draw, center, radius, Vector3.Zero, new Vector3(c, 0f, s), Vector3.UnitY);
        }

        draw.AddCircle(center, radius, GlobeOutlineU32, 96, 1.5f);
    }

    /// <summary>Circle <paramref name="origin"/> + cos·<paramref name="u"/> + sin·<paramref name="v"/> on the unit sphere.</summary>
    private static void DrawRing(ImDrawListPtr draw, Vector2 center, float radius, Vector3 origin, Vector3 u, Vector3 v)
    {
        var previous = Project(origin + u, center, radius, out var previousZ);
        for (var i = 1; i <= RingSegments; i++)
        {
            var (s, c) = MathF.SinCos(2f * MathF.PI * i / RingSegments);
            var point = Project(origin + (c * u) + (s * v), center, radius, out var z);
            var front = z + previousZ > 0f;
            draw.AddLine(previous, point, front ? GlobeFrontU32 : GlobeBackU32, front ? 1.2f : 1f);
            previous = point;
            previousZ = z;
        }
    }

    private static Vector2 Project(Vector3 p, Vector2 center, float radius, out float z)
    {
        var r = Vector3.Transform(p, GlobeTilt);
        z = r.Z;
        return center + (new Vector2(r.X, -r.Y) * radius);
    }

    /// <summary>Nested closed curves, like the contour lines of a hill; every fourth one is a major line.</summary>
    private static void DrawContours(ImDrawListPtr draw, Vector2 center, float radius)
    {
        var points = stackalloc Vector2[RingSegments];
        for (var k = 0; k < ContourLevels; k++)
        {
            var level = (k + 1f) / ContourLevels;
            for (var i = 0; i < RingSegments; i++)
            {
                var a = 2f * MathF.PI * i / RingSegments;
                var wobble = 1f + (0.16f * MathF.Sin((3f * a) + 1.3f)) + (0.08f * MathF.Sin((5f * a) + 0.4f + (k * 0.35f)));
                var (s, c) = MathF.SinCos(a);
                points[i] = center + (new Vector2(c * 1.25f, s) * (radius * level * wobble));
            }

            var major = k % 4 == 3;
            draw.AddPolyline(points, RingSegments, major ? ContourMajorU32 : ContourU32, ImDrawFlags.Closed, major ? 1.5f : 1f);
        }
    }

    /// <summary>0xRRGGBB and alpha to ImGui's packed 0xAABBGGRR.</summary>
    private static uint Rgba(uint rgb, float alpha) =>
        ((uint)(alpha * 255f) << 24) | ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | ((rgb >> 16) & 0xFF);
}
