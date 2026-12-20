using System.Numerics;
using System.Runtime.InteropServices;

namespace Slowtrip.Render.Props;

/// <summary>Prop vertex, in world space. Flat faces repeat the face normal on their three vertices.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct PropVertex
{
    public Vector3 Position;

    /// <summary>Normal, xyz as signed normalized bytes (BYTE4_NORM).</summary>
    public uint Normal;

    /// <summary>Face albedo, RGB8 (UBYTE4_NORM).</summary>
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

    public PropMeshBuilder(Span<PropVertex> destination) => _vertices = destination;

    /// <summary>Vertices written so far.</summary>
    public int Count { get; private set; }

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

        var n = VertexPacking.PackSnorm(normal);
        var col = VertexPacking.PackUnorm(color);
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

        var col = VertexPacking.PackUnorm(color);
        _vertices[Count++] = new PropVertex { Position = p0, Normal = VertexPacking.PackSnorm(Vector3.Normalize(p0 - center)), Color = col };
        _vertices[Count++] = new PropVertex { Position = p1, Normal = VertexPacking.PackSnorm(Vector3.Normalize(p1 - center)), Color = col };
        _vertices[Count++] = new PropVertex { Position = p2, Normal = VertexPacking.PackSnorm(Vector3.Normalize(p2 - center)), Color = col };
    }

    private static Vector3 Spherical(float latitude, float longitude) =>
        new(MathF.Sin(latitude) * MathF.Cos(longitude), MathF.Cos(latitude), MathF.Sin(latitude) * MathF.Sin(longitude));
}
