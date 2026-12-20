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
/// Turns heightfield chunks into flat-shaded, non-indexed triangle lists. Albedo (biome, slope,
/// snow line, shore, per-face jitter) is baked per face, so the GPU only lights. Lakes need no
/// extra geometry: vertices below the water level are lifted onto it, and fully submerged faces
/// become flat water faces. Allocation-free.
/// </summary>
public static class TerrainMesher
{
    private const float ColorJitter = 0.06f;
    private const float WaterColorJitter = 0.015f;
    private const float HueJitter = 0.02f;
    private const uint ColorSalt = 0xC0105;

    /// <summary>Height band above the water level drawn as sand.</summary>
    private const float ShoreHeight = 0.8f;

    /// <summary>Height over which mountain grass fades into bare rock, above the mountain foot.</summary>
    private const float TreeLineBand = 30f;

    private static readonly Vector3 PlainsGrass = new(0.36f, 0.52f, 0.20f);
    private static readonly Vector3 HillsGrass = new(0.26f, 0.42f, 0.17f);
    private static readonly Vector3 Rock = new(0.42f, 0.38f, 0.34f);
    private static readonly Vector3 Snow = new(0.90f, 0.92f, 0.95f);
    private static readonly Vector3 Sand = new(0.68f, 0.62f, 0.44f);
    private static readonly Vector3 Water = new(0.14f, 0.34f, 0.46f);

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
                var biome = chunk.BiomeAt(x, z);

                WriteFace(destination, ref i, a, b, c, biome, s, LatticeHash.Hash(s.Seed, gx, gz, ColorSalt));
                WriteFace(destination, ref i, c, b, d, biome, s, LatticeHash.Hash(s.Seed, gx, gz, ColorSalt + 1));
            }
        }
    }

    private static void WriteFace(Span<TerrainVertex> dst, ref int i, Vector3 p0, Vector3 p1, Vector3 p2, Biome biome, in TerrainSettings s, ulong hash)
    {
        var water = s.Biomes.WaterLevel;
        var submerged = p0.Y <= water && p1.Y <= water && p2.Y <= water;
        p0.Y = MathF.Max(p0.Y, water);
        p1.Y = MathF.Max(p1.Y, water);
        p2.Y = MathF.Max(p2.Y, water);

        var normal = submerged ? Vector3.UnitY : Vector3.Normalize(Vector3.Cross(p1 - p0, p2 - p0));
        var albedo = submerged
            ? Jitter(Water, hash, WaterColorJitter)
            : Jitter(FaceAlbedo(biome, normal.Y, MathF.Min(p0.Y, MathF.Min(p1.Y, p2.Y)), (p0.Y + p1.Y + p2.Y) / 3f, s.Biomes), hash, ColorJitter);

        var packedNormal = PackSnorm(normal);
        var packedColor = PackUnorm(albedo);
        dst[i++] = new TerrainVertex { Position = p0, Normal = packedNormal, Color = packedColor };
        dst[i++] = new TerrainVertex { Position = p1, Normal = packedNormal, Color = packedColor };
        dst[i++] = new TerrainVertex { Position = p2, Normal = packedNormal, Color = packedColor };
    }

    private static Vector3 FaceAlbedo(Biome biome, float normalY, float minHeight, float height, in BiomeSettings b)
    {
        var slope = 1f - normalY;
        if (minHeight <= b.WaterLevel + ShoreHeight && slope < 0.3f)
        {
            return Sand;
        }

        var ground = biome switch
        {
            Biome.Hills => HillsGrass,
            Biome.Mountains => Vector3.Lerp(HillsGrass, Rock, SmoothStep(b.MountainsHeight, b.MountainsHeight + TreeLineBand, height)),
            _ => PlainsGrass,
        };

        var albedo = Vector3.Lerp(ground, Rock, SmoothStep(0.25f, 0.45f, slope));

        // Snow holds on gentle slopes only, so crests show rock.
        var snow = SmoothStep(b.SnowLine - 4f, b.SnowLine + 4f, height) * (1f - SmoothStep(0.45f, 0.6f, slope));
        return Vector3.Lerp(albedo, Snow, snow);
    }

    /// <summary>Bits 40..63: brightness. Bytes 0..2: slight per-channel hue shift.</summary>
    private static Vector3 Jitter(Vector3 albedo, ulong hash, float amount)
    {
        var brightness = 1f + (LatticeHash.SignedUnit(hash, 40) * amount);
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
