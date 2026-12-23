using System.Numerics;
using System.Runtime.InteropServices;
using Slowtrip.Render.Props;

namespace Slowtrip.Render.Holograms;

/// <summary>Corner of a face, in vehicle space.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct HologramVertex
{
    public Vector3 Position;
    public uint Normal; // Signed normalized bytes (BYTE4_NORM).
    public uint Part;

    public static readonly unsafe uint Size = (uint)sizeof(HologramVertex);
}

/// <summary>One line, in vehicle space: one instance of the line shader.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct HologramLine
{
    public Vector3 Start;
    public uint Meta; // Part, 1 if dashed, brightness: one byte each.
    public Vector3 End;

    public static readonly unsafe uint Size = (uint)sizeof(HologramLine);
}

/// <summary>
/// Faces and lines of a hologram, part by part. Solid geometry comes from a <see cref="PropMeshBuilder"/>: its
/// lines are found from its faces, where they meet at an angle or end; smooth surfaces have none. Reusable: allocates only to grow.
/// </summary>
public sealed class HologramMesh
{
    /// <summary>Faces whose normals are closer than this (cosine) make one smooth surface.</summary>
    private const float SmoothCosine = 0.95f;

    private const float WeldStep = 0.0005f; // m: corners closer than this are the same one.

    private readonly List<HologramVertex> _faces = [];
    private readonly List<HologramLine> _lines = [];
    private readonly Dictionary<(ulong, ulong), Edge> _edges = [];

    private struct Edge
    {
        public Vector3 A;
        public Vector3 B;
        public Vector3 NormalA; // Of the first face, at each end.
        public Vector3 NormalB;
        public bool Smooth;
    }

    public ReadOnlySpan<HologramVertex> Faces => CollectionsMarshal.AsSpan(_faces);

    public ReadOnlySpan<HologramLine> Lines => CollectionsMarshal.AsSpan(_lines);

    public void Clear()
    {
        _faces.Clear();
        _lines.Clear();
    }

    /// <summary>Faces of <paramref name="part"/>, and the lines where they meet.</summary>
    /// <param name="brightness">Of those lines, 0 for none.</param>
    /// <param name="shortest">Shorter lines than this are left out, m: many small faces close together would make a blaze.</param>
    /// <param name="only">Only the vertices of this packed colour.</param>
    /// <param name="without">All but the vertices of these packed colours.</param>
    public void AddSolid(int part, ReadOnlySpan<PropVertex> triangles, float brightness = 1f, bool dashed = false, float shortest = 0f, uint? only = null, ReadOnlySpan<uint> without = default)
    {
        _edges.Clear();
        for (var i = 0; i + 2 < triangles.Length; i += 3)
        {
            if ((only is { } wanted && triangles[i].Color != wanted) || without.Contains(triangles[i].Color))
            {
                continue;
            }

            for (var k = 0; k < 3; k++)
            {
                ref readonly var v = ref triangles[i + k];
                _faces.Add(new HologramVertex { Position = v.Position, Normal = v.Normal & 0xFFFFFFu, Part = (uint)part });
                AddEdge(v, triangles[i + ((k + 1) % 3)]);
            }
        }

        foreach (var edge in _edges.Values)
        {
            if (!edge.Smooth && brightness > 0f && Vector3.DistanceSquared(edge.A, edge.B) >= shortest * shortest)
            {
                AddLine(part, edge.A, edge.B, brightness, dashed);
            }
        }
    }

    /// <summary>A beam of light: a cone of oval section with no lines, that fades out along its length.</summary>
    /// <param name="right">Half width at the start, with the direction it widens to...</param>
    /// <param name="up">...and half height.</param>
    /// <param name="spread">Half width and half height at the far end.</param>
    public void AddBeam(int part, Vector3 from, Vector3 to, Vector3 right, Vector3 up, Vector2 spread)
    {
        const int Sides = 24;
        const int Rings = 6;
        var along = to - from;
        for (var i = 0; i < Rings; i++)
        {
            for (var k = 0; k < Sides; k++)
            {
                AddFace(Corner(i, k), Corner(i, k + 1), Corner(i + 1, k + 1));
                AddFace(Corner(i, k), Corner(i + 1, k + 1), Corner(i + 1, k));
            }
        }

        (Vector3 At, Vector3 Normal, float Share) Corner(int ring, int side)
        {
            var share = (float)ring / Rings;
            var (sin, cos) = MathF.SinCos(MathF.Tau * side / Sides);
            var width = float.Lerp(right.Length(), spread.X, share);
            var height = float.Lerp(up.Length(), spread.Y, share);
            var (x, y) = (Vector3.Normalize(right), Vector3.Normalize(up));
            return (from + (along * share) + (x * width * cos) + (y * height * sin), Vector3.Normalize((x * height * cos) + (y * width * sin)), share);
        }

        void AddFace((Vector3 At, Vector3 Normal, float Share) a, (Vector3 At, Vector3 Normal, float Share) b, (Vector3 At, Vector3 Normal, float Share) c)
        {
            foreach (var (at, normal, share) in (ReadOnlySpan<(Vector3, Vector3, float)>)[a, b, c])
            {
                _faces.Add(new HologramVertex { Position = at, Normal = (VertexPacking.PackSnorm(normal) & 0xFFFFFFu) | ((uint)MathF.Round(share * 127f) << 24), Part = (uint)part });
            }
        }
    }

    /// <summary>Soft disc of radius 1 facing +Z, bright in the middle, nothing at the edge.</summary>
    public void AddDisc(int part)
    {
        const int Sides = 12;
        const float Middle = 0.5f; // Radius of a ring half as bright, for a smooth fall.
        const float MiddleFade = 0.293f; // The light goes with the square of what is left.
        var normal = VertexPacking.PackSnorm(Vector3.UnitZ) & 0xFFFFFFu;
        for (var i = 0; i < Sides; i++)
        {
            Add(0f, 0, 0f);
            Add(Middle, i, MiddleFade);
            Add(Middle, i + 1, MiddleFade);
            Add(Middle, i, MiddleFade);
            Add(1f, i, 1f);
            Add(1f, i + 1, 1f);
            Add(Middle, i, MiddleFade);
            Add(1f, i + 1, 1f);
            Add(Middle, i + 1, MiddleFade);
        }

        void Add(float radius, int side, float fade)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * side / Sides);
            _faces.Add(new HologramVertex { Position = new Vector3(cos, sin, 0f) * radius, Normal = normal | ((uint)MathF.Round(fade * 127f) << 24), Part = (uint)part });
        }
    }

    public void AddLine(int part, Vector3 a, Vector3 b, float brightness = 1f, bool dashed = false) =>
        _lines.Add(new HologramLine
        {
            Start = a,
            End = b,
            Meta = (uint)part | (dashed ? 0x100u : 0u) | ((uint)MathF.Round(Math.Clamp(brightness, 0f, 1f) * 255f) << 16),
        });

    /// <summary>Circle of radius <paramref name="radius"/> across <paramref name="axis"/> (unit).</summary>
    public void AddCircle(int part, Vector3 center, Vector3 axis, float radius, int segments, float brightness = 1f)
    {
        var u = Vector3.Normalize(Vector3.Cross(axis, MathF.Abs(axis.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)) * radius;
        var v = Vector3.Cross(axis, u);
        var previous = center + u;
        for (var i = 1; i <= segments; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / segments);
            var next = center + (u * cos) + (v * sin);
            AddLine(part, previous, next, brightness);
            previous = next;
        }
    }

    private void AddEdge(in PropVertex a, in PropVertex b)
    {
        var (ka, kb) = (Key(a.Position), Key(b.Position));
        if (ka == kb)
        {
            return;
        }

        var swapped = ka > kb;
        ref var edge = ref CollectionsMarshal.GetValueRefOrAddDefault(_edges, swapped ? (kb, ka) : (ka, kb), out var met);
        var (na, nb) = swapped ? (Unpack(b.Normal), Unpack(a.Normal)) : (Unpack(a.Normal), Unpack(b.Normal));
        if (met)
        {
            edge.Smooth |= Vector3.Dot(edge.NormalA, na) > SmoothCosine && Vector3.Dot(edge.NormalB, nb) > SmoothCosine;
            return;
        }

        edge = new Edge { A = a.Position, B = b.Position, NormalA = na, NormalB = nb };
    }

    private static ulong Key(Vector3 p)
    {
        return Cell(p.X) | (Cell(p.Y) << 21) | (Cell(p.Z) << 42);

        static ulong Cell(float x) => (ulong)((long)MathF.Round(x / WeldStep) + 0x100000) & 0x1FFFFF;
    }

    private static Vector3 Unpack(uint normal) =>
        new Vector3((sbyte)normal, (sbyte)(normal >> 8), (sbyte)(normal >> 16)) / 127f;
}
