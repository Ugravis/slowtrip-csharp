using System.Numerics;
using System.Runtime.InteropServices;

namespace Slowtrip.Sim.Courses;

/// <summary>
/// Vertex of a <see cref="CourseMesh"/>, in world space. <see cref="Color"/> is linear RGB albedo;
/// <see cref="Grid"/>: the surface shows a 1 m grid, like the Lab floor.
/// </summary>
public readonly record struct CourseVertex(Vector3 Position, Vector3 Normal, Vector3 Color, bool Grid);

/// <summary>
/// Indexed triangle mesh of course geometry (obstacles, painted markings), in world space. Every
/// triangle is wound counter-clockwise seen from its front: the face a wheel ray or the camera
/// sees. Built once when a map loads: allocates, never touched per frame.
/// </summary>
public sealed class CourseMesh
{
    /// <summary>
    /// Heights below this, in meters, are pushed down so the surface plunges into the ground (to
    /// <see cref="Sink"/> below it) instead of lying on it: a face flush with the floor would flicker
    /// against it (z-fighting). Obstacles thus end by diving into the floor.
    /// </summary>
    public const float Emerge = 0.02f;

    /// <summary>Depth of plunging surfaces and of the walls' feet below the ground, in meters.</summary>
    public const float Sink = 0.05f;

    private readonly List<CourseVertex> _vertices = [];
    private readonly List<int> _indices = [];

    public ReadOnlySpan<CourseVertex> Vertices => CollectionsMarshal.AsSpan(_vertices);

    /// <summary>Three per triangle, into <see cref="Vertices"/>.</summary>
    public ReadOnlySpan<int> Indices => CollectionsMarshal.AsSpan(_indices);

    public int VertexCount => _vertices.Count;

    public int TriangleCount => _indices.Count / 3;

    /// <summary>Whether surfaces added next show the grid. Rocks and wood never do.</summary>
    public bool Grid { get; set; } = true;

    public int AddVertex(Vector3 position, Vector3 normal, Vector3 color)
    {
        _vertices.Add(new CourseVertex(position, normal, color, Grid));
        return _vertices.Count - 1;
    }

    /// <summary>Triangle over existing vertices, flipped if needed so its front faces <paramref name="outward"/>.</summary>
    public void AddTriangle(int a, int b, int c, Vector3 outward)
    {
        var pa = _vertices[a].Position;
        var normal = Vector3.Cross(_vertices[b].Position - pa, _vertices[c].Position - pa);
        if (Vector3.Dot(normal, outward) < 0f)
        {
            (b, c) = (c, b);
        }

        _indices.Add(a);
        _indices.Add(b);
        _indices.Add(c);
    }

    /// <summary>Flat triangle with its own vertices, its front facing <paramref name="outward"/>.</summary>
    public void AddFace(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Vector3 color)
    {
        var normal = Vector3.Cross(b - a, c - a);
        var length = normal.Length();
        if (length < 1e-9f)
        {
            return; // Degenerate: nothing to see or hit.
        }

        normal /= length;
        if (Vector3.Dot(normal, outward) < 0f)
        {
            (b, c) = (c, b);
            normal = -normal;
        }

        var i = _vertices.Count;
        _vertices.Add(new CourseVertex(a, normal, color, Grid));
        _vertices.Add(new CourseVertex(b, normal, color, Grid));
        _vertices.Add(new CourseVertex(c, normal, color, Grid));
        _indices.Add(i);
        _indices.Add(i + 1);
        _indices.Add(i + 2);
    }

    /// <summary>Flat planar quad, corners in order around it, front facing <paramref name="outward"/>.</summary>
    public void AddFace(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Vector3 color)
    {
        AddFace(a, b, c, outward, color);
        AddFace(a, c, d, outward, color);
    }

    /// <summary>Oriented box: <paramref name="axes"/> rows are its unit X, Y, Z directions.</summary>
    public void AddBox(Vector3 center, in Matrix4x4 axes, Vector3 halfExtents, Vector3 color)
    {
        var x = new Vector3(axes.M11, axes.M12, axes.M13) * halfExtents.X;
        var y = new Vector3(axes.M21, axes.M22, axes.M23) * halfExtents.Y;
        var z = new Vector3(axes.M31, axes.M32, axes.M33) * halfExtents.Z;
        Span<Vector3> c = stackalloc Vector3[8];
        for (var i = 0; i < 8; i++)
        {
            c[i] = center + ((i & 1) == 0 ? -x : x) + ((i & 2) == 0 ? -y : y) + ((i & 4) == 0 ? -z : z);
        }

        AddFace(c[0], c[2], c[6], c[4], -x, color);
        AddFace(c[1], c[3], c[7], c[5], x, color);
        AddFace(c[0], c[1], c[5], c[4], -y, color);
        AddFace(c[2], c[3], c[7], c[6], y, color);
        AddFace(c[0], c[1], c[3], c[2], -z, color);
        AddFace(c[4], c[5], c[7], c[6], z, color);
    }

    /// <summary>
    /// Closed cylinder from <paramref name="a"/> to <paramref name="b"/>: smooth side, flat caps.
    /// </summary>
    public void AddCylinder(Vector3 a, Vector3 b, float radius, int segments, Vector3 sideColor, Vector3 capColor)
    {
        var axis = b - a;
        if (axis.LengthSquared() < 1e-8f)
        {
            return;
        }

        var grid = Grid;
        Grid = false;
        var t = Vector3.Normalize(axis);
        var u = Vector3.Normalize(Vector3.Cross(t, MathF.Abs(t.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        var v = Vector3.Cross(t, u);
        var first = _vertices.Count;
        for (var s = 0; s < segments; s++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * s / segments);
            var n = (u * cos) + (v * sin);
            AddVertex(a + (n * radius), n, sideColor);
            AddVertex(b + (n * radius), n, sideColor);
        }

        for (var s = 0; s < segments; s++)
        {
            var i0 = first + (2 * s);
            var i1 = first + (2 * ((s + 1) % segments));
            var outward = _vertices[i0].Normal + _vertices[i1].Normal;
            AddTriangle(i0, i1, i1 + 1, outward);
            AddTriangle(i0, i1 + 1, i0 + 1, outward);
        }

        for (var s = 0; s < segments; s++)
        {
            var p0 = _vertices[first + (2 * s)].Position;
            var p1 = _vertices[first + (2 * ((s + 1) % segments))].Position;
            AddFace(a, p0, p1, -t, capColor);
            AddFace(b, p1 + axis, p0 + axis, t, capColor);
        }

        Grid = grid;
    }

    /// <summary>
    /// Faceted rock: a once-subdivided icosahedron with every vertex pushed in or out at random
    /// (seeded), scaled by <paramref name="radii"/> and turned by <paramref name="yaw"/>. Flat shaded.
    /// </summary>
    public void AddRock(Vector3 center, Vector3 radii, float yaw, ulong seed, Vector3 color)
    {
        var template = RockTemplate.Vertices;
        Span<Vector3> points = stackalloc Vector3[template.Length];
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
        for (var i = 0; i < template.Length; i++)
        {
            var bump = 1f + (0.22f * Noise.LatticeHash.SignedUnit(Noise.LatticeHash.Hash(seed, i, 0, 0x50C4u)));
            points[i] = center + Vector3.Transform(template[i] * radii * bump, rotation);
        }

        var grid = Grid;
        Grid = false;
        var tone = 1f + (0.12f * Noise.LatticeHash.SignedUnit(Noise.LatticeHash.Hash(seed, -1, 0, 0x70E5u)));
        var faces = RockTemplate.Faces;
        for (var f = 0; f < faces.Length; f += 3)
        {
            var a = points[faces[f]];
            var b = points[faces[f + 1]];
            var c = points[faces[f + 2]];
            AddFace(a, b, c, ((a + b + c) / 3f) - center, color * tone);
        }

        Grid = grid;
    }

    /// <summary>
    /// Smooth height surface over a rectangle of <paramref name="frame"/>: <paramref name="cellsU"/> by
    /// <paramref name="cellsV"/> cells, heights from <paramref name="height"/>(u, v), normals averaged.
    /// Borders standing above the ground get vertical skirts down to it, so the solid is closed from the side.
    /// </summary>
    public void AddHeightGrid(in CourseFrame frame, float u0, float u1, float v0, float v1, int cellsU, int cellsV,
        Func<float, float, float> height, Vector3 color, Func<float, float, float, Vector3>? colorAt = null)
    {
        var first = _vertices.Count;
        var firstIndex = _indices.Count;
        var columns = cellsU + 1;
        for (var j = 0; j <= cellsV; j++)
        {
            var v = v0 + ((v1 - v0) * j / cellsV);
            for (var i = 0; i <= cellsU; i++)
            {
                var u = u0 + ((u1 - u0) * i / cellsU);
                var h = Plunge(height(u, v));
                AddVertex(frame.Point(u, v, h), Vector3.Zero, colorAt?.Invoke(u, v, h) ?? color);
            }
        }

        for (var j = 0; j < cellsV; j++)
        {
            for (var i = 0; i < cellsU; i++)
            {
                var a = first + (j * columns) + i;
                var b = a + 1;
                var c = a + columns;
                var d = c + 1;
                AddTriangle(a, b, d, Vector3.UnitY);
                AddTriangle(a, d, c, Vector3.UnitY);
            }
        }

        SmoothNormals(first, firstIndex);

        // Skirts on the four borders.
        Span<int> border = stackalloc int[2];
        for (var side = 0; side < 4; side++)
        {
            var count = side < 2 ? columns : cellsV + 1;
            for (var k = 0; k + 1 < count; k++)
            {
                border[0] = BorderIndex(side, k, columns, cellsV);
                border[1] = BorderIndex(side, k + 1, columns, cellsV);
                var p0 = _vertices[first + border[0]].Position;
                var p1 = _vertices[first + border[1]].Position;
                var g0 = p0 with { Y = frame.Ground - Sink };
                var g1 = p1 with { Y = frame.Ground - Sink };
                if (p0.Y <= frame.Ground && p1.Y <= frame.Ground) // Buried.
                {
                    continue;
                }

                var outward = side switch
                {
                    0 => -frame.Direction(0f, 1f, 0f), // v = v0: backwards.
                    1 => frame.Direction(0f, 1f, 0f),
                    2 => frame.Direction(1f, 0f, 0f) * MathF.Sign(u0 - u1), // u = u0.
                    _ => frame.Direction(1f, 0f, 0f) * MathF.Sign(u1 - u0),
                };
                var wallColor = _vertices[first + border[0]].Color * 0.85f;
                AddFace(g0, p0, p1, g1, outward, wallColor);
            }
        }
    }

    /// <summary>
    /// Solid swept across <paramref name="frame"/> from u0 to u1, its top following the
    /// <paramref name="profile"/> points (v, height above ground), with walls down to the ground on
    /// both sides and at raised ends. <paramref name="smooth"/> shares normals between segments.
    /// </summary>
    public void AddProfile(in CourseFrame frame, ReadOnlySpan<Vector2> source, float u0, float u1, Vector3 color, bool smooth)
    {
        Span<Vector2> profile = source.Length <= 1024 ? stackalloc Vector2[source.Length] : new Vector2[source.Length];
        for (var i = 0; i < source.Length; i++)
        {
            profile[i] = source[i] with { Y = Plunge(source[i].Y) };
        }

        var forward = frame.Direction(0f, 1f, 0f);
        var left = frame.Direction(1f, 0f, 0f);
        var lo = MathF.Min(u0, u1);
        var hi = MathF.Max(u0, u1);
        if (smooth)
        {
            var first = _vertices.Count;
            var firstIndex = _indices.Count;
            foreach (var p in profile)
            {
                AddVertex(frame.Point(lo, p.X, p.Y), Vector3.Zero, color);
                AddVertex(frame.Point(hi, p.X, p.Y), Vector3.Zero, color);
            }

            for (var k = 0; k + 1 < profile.Length; k++)
            {
                var a = first + (2 * k);
                var outward = SegmentNormal(frame, profile[k], profile[k + 1]);
                AddTriangle(a, a + 1, a + 3, outward);
                AddTriangle(a, a + 3, a + 2, outward);
            }

            SmoothNormals(first, firstIndex);
        }
        else
        {
            for (var k = 0; k + 1 < profile.Length; k++)
            {
                var p0 = profile[k];
                var p1 = profile[k + 1];
                AddFace(frame.Point(lo, p0.X, p0.Y), frame.Point(hi, p0.X, p0.Y), frame.Point(hi, p1.X, p1.Y), frame.Point(lo, p1.X, p1.Y),
                    SegmentNormal(frame, p0, p1), color);
            }
        }

        var wall = color * 0.85f;
        for (var k = 0; k + 1 < profile.Length; k++)
        {
            var p0 = profile[k];
            var p1 = profile[k + 1];
            if (p0.Y <= 0f && p1.Y <= 0f) // Buried.
            {
                continue;
            }

            AddFace(frame.Point(lo, p0.X, -Sink), frame.Point(lo, p0.X, p0.Y), frame.Point(lo, p1.X, p1.Y), frame.Point(lo, p1.X, -Sink), -left, wall);
            AddFace(frame.Point(hi, p0.X, -Sink), frame.Point(hi, p0.X, p0.Y), frame.Point(hi, p1.X, p1.Y), frame.Point(hi, p1.X, -Sink), left, wall);
        }

        var start = profile[0];
        var end = profile[^1];
        if (start.Y > 0f)
        {
            AddFace(frame.Point(lo, start.X, -Sink), frame.Point(hi, start.X, -Sink), frame.Point(hi, start.X, start.Y), frame.Point(lo, start.X, start.Y), -forward, wall);
        }

        if (end.Y > 0f)
        {
            AddFace(frame.Point(lo, end.X, -Sink), frame.Point(hi, end.X, -Sink), frame.Point(hi, end.X, end.Y), frame.Point(lo, end.X, end.Y), forward, wall);
        }
    }

    /// <summary>Flat horizontal quad at <paramref name="height"/>, corners in world XZ, facing up.</summary>
    public void AddGroundQuad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float height, Vector3 color) =>
        AddFace(new Vector3(a.X, height, a.Y), new Vector3(b.X, height, b.Y), new Vector3(c.X, height, c.Y), new Vector3(d.X, height, d.Y), Vector3.UnitY, color);

    /// <summary>
    /// Height as built: unchanged from <see cref="Emerge"/> up; below, stretched down to
    /// -<see cref="Sink"/> at 0, so the surface crosses the floor at an angle instead of lying on it.
    /// </summary>
    public static float Plunge(float height) =>
        height >= Emerge ? height : -Sink + (MathF.Max(height, 0f) / Emerge * (Emerge + Sink));

    /// <summary>Recomputes normals of vertices from <paramref name="firstVertex"/> on, from the triangles from <paramref name="firstIndex"/> on.</summary>
    private void SmoothNormals(int firstVertex, int firstIndex)
    {
        var count = _vertices.Count - firstVertex;
        var sums = new Vector3[count];
        for (var k = firstIndex; k < _indices.Count; k += 3)
        {
            var a = _indices[k];
            var b = _indices[k + 1];
            var c = _indices[k + 2];
            var pa = _vertices[a].Position;
            var n = Vector3.Cross(_vertices[b].Position - pa, _vertices[c].Position - pa); // Area-weighted.
            sums[a - firstVertex] += n;
            sums[b - firstVertex] += n;
            sums[c - firstVertex] += n;
        }

        for (var i = 0; i < count; i++)
        {
            var n = sums[i].LengthSquared() > 1e-12f ? Vector3.Normalize(sums[i]) : Vector3.UnitY;
            _vertices[firstVertex + i] = _vertices[firstVertex + i] with { Normal = n };
        }
    }

    /// <summary>Up-facing normal of a profile segment, in world space.</summary>
    private static Vector3 SegmentNormal(in CourseFrame frame, Vector2 p0, Vector2 p1)
    {
        var d = p1 - p0;
        return frame.Direction(0f, -d.Y, d.X); // (v, h) segment rotated a quarter turn up.
    }

    /// <summary>Grid index of the k-th vertex along a border: 0 v-start, 1 v-end, 2 u-start, 3 u-end.</summary>
    private static int BorderIndex(int side, int k, int columns, int cellsV) => side switch
    {
        0 => k,
        1 => (cellsV * columns) + k,
        2 => k * columns,
        _ => (k * columns) + columns - 1,
    };

    /// <summary>Unit icosahedron subdivided once: 42 vertices, 80 faces.</summary>
    private static class RockTemplate
    {
        public static readonly Vector3[] Vertices;
        public static readonly int[] Faces;

        static RockTemplate()
        {
            var t = (1f + MathF.Sqrt(5f)) / 2f;
            var vertices = new List<Vector3>
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
                new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
                new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
            };
            for (var i = 0; i < vertices.Count; i++)
            {
                vertices[i] = Vector3.Normalize(vertices[i]);
            }

            int[] faces =
            [
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            ];
            var midpoints = new Dictionary<(int, int), int>();
            var subdivided = new List<int>(faces.Length * 4);
            for (var f = 0; f < faces.Length; f += 3)
            {
                var a = faces[f];
                var b = faces[f + 1];
                var c = faces[f + 2];
                var ab = Midpoint(a, b);
                var bc = Midpoint(b, c);
                var ca = Midpoint(c, a);
                subdivided.AddRange([a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca]);
            }

            Vertices = [.. vertices];
            Faces = [.. subdivided];

            int Midpoint(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                if (!midpoints.TryGetValue(key, out var index))
                {
                    index = vertices.Count;
                    vertices.Add(Vector3.Normalize(vertices[a] + vertices[b]));
                    midpoints.Add(key, index);
                }

                return index;
            }
        }
    }
}
