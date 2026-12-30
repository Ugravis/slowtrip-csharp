using System.Numerics;
using System.Runtime.InteropServices;
using Slowtrip.Sim.Courses;

namespace Slowtrip.Render.Props;

/// <summary>Prop vertex, in world space. Flat faces repeat the face normal on their three vertices.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct PropVertex
{
    public Vector3 Position;

    /// <summary>Normal, xyz as signed normalized bytes (BYTE4_NORM).</summary>
    public uint Normal;

    /// <summary>Face albedo, RGB8, and opacity (UBYTE4_NORM).</summary>
    public uint Color;

    public static readonly unsafe uint Size = (uint)sizeof(PropVertex);
}

/// <summary>
/// Appends primitives (flat boxes, smooth spheres) to a vertex span, as a non-indexed triangle list. Triangles are
/// wound counter-clockwise seen from outside. Allocation-free.
/// </summary>
public ref struct PropMeshBuilder
{
    private readonly Span<PropVertex> _vertices;

    /// <param name="start">Vertices already in <paramref name="destination"/> to keep: appending starts after them.</param>
    public PropMeshBuilder(Span<PropVertex> destination, int start = 0)
    {
        _vertices = destination;
        Count = start;
        Alpha = 1f;
    }

    /// <summary>Vertices written so far.</summary>
    public int Count { get; private set; }

    /// <summary>Opacity of the primitives added next; below 1 only on a translucent <see cref="PropRenderer"/>.</summary>
    public float Alpha { get; set; }

    /// <summary>Primitives added next glow at their color, unlit (lamps). Flagged in the normal's w byte.</summary>
    public bool Emissive { get; set; }

    /// <summary>Side quads plus two caps.</summary>
    public static int CylinderVertexCount(int segments) => segments * 12;

    public static int BoxVertexCount => 36;

    /// <summary>Two pole bands of triangles, quads in between.</summary>
    public static int SphereVertexCount(int rings, int segments) => (rings - 1) * segments * 6;

    /// <summary>Axis-aligned box.</summary>
    public void AddBox(Vector3 min, Vector3 max, Vector3 color)
    {
        var center = (min + max) * 0.5f;
        Span<Vector3> c = stackalloc Vector3[8];
        for (var i = 0; i < 8; i++)
        {
            c[i] = new Vector3((i & 1) == 0 ? min.X : max.X, (i & 2) == 0 ? min.Y : max.Y, (i & 4) == 0 ? min.Z : max.Z);
        }

        AddQuad(c[0], c[2], c[6], c[4], center, color); // -X
        AddQuad(c[1], c[3], c[7], c[5], center, color); // +X
        AddQuad(c[0], c[1], c[5], c[4], center, color); // -Y
        AddQuad(c[2], c[3], c[7], c[6], center, color); // +Y
        AddQuad(c[0], c[1], c[3], c[2], center, color); // -Z
        AddQuad(c[4], c[5], c[7], c[6], center, color); // +Z
    }

    /// <summary>
    /// Box of half size <paramref name="halfExtents"/>, centred on the origin of <paramref name="transform"/>.
    /// <paramref name="bottom"/>: false for a translucent box standing on the ground, whose bottom would z-fight with it.
    /// </summary>
    public void AddBox(in Matrix4x4 transform, Vector3 halfExtents, Vector3 color, bool bottom = true)
    {
        Span<Vector3> c = stackalloc Vector3[8];
        for (var i = 0; i < 8; i++)
        {
            var local = new Vector3((i & 1) == 0 ? -halfExtents.X : halfExtents.X, (i & 2) == 0 ? -halfExtents.Y : halfExtents.Y, (i & 4) == 0 ? -halfExtents.Z : halfExtents.Z);
            c[i] = Vector3.Transform(local, transform);
        }

        var center = transform.Translation;
        AddQuad(c[0], c[2], c[6], c[4], center, color); // -X
        AddQuad(c[1], c[3], c[7], c[5], center, color); // +X
        if (bottom)
        {
            AddQuad(c[0], c[1], c[5], c[4], center, color); // -Y
        }

        AddQuad(c[2], c[3], c[7], c[6], center, color); // +Y
        AddQuad(c[0], c[1], c[3], c[2], center, color); // -Z
        AddQuad(c[4], c[5], c[7], c[6], center, color); // +Z
    }

    /// <summary>
    /// Flat-shaded cylinder along the local X axis of <paramref name="transform"/>, centred on its
    /// origin. Cap sectors alternate two colors, so rotation shows.
    /// </summary>
    public void AddCylinder(in Matrix4x4 transform, float radius, float halfLength, int segments, Vector3 sideColor, Vector3 capColor, Vector3 capStripeColor)
    {
        var center = transform.Translation;
        var left = Vector3.Transform(new Vector3(-halfLength, 0f, 0f), transform);
        var right = Vector3.Transform(new Vector3(halfLength, 0f, 0f), transform);
        for (var s = 0; s < segments; s++)
        {
            var (sin0, cos0) = MathF.SinCos(MathF.Tau * s / segments);
            var (sin1, cos1) = MathF.SinCos(MathF.Tau * (s + 1) / segments);
            var a0 = Vector3.Transform(new Vector3(-halfLength, cos0 * radius, sin0 * radius), transform);
            var a1 = Vector3.Transform(new Vector3(-halfLength, cos1 * radius, sin1 * radius), transform);
            var b0 = Vector3.Transform(new Vector3(halfLength, cos0 * radius, sin0 * radius), transform);
            var b1 = Vector3.Transform(new Vector3(halfLength, cos1 * radius, sin1 * radius), transform);
            AddQuad(a0, a1, b1, b0, center, sideColor);
            var cap = (s & 1) == 0 ? capColor : capStripeColor;
            AddTriangle(left, a0, a1, right, cap);
            AddTriangle(right, b1, b0, left, cap);
        }
    }

    /// <summary>Open tube along a path, <paramref name="sides"/> faces round: (points - 1) * sides * 6.</summary>
    public static int TubeVertexCount(int points, int sides) => (points - 1) * sides * 6;

    /// <summary>Capped straight tube: side plus two flat caps.</summary>
    public static int RodVertexCount(int sides) => sides * 12;

    /// <summary>
    /// Smooth tube of radius <paramref name="radius"/> swept along <paramref name="path"/>
    /// (at least two points). Rings follow the path with parallel transport, so a helix does not twist.
    /// <paramref name="closed"/>: the path is flat and ends where it starts, a ring without a seam.
    /// Open unless <paramref name="capped"/>: two flat ends more, <paramref name="sides"/> * 6 vertices.
    /// </summary>
    public void AddTube(scoped ReadOnlySpan<Vector3> path, float radius, int sides, Vector3 color, bool capped = false, bool closed = false)
    {
        var col = VertexPacking.PackUnorm(color, Alpha);
        var tangent = Vector3.Normalize(path[1] - (closed ? path[^2] : path[0]));
        var u = Perpendicular(tangent);
        Span<Vector3> previous = stackalloc Vector3[sides];
        Span<Vector3> current = stackalloc Vector3[sides];
        Ring(path[0], tangent, u, radius, previous);
        if (capped)
        {
            Cap(path[0], previous, path[1], color);
        }

        for (var i = 1; i < path.Length; i++)
        {
            var next = i + 1 < path.Length ? path[i + 1] : closed ? path[1] : path[i];
            var t = Vector3.Normalize(next - path[i - 1]);
            u = Vector3.Normalize(u - (t * Vector3.Dot(u, t))); // Parallel transport.
            Ring(path[i], t, u, radius, current);
            for (var k = 0; k < sides; k++)
            {
                var k1 = (k + 1) % sides;
                SmoothQuad(previous[k], previous[k1], current[k1], current[k], path[i - 1], path[i], col);
            }

            current.CopyTo(previous);
        }

        if (capped)
        {
            Cap(path[^1], previous, path[^2], color);
        }
    }

    private void Cap(Vector3 center, scoped ReadOnlySpan<Vector3> ring, Vector3 inside, Vector3 color)
    {
        for (var k = 0; k < ring.Length; k++)
        {
            AddTriangle(center, ring[k], ring[(k + 1) % ring.Length], inside, color);
        }
    }

    /// <summary>Smooth straight tube from <paramref name="a"/> to <paramref name="b"/> with flat end caps.</summary>
    public void AddRod(Vector3 a, Vector3 b, float radius, int sides, Vector3 color)
    {
        var axis = b - a;
        if (axis.LengthSquared() < 1e-8f)
        {
            return;
        }

        ReadOnlySpan<Vector3> path = [a, b];
        AddTube(path, radius, sides, color, capped: true);
    }

    /// <summary>
    /// UV sphere: <paramref name="rings"/> latitude bands, triangles at the poles. Smooth: each
    /// vertex carries its radial normal, so the facets disappear under lighting.
    /// </summary>
    public void AddSphere(Vector3 center, float radius, int rings, int segments, Vector3 color)
    {
        for (var r = 0; r < rings; r++)
        {
            var lat0 = MathF.PI * r / rings;
            var lat1 = MathF.PI * (r + 1) / rings;
            for (var s = 0; s < segments; s++)
            {
                var lon0 = 2f * MathF.PI * s / segments;
                var lon1 = 2f * MathF.PI * (s + 1) / segments;
                var a = center + (radius * Spherical(lat0, lon0));
                var b = center + (radius * Spherical(lat0, lon1));
                var c = center + (radius * Spherical(lat1, lon1));
                var d = center + (radius * Spherical(lat1, lon0));
                if (r != 0)
                {
                    AddSmoothTriangle(a, b, c, center, color);
                }

                if (r != rings - 1)
                {
                    AddSmoothTriangle(a, c, d, center, color);
                }
            }
        }
    }

    /// <summary>Vertices of <see cref="AddDome"/>.</summary>
    public static int DomeVertexCount(int rings, int segments) => ((rings * 2) - 1) * segments * 3;

    /// <summary>Upper half of a smooth ellipsoid standing on <paramref name="transform"/>'s origin, along its local Y. Open underneath.</summary>
    public void AddDome(in Matrix4x4 transform, float radius, float height, int rings, int segments, Vector3 color)
    {
        var center = transform.Translation;
        var size = new Vector3(radius, height, radius);
        for (var r = 0; r < rings; r++)
        {
            var lat0 = MathF.PI * 0.5f * r / rings;
            var lat1 = MathF.PI * 0.5f * (r + 1) / rings;
            for (var s = 0; s < segments; s++)
            {
                var lon0 = MathF.Tau * s / segments;
                var lon1 = MathF.Tau * (s + 1) / segments;
                var a = Vector3.Transform(size * Spherical(lat0, lon0), transform);
                var b = Vector3.Transform(size * Spherical(lat0, lon1), transform);
                var c = Vector3.Transform(size * Spherical(lat1, lon1), transform);
                var d = Vector3.Transform(size * Spherical(lat1, lon0), transform);
                if (r != 0)
                {
                    AddSmoothTriangle(a, b, c, center, color);
                }

                AddSmoothTriangle(a, c, d, center, color);
            }
        }
    }

    /// <summary>Normal w byte (about 0.5) of surfaces showing the 1 m grid; 1 is emissive.</summary>
    private const uint GridFlag = 0x40000000u;

    /// <summary>Expands an indexed course mesh: its vertex normals and colors as they are, gridded vertices flagged.</summary>
    public void AddCourseMesh(CourseMesh mesh)
    {
        var vertices = mesh.Vertices;
        foreach (var index in mesh.Indices)
        {
            var v = vertices[index];
            var normal = VertexPacking.PackSnorm(v.Normal) | (v.Grid ? GridFlag : 0u);
            _vertices[Count++] = new PropVertex { Position = v.Position, Normal = normal, Color = VertexPacking.PackUnorm(v.Color, Alpha) };
        }
    }

    /// <summary>Traffic cone vertices: <see cref="BoxVertexCount"/> for the base plus three bands and a top cap.</summary>
    public static int ConeVertexCount(int segments) => BoxVertexCount + (segments * 21);

    /// <summary>
    /// Traffic cone standing on <paramref name="transform"/>'s origin, along its local Y: a square
    /// base plate, then a flat-shaded tapered body, orange with a white band.
    /// </summary>
    public void AddCone(in Matrix4x4 transform, float height, float baseHalfWidth, float bottomRadius, float topRadius, int segments, Vector3 color, Vector3 bandColor)
    {
        const float Plate = 0.03f;
        AddBox(Matrix4x4.CreateTranslation(0f, Plate * 0.5f, 0f) * transform, new Vector3(baseHalfWidth, Plate * 0.5f, baseHalfWidth), color * 0.6f);
        ReadOnlySpan<float> bands = [Plate, 0.45f, 0.7f, 1f]; // Fractions of the height.
        var axisTop = Vector3.Transform(new Vector3(0f, height, 0f), transform);
        var axisBottom = Vector3.Transform(Vector3.Zero, transform);
        for (var b = 0; b < 3; b++)
        {
            var y0 = b == 0 ? Plate : bands[b] * height;
            var y1 = bands[b + 1] * height;
            var r0 = float.Lerp(bottomRadius, topRadius, y0 / height);
            var r1 = float.Lerp(bottomRadius, topRadius, y1 / height);
            var bandCol = b == 1 ? bandColor : color;
            for (var s = 0; s < segments; s++)
            {
                var (sin0, cos0) = MathF.SinCos(MathF.Tau * s / segments);
                var (sin1, cos1) = MathF.SinCos(MathF.Tau * (s + 1) / segments);
                var a0 = Vector3.Transform(new Vector3(cos0 * r0, y0, sin0 * r0), transform);
                var a1 = Vector3.Transform(new Vector3(cos1 * r0, y0, sin1 * r0), transform);
                var b0 = Vector3.Transform(new Vector3(cos0 * r1, y1, sin0 * r1), transform);
                var b1 = Vector3.Transform(new Vector3(cos1 * r1, y1, sin1 * r1), transform);
                var inside = Vector3.Lerp(axisBottom, axisTop, (y0 + y1) * 0.5f / height);
                AddQuad(a0, a1, b1, b0, inside, bandCol);
                if (b == 2)
                {
                    AddTriangle(axisTop, b0, b1, axisBottom, color);
                }
            }
        }
    }

    /// <summary>Two triangles over a planar quad (corners in order around it).</summary>
    public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside, Vector3 color)
    {
        AddTriangle(a, b, c, inside, color);
        AddTriangle(a, c, d, inside, color);
    }

    /// <summary>One triangle, flipped if needed so its normal points away from <paramref name="inside"/>.</summary>
    public void AddTriangle(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 inside, Vector3 color)
    {
        var normal = Vector3.Normalize(Vector3.Cross(p1 - p0, p2 - p0));
        if (Vector3.Dot(normal, ((p0 + p1 + p2) / 3f) - inside) < 0f)
        {
            (p1, p2) = (p2, p1);
            normal = -normal;
        }

        var n = PackNormal(normal);
        var col = VertexPacking.PackUnorm(color, Alpha);
        _vertices[Count++] = new PropVertex { Position = p0, Normal = n, Color = col };
        _vertices[Count++] = new PropVertex { Position = p1, Normal = n, Color = col };
        _vertices[Count++] = new PropVertex { Position = p2, Normal = n, Color = col };
    }

    /// <summary>Triangle on a sphere around <paramref name="center"/>: radial normal per vertex.</summary>
    private void AddSmoothTriangle(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 center, Vector3 color)
    {
        if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), ((p0 + p1 + p2) / 3f) - center) < 0f)
        {
            (p1, p2) = (p2, p1);
        }

        var col = VertexPacking.PackUnorm(color, Alpha);
        _vertices[Count++] = new PropVertex { Position = p0, Normal = PackNormal(Vector3.Normalize(p0 - center)), Color = col };
        _vertices[Count++] = new PropVertex { Position = p1, Normal = PackNormal(Vector3.Normalize(p1 - center)), Color = col };
        _vertices[Count++] = new PropVertex { Position = p2, Normal = PackNormal(Vector3.Normalize(p2 - center)), Color = col };
    }

    private readonly uint PackNormal(Vector3 n) => VertexPacking.PackSnorm(n) | (Emissive ? 0x7F000000u : 0u);

    private static Vector3 Perpendicular(Vector3 direction) =>
        Vector3.Normalize(Vector3.Cross(direction, MathF.Abs(direction.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));

    /// <summary>Points of a circle of <paramref name="radius"/> around <paramref name="center"/>, perpendicular to <paramref name="tangent"/>, counter-clockwise about it.</summary>
    private static void Ring(Vector3 center, Vector3 tangent, Vector3 u, float radius, Span<Vector3> ring)
    {
        var v = Vector3.Cross(tangent, u);
        for (var k = 0; k < ring.Length; k++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * k / ring.Length);
            ring[k] = center + (((u * cos) + (v * sin)) * radius);
        }
    }

    /// <summary>Quad between two rings; each vertex's normal points away from its ring's centre.</summary>
    private void SmoothQuad(Vector3 a0, Vector3 a1, Vector3 b1, Vector3 b0, Vector3 centerA, Vector3 centerB, uint color)
    {
        var na0 = PackNormal(Vector3.Normalize(a0 - centerA));
        var na1 = PackNormal(Vector3.Normalize(a1 - centerA));
        var nb0 = PackNormal(Vector3.Normalize(b0 - centerB));
        var nb1 = PackNormal(Vector3.Normalize(b1 - centerB));
        _vertices[Count++] = new PropVertex { Position = a0, Normal = na0, Color = color };
        _vertices[Count++] = new PropVertex { Position = a1, Normal = na1, Color = color };
        _vertices[Count++] = new PropVertex { Position = b1, Normal = nb1, Color = color };
        _vertices[Count++] = new PropVertex { Position = a0, Normal = na0, Color = color };
        _vertices[Count++] = new PropVertex { Position = b1, Normal = nb1, Color = color };
        _vertices[Count++] = new PropVertex { Position = b0, Normal = nb0, Color = color };
    }

    private static Vector3 Spherical(float latitude, float longitude) =>
        new(MathF.Sin(latitude) * MathF.Cos(longitude), MathF.Cos(latitude), MathF.Sin(latitude) * MathF.Sin(longitude));
}
