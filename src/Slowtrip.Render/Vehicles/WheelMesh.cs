using System.Numerics;
using System.Runtime.InteropServices;

namespace Slowtrip.Render.Vehicles;

/// <summary>
/// Vertex of the unit wheel: sizes and squash are applied by <c>wheel.vert.hlsl</c>, so one mesh
/// serves every wheel.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct WheelVertex
{
    /// <summary>
    /// x: across, in half widths. y: angle about the axle, 0 up, a quarter turn forward. z: on the rim,
    /// radius in rim radii; on the tire, height: 0 at the rim, 1 on the tread, 2 on top of a lug. w: 0 rim, 1 tire.
    /// </summary>
    public Vector4 Place;

    /// <summary>Outward direction, for telling the faces' sides.</summary>
    public Vector4 Normal;

    /// <summary>Multiplies the rim's or the tire's color.</summary>
    public Vector4 Color;

    public static readonly unsafe uint Size = (uint)sizeof(WheelVertex);
}

/// <summary>
/// Off-road wheel along the X axis: rounded sidewalls, a tread with lugs across its middle, a rim
/// standing just proud of both sidewalls, with five spokes in relief on both faces. Built once.
/// </summary>
public static class WheelMesh
{
    private const int Segments = 48;
    private const int TreadLines = 3; // As many as TireShape measures: more would lie on the same lines.
    private const int SidewallBands = 4;
    private const int Lugs = 16;
    private const float LugCover = 0.7f; // Share of a lug's pitch it covers, round the wheel.
    private const float LugWidth = 0.7f; // Share of the half width each side of the middle.
    private const int RimSegments = 16;
    private const float RimProud = 1.08f; // Half width of the rim, in the tire's.
    private const float RimDepth = 0.9f; // Where its edge ends, inside the tire: nothing shows further in.
    private const int Spokes = 5;
    private const float SpokeReach = 0.85f; // Spokes' blunt ends, share of the rim radius...
    private const float SpokeHalfWidth = 0.13f; // ...and half their width.
    private const float SpokeRelief = 0.12f; // Off the rim's face, in half widths.

    // Typical proportions, to tell which way each triangle faces.
    private const float RefHalfWidth = 0.4f;
    private const float RefRim = 0.55f;

    /// <summary>The whole wheel, as a triangle list wound counter-clockwise seen from outside. The +X face is the outer one.</summary>
    public static WheelVertex[] Build()
    {
        var mesh = new List<WheelVertex>();
        AddTire(mesh);
        AddLugs(mesh);
        AddRim(mesh);
        return [.. mesh];
    }

    private static void AddTire(List<WheelVertex> mesh)
    {
        for (var s = 0; s < Segments; s++)
        {
            var a0 = MathF.Tau * s / Segments;
            var a1 = MathF.Tau * (s + 1) / Segments;
            var out0 = Radial((a0 + a1) * 0.5f);
            for (var line = 0; line < TreadLines - 1; line++)
            {
                var x0 = -1f + (2f * line / (TreadLines - 1));
                var x1 = -1f + (2f * (line + 1) / (TreadLines - 1));
                Quad(mesh, Tire(x0, a0, 1f), Tire(x0, a1, 1f), Tire(x1, a1, 1f), Tire(x1, a0, 1f), out0, 0.78f);
            }

            for (var side = -1; side <= 1; side += 2)
            {
                for (var band = 0; band < SidewallBands; band++)
                {
                    var h0 = (float)band / SidewallBands;
                    var h1 = (float)(band + 1) / SidewallBands;
                    Quad(mesh, Tire(side, a0, h0), Tire(side, a1, h0), Tire(side, a1, h1), Tire(side, a0, h1), new Vector3(side, 0f, 0f), 0.55f);
                }
            }
        }
    }

    private static void AddLugs(List<WheelVertex> mesh)
    {
        const float Pitch = MathF.Tau / Lugs;
        for (var n = 0; n < Lugs; n++)
        {
            var a0 = (n + (0.5f * (1f - LugCover))) * Pitch;
            var a2 = a0 + (LugCover * Pitch);
            var a1 = (a0 + a2) * 0.5f;
            foreach (var (from, to) in (ReadOnlySpan<(float, float)>)[(a0, a1), (a1, a2)])
            {
                foreach (var (x0, x1) in (ReadOnlySpan<(float, float)>)[(-LugWidth, 0f), (0f, LugWidth)])
                {
                    Quad(mesh, Tire(x0, from, 2f), Tire(x0, to, 2f), Tire(x1, to, 2f), Tire(x1, from, 2f), Radial(a1), 1f);
                }

                foreach (var x in (ReadOnlySpan<float>)[-LugWidth, LugWidth])
                {
                    Quad(mesh, Tire(x, from, 1f), Tire(x, to, 1f), Tire(x, to, 2f), Tire(x, from, 2f), new Vector3(x, 0f, 0f), 0.72f);
                }
            }

            foreach (var (a, sign) in (ReadOnlySpan<(float, float)>)[(a0, -1f), (a2, 1f)])
            {
                var tangent = Radial(a + (MathF.PI * 0.5f)) * sign;
                Quad(mesh, Tire(-LugWidth, a, 1f), Tire(0f, a, 1f), Tire(0f, a, 2f), Tire(-LugWidth, a, 2f), tangent, 0.85f);
                Quad(mesh, Tire(0f, a, 1f), Tire(LugWidth, a, 1f), Tire(LugWidth, a, 2f), Tire(0f, a, 2f), tangent, 0.85f);
            }
        }
    }

    /// <summary>Two flat discs, each with a short edge down to the tire: the barrel between them is never seen.</summary>
    private static void AddRim(List<WheelVertex> mesh)
    {
        const float Pitch = MathF.Tau / RimSegments;
        var radius = 1f / MathF.Cos(Pitch * 0.5f); // The flats, not the corners, reach the tire's bead: no gap.
        for (var side = -1; side <= 1; side += 2)
        {
            var face = side * RimProud;
            var outward = new Vector3(side, 0f, 0f);
            for (var s = 0; s < RimSegments; s++)
            {
                var a0 = s * Pitch;
                var a1 = (s + 1) * Pitch;
                Quad(mesh, Rim(side * RimDepth, a0, radius), Rim(side * RimDepth, a1, radius), Rim(face, a1, radius), Rim(face, a0, radius), Radial((a0 + a1) * 0.5f), 1f);
                if (s is > 0 and < RimSegments - 1)
                {
                    Triangle(mesh, Rim(face, 0f, radius), Rim(face, a0, radius), Rim(face, a1, radius), outward, 1f);
                }
            }

            AddSpokes(mesh, face, face + (side * SpokeRelief), outward);
        }
    }

    /// <summary>Bars of constant width meeting at the centre, raised from <paramref name="face"/> to <paramref name="top"/>.</summary>
    private static void AddSpokes(List<WheelVertex> mesh, float face, float top, Vector3 outward)
    {
        const float Pitch = MathF.Tau / Spokes;
        var fork = SpokeHalfWidth / MathF.Sin(Pitch * 0.5f); // Where the sides of two neighbours meet.
        var end = MathF.Sqrt((SpokeReach * SpokeReach) + (SpokeHalfWidth * SpokeHalfWidth));
        var half = MathF.Atan2(SpokeHalfWidth, SpokeReach);
        for (var k = 0; k < Spokes; k++)
        {
            var angle = k * Pitch;
            (float Angle, float Radius) from = (angle - (Pitch * 0.5f), fork), left = (angle - half, end), right = (angle + half, end), to = (angle + (Pitch * 0.5f), fork);
            Quad(mesh, Rim(top, from.Angle, fork), Rim(top, left.Angle, end), Rim(top, right.Angle, end), Rim(top, to.Angle, fork), outward, 1f);
            Triangle(mesh, Rim(top, 0f, 0f), Rim(top, from.Angle, fork), Rim(top, to.Angle, fork), outward, 1f);
            foreach (var (a, b) in (ReadOnlySpan<((float Angle, float Radius), (float Angle, float Radius))>)[(from, left), (left, right), (right, to)])
            {
                var edge = (Radial(b.Angle) * b.Radius) - (Radial(a.Angle) * a.Radius);
                var away = Vector3.Cross(edge, Vector3.UnitX);
                away *= MathF.Sign(Vector3.Dot(away, Radial(a.Angle) * a.Radius));
                Quad(mesh, Rim(face, a.Angle, a.Radius), Rim(face, b.Angle, b.Radius), Rim(top, b.Angle, b.Radius), Rim(top, a.Angle, a.Radius), away, 1f);
            }
        }
    }

    private static Vector4 Tire(float x, float angle, float height) => new(x, angle, height, 1f);

    private static Vector4 Rim(float x, float angle, float radius) => new(x, angle, radius, 0f);

    private static Vector3 Radial(float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return new Vector3(0f, cos, -sin);
    }

    private static Vector3 Reference(Vector4 p)
    {
        var radius = p.W == 0f ? p.Z * RefRim : p.Z > 1f ? 1.05f : RefRim + ((1f - RefRim) * p.Z);
        return new Vector3(p.X * RefHalfWidth, 0f, 0f) + (Radial(p.Y) * radius);
    }

    private static void Quad(List<WheelVertex> mesh, Vector4 a, Vector4 b, Vector4 c, Vector4 d, Vector3 outward, float shade)
    {
        Triangle(mesh, a, b, c, outward, shade);
        Triangle(mesh, a, c, d, outward, shade);
    }

    private static void Triangle(List<WheelVertex> mesh, Vector4 a, Vector4 b, Vector4 c, Vector3 outward, float shade)
    {
        var pa = Reference(a);
        if (Vector3.Dot(Vector3.Cross(Reference(b) - pa, Reference(c) - pa), outward) < 0f)
        {
            (b, c) = (c, b);
        }

        var normal = new Vector4(Vector3.Normalize(outward), 0f);
        foreach (var p in (ReadOnlySpan<Vector4>)[a, b, c])
        {
            mesh.Add(new WheelVertex { Place = p, Normal = normal, Color = new Vector4(shade, shade, shade, 1f) });
        }
    }
}
