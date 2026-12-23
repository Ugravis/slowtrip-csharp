using System.Numerics;

namespace Slowtrip.Sim.Courses;

/// <summary>Markings on flat ground, in one style across a map: lines, areas and circles. Allocates.</summary>
public sealed class GroundPaint(float ground)
{
    public const float FillLift = 0.003f; // Painted areas just above the ground (reversed-Z depth resolves millimetres), under the lines.
    public const float LineLift = 0.006f; // Under CourseMesh.Emerge: obstacles cover the markings.
    public const float LineWidth = 0.15f;
    public const float NameHeight = 1.4f;
    public const float ValueHeight = 0.8f;

    public static readonly Vector3 White = new(0.93f, 0.93f, 0.90f);

    /// <summary>Drawn, not collided.</summary>
    public CourseMesh Mesh { get; } = new();

    /// <summary>Painted line between two ground points.</summary>
    public void Line(Vector2 a, Vector2 b, Vector3 color, float width = LineWidth, float lift = LineLift)
    {
        var d = b - a;
        if (d.LengthSquared() < 1e-8f)
        {
            return;
        }

        var side = Vector2.Normalize(new Vector2(d.Y, -d.X)) * (width * 0.5f);
        Mesh.AddGroundQuad(a - side, b - side, b + side, a + side, ground + lift, color);
    }

    /// <summary>Painted area: rectangle u0..u1, v0..v1 of <paramref name="f"/>.</summary>
    public void Fill(in CourseFrame f, float u0, float u1, float v0, float v1, Vector3 color, float lift = FillLift) =>
        Mesh.AddGroundQuad(f.PointXZ(u0, v0), f.PointXZ(u1, v0), f.PointXZ(u1, v1), f.PointXZ(u0, v1), ground + lift, color);

    /// <summary>Outline of the rectangle u0..u1, v0..v1 of <paramref name="f"/>, centred on its edges; no overlap at the corners.</summary>
    public void Outline(in CourseFrame f, float u0, float u1, float v0, float v1, Vector3 color, float width = LineWidth)
    {
        var half = width * 0.5f;
        Line(f.PointXZ(u0, v0 - half), f.PointXZ(u0, v1 + half), color, width);
        Line(f.PointXZ(u1, v0 - half), f.PointXZ(u1, v1 + half), color, width);
        Line(f.PointXZ(u0 + half, v0), f.PointXZ(u1 - half, v0), color, width);
        Line(f.PointXZ(u0 + half, v1), f.PointXZ(u1 - half, v1), color, width);
    }

    /// <summary>Painted circle line, or a filled disc when <paramref name="width"/> is 0.</summary>
    public void Circle(Vector2 center, float radius, float width, Vector3 color, float lift = LineLift)
    {
        var segments = Math.Clamp((int)(radius * 1.5f), 48, 160);
        for (var s = 0; s < segments; s++)
        {
            var (s0, c0) = MathF.SinCos(MathF.Tau * s / segments);
            var (s1, c1) = MathF.SinCos(MathF.Tau * (s + 1) / segments);
            var d0 = new Vector2(c0, s0);
            var d1 = new Vector2(c1, s1);
            if (width <= 0f)
            {
                var y = ground + lift;
                Mesh.AddFace(new Vector3(center.X, y, center.Y), new Vector3(center.X + (d0.X * radius), y, center.Y + (d0.Y * radius)),
                    new Vector3(center.X + (d1.X * radius), y, center.Y + (d1.Y * radius)), Vector3.UnitY, color);
                continue;
            }

            var inner = radius - (width * 0.5f);
            var outer = radius + (width * 0.5f);
            Mesh.AddGroundQuad(center + (d0 * inner), center + (d1 * inner), center + (d1 * outer), center + (d0 * outer), ground + lift, color);
        }
    }
}
