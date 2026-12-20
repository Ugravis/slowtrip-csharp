using System.Numerics;
using System.Runtime.InteropServices;
using Slowtrip.Sim.Noise;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.Render.Terrain;

/// <summary>Flat-shaded terrain vertex: the three vertices of a triangle share its normal and color.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct TerrainVertex
{
    public Vector3 Position;

    /// <summary>Face normal, xyz as signed normalized bytes (BYTE4_NORM).</summary>
    public uint Normal;

    /// <summary>Face albedo, RGBA8 (UBYTE4_NORM).</summary>
    public uint Color;

    public static readonly unsafe uint Size = (uint)sizeof(TerrainVertex);
}

/// <summary>
/// Turns heightfield chunks into flat-shaded, non-indexed triangle lists. Albedo (slope, height,
/// per-face jitter) is baked per face, so the GPU only lights. Allocation-free.
/// </summary>
public static class TerrainMesher
{
    private const float ColorJitter = 0.06f;
    private const float HueJitter = 0.02f;
    private const uint ColorSalt = 0xC0105;

    private static readonly Vector3 GrassLow = new(0.25f, 0.42f, 0.16f);
    private static readonly Vector3 GrassHigh = new(0.42f, 0.46f, 0.24f);
    private static readonly Vector3 Rock = new(0.42f, 0.38f, 0.34f);

    public static int VertexCount(TerrainSettings s) => s.ChunkCells * s.ChunkCells * 6;

    public static void BuildVertices(TerrainMap map, TerrainChunk chunk, Span<TerrainVertex> destination)
    {
        var s = map.Settings;
        var baseX = chunk.ChunkX * s.ChunkCells;
        var baseZ = chunk.ChunkZ * s.ChunkCells;
        var i = 0;

        for (var z = 0; z < s.ChunkCells; z++)
        {
            for (var x = 0; x < s.ChunkCells; x++)
            {
                var gx = baseX + x;
                var gz = baseZ + z;
                var a = map.GetVertex(gx, gz);
                var b = map.GetVertex(gx, gz + 1);
                var c = map.GetVertex(gx + 1, gz);
                var d = map.GetVertex(gx + 1, gz + 1);

                WriteFace(destination, ref i, a, b, c, s.HeightScale, LatticeHash.Hash(s.Seed, gx, gz, ColorSalt));
                WriteFace(destination, ref i, c, b, d, s.HeightScale, LatticeHash.Hash(s.Seed, gx, gz, ColorSalt + 1));
            }
        }
    }

    private static void WriteFace(Span<TerrainVertex> dst, ref int i, Vector3 p0, Vector3 p1, Vector3 p2, float maxHeight, ulong hash)
    {
        var normal = Vector3.Normalize(Vector3.Cross(p1 - p0, p2 - p0));
        var height01 = Math.Clamp((p0.Y + p1.Y + p2.Y) / (3f * maxHeight), 0f, 1f);
        var albedo = FaceAlbedo(normal.Y, height01, hash);

        var packedNormal = PackSnorm(normal);
        var packedColor = PackUnorm(albedo);
        dst[i++] = new TerrainVertex { Position = p0, Normal = packedNormal, Color = packedColor };
        dst[i++] = new TerrainVertex { Position = p1, Normal = packedNormal, Color = packedColor };
        dst[i++] = new TerrainVertex { Position = p2, Normal = packedNormal, Color = packedColor };
    }

    private static Vector3 FaceAlbedo(float normalY, float height01, ulong hash)
    {
        var slope = 1f - normalY;
        var grass = Vector3.Lerp(GrassLow, GrassHigh, height01);
        var rockBlend = SmoothStep(0.25f, 0.45f, slope);
        var albedo = Vector3.Lerp(grass, Rock, rockBlend);

        // Bits 40..63: brightness. Bytes 0..2: slight per-channel hue shift.
        var brightness = 1f + (LatticeHash.SignedUnit(hash, 40) * ColorJitter);
        var hue = new Vector3(SignedByte(hash, 0), SignedByte(hash, 8), SignedByte(hash, 16));
        return albedo * brightness * (Vector3.One + (hue * HueJitter));
    }

    private static float SignedByte(ulong hash, int shift) => (((hash >> shift) & 0xFF) * (2f / 255f)) - 1f;

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        var t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    private static uint PackSnorm(Vector3 n) =>
        (uint)(byte)(sbyte)MathF.Round(n.X * 127f)
        | ((uint)(byte)(sbyte)MathF.Round(n.Y * 127f) << 8)
        | ((uint)(byte)(sbyte)MathF.Round(n.Z * 127f) << 16);

    private static uint PackUnorm(Vector3 c) =>
        (uint)MathF.Round(Math.Clamp(c.X, 0f, 1f) * 255f)
        | ((uint)MathF.Round(Math.Clamp(c.Y, 0f, 1f) * 255f) << 8)
        | ((uint)MathF.Round(Math.Clamp(c.Z, 0f, 1f) * 255f) << 16)
        | (255u << 24);
}
