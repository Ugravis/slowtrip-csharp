using System.Numerics;
using System.Runtime.InteropServices;
using Slowtrip.Sim.Noise;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.Render.Terrain;

/// <summary>
/// Flat-shaded terrain vertex: the three vertices of a triangle share its normal and color. The
/// spare bytes carry the sample's land biome weights (interpolated by the GPU for smooth biome
/// borders): hills in the normal's w, mountains in the color's alpha.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct TerrainVertex
{
    public Vector3 Position;

    /// <summary>Face normal, xyz as signed normalized bytes (BYTE4_NORM). w: hills weight in [0, 1], -1 on the water surface.</summary>
    public uint Normal;

    /// <summary>Face albedo, RGB8 (UBYTE4_NORM). Alpha: mountains weight.</summary>
    public uint Color;

    public static readonly unsafe uint Size = (uint)sizeof(TerrainVertex);
}

/// <summary>
/// Turns heightfield chunks into flat-shaded, non-indexed triangle lists. Albedo (altitude, slope,
/// snow line, shore, per-face jitter) is baked per face, so the GPU only lights. Colors follow
/// height and slope continuously, never biome labels, so there are no color seams.
/// Each chunk ends with one water quad at the water level (degenerate when the chunk is dry):
/// the depth test cuts it against the terrain, so shorelines follow the true intersection
/// inside faces instead of the grid. Allocation-free.
/// </summary>
public static class TerrainMesher
{
    private const float ColorJitter = 0.05f;
    private const float WaterColorJitter = 0.01f;
    private const float HueJitter = 0.02f;
    private const uint ColorSalt = 0xC0105;
    private const int WaterVertices = 6;

    /// <summary>Normal w byte of water surface vertices: -127, i.e. w = -1. Land uses 0..127.</summary>
    private const byte WaterSurfaceW = 0x81;

    /// <summary>Height above the water level drawn as sand. The fade to grass takes its last quarter.</summary>
    private const float ShoreHeight = 2f;

    /// <summary>Half-height of the grass-to-rock transition around the tree line, in meters.</summary>
    private const float TreeLineFade = 5f;

    /// <summary>
    /// Per-face random offset of the grass/rock thresholds (meters of height, and slope units):
    /// border faces mix both instead of meeting on a clean cut.
    /// </summary>
    private const float TreeLineDither = 4f;
    private const float SlopeDither = 0.035f;

    private static readonly Vector3 LowGrass = new(0.38f, 0.54f, 0.22f);
    private static readonly Vector3 HighGrass = new(0.27f, 0.42f, 0.18f);
    private static readonly Vector3 Rock = new(0.44f, 0.41f, 0.37f);
    private static readonly Vector3 Snow = new(0.90f, 0.92f, 0.95f);
    private static readonly Vector3 Sand = new(0.66f, 0.61f, 0.46f);
    private static readonly Vector3 LakeBed = new(0.36f, 0.34f, 0.26f);
    private static readonly Vector3 Water = new(0.20f, 0.38f, 0.50f);

    public static int VertexCount(TerrainSettings s) => (s.ChunkCells * s.ChunkCells * 6) + WaterVertices;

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

                var ba = chunk.BlendAt(x, z);
                var bb = chunk.BlendAt(x, z + 1);
                var bc = chunk.BlendAt(x + 1, z);
                var bd = chunk.BlendAt(x + 1, z + 1);
                WriteFace(destination, ref i, a, b, c, ba, bb, bc, s, LatticeHash.Hash(s.Seed, gx, gz, ColorSalt));
                WriteFace(destination, ref i, c, b, d, bc, bb, bd, s, LatticeHash.Hash(s.Seed, gx, gz, ColorSalt + 1));
            }
        }

        WriteWater(destination[i..], chunk, s);
    }

    /// <summary>
    /// Water plane over the chunk's nominal square: neighbours tile exactly, and map edges are
    /// straight. Collapsed to a point (culled for free) when no sample lies below the water.
    /// </summary>
    private static void WriteWater(Span<TerrainVertex> dst, TerrainChunk chunk, in TerrainSettings s)
    {
        var level = s.Biomes.WaterLevel;
        var wet = false;
        foreach (var h in chunk.Heights)
        {
            if (h < level)
            {
                wet = true;
                break;
            }
        }

        var size = wet ? s.ChunkWorldSize : 0f;
        var x0 = chunk.ChunkX * s.ChunkWorldSize;
        var z0 = chunk.ChunkZ * s.ChunkWorldSize;
        var a = new Vector3(x0, level, z0);
        var b = new Vector3(x0, level, z0 + size);
        var c = new Vector3(x0 + size, level, z0);
        var d = new Vector3(x0 + size, level, z0 + size);

        var normal = PackSnorm(Vector3.UnitY) | ((uint)WaterSurfaceW << 24);
        var color = PackUnorm(Jitter(Water, LatticeHash.Hash(s.Seed, chunk.ChunkX, chunk.ChunkZ, ColorSalt + 2), WaterColorJitter));
        dst[0] = new TerrainVertex { Position = a, Normal = normal, Color = color };
        dst[1] = new TerrainVertex { Position = b, Normal = normal, Color = color };
        dst[2] = new TerrainVertex { Position = c, Normal = normal, Color = color };
        dst[3] = new TerrainVertex { Position = c, Normal = normal, Color = color };
        dst[4] = new TerrainVertex { Position = b, Normal = normal, Color = color };
        dst[5] = new TerrainVertex { Position = d, Normal = normal, Color = color };
    }

    private static void WriteFace(
        Span<TerrainVertex> dst, ref int i, Vector3 p0, Vector3 p1, Vector3 p2, LandBlend b0, LandBlend b1, LandBlend b2, in TerrainSettings s, ulong hash)
    {
        var normal = Vector3.Normalize(Vector3.Cross(p1 - p0, p2 - p0));
        var albedo = Jitter(FaceAlbedo(normal.Y, (p0.Y + p1.Y + p2.Y) / 3f, s.Biomes, Dither(hash)), hash, ColorJitter);

        var packedNormal = PackSnorm(normal);
        var packedColor = PackUnorm(albedo) & 0x00FFFFFFu;
        dst[i++] = Vertex(p0, packedNormal, packedColor, b0);
        dst[i++] = Vertex(p1, packedNormal, packedColor, b1);
        dst[i++] = Vertex(p2, packedNormal, packedColor, b2);
    }

    /// <summary>Hills weight to 0..127 (SNORM w), mountains weight to 0..255 (UNORM alpha).</summary>
    private static TerrainVertex Vertex(Vector3 position, uint normal, uint color, LandBlend blend) => new()
    {
        Position = position,
        Normal = normal | ((uint)(((blend.Hills * 127) + 127) / 255) << 24),
        Color = color | ((uint)blend.Mountains << 24),
    };

    /// <param name="dither">Per-face random value in [-1, 1].</param>
    private static Vector3 FaceAlbedo(float normalY, float height, in BiomeSettings b, float dither)
    {
        var slope = 1f - normalY;
        var rockSlope = slope + (dither * SlopeDither);
        var grass = Vector3.Lerp(LowGrass, HighGrass, SmoothStep(b.PlainsHeight, b.HillsHeight + b.HillsRelief, height));
        var treeLine = b.TreeLine + (b.FlatTreeLineBonus * (1f - SmoothStep(0.03f, 0.2f, slope))) + (dither * TreeLineDither);
        var ground = Vector3.Lerp(grass, Rock, SmoothStep(treeLine - TreeLineFade, treeLine + TreeLineFade, height));
        var albedo = Vector3.Lerp(ground, Rock, SmoothStep(0.36f, 0.48f, rockSlope));

        // Banks: lake bed under water, sand fading into grass just above it.
        var shore = 1f - SmoothStep(b.WaterLevel + (ShoreHeight * 0.75f), b.WaterLevel + ShoreHeight, height);
        albedo = Vector3.Lerp(albedo, Sand, shore * (1f - SmoothStep(0.25f, 0.4f, slope)));
        albedo = Vector3.Lerp(albedo, LakeBed, SmoothStep(b.WaterLevel, b.WaterLevel - 1.5f, height));

        // Snow holds on gentle slopes only, so crests show rock.
        var snow = SmoothStep(b.SnowLine - 6f, b.SnowLine + 6f, height) * (1f - SmoothStep(0.4f, 0.55f, slope));
        return Vector3.Lerp(albedo, Snow, snow);
    }

    /// <summary>Bits 40..63: brightness. Bytes 0..2: slight per-channel hue shift.</summary>
    private static Vector3 Jitter(Vector3 albedo, ulong hash, float amount)
    {
        var brightness = 1f + (LatticeHash.SignedUnit(hash, 40) * amount);
        var hue = new Vector3(SignedByte(hash, 0), SignedByte(hash, 8), SignedByte(hash, 16));
        return albedo * brightness * (Vector3.One + (hue * HueJitter));
    }
    /// <summary>Bits 24..39, unused by <see cref="Jitter"/>, to [-1, 1].</summary>
    private static float Dither(ulong hash) => (((hash >> 24) & 0xFFFF) * (2f / 65535f)) - 1f;

    private static float SignedByte(ulong hash, int shift) => (((hash >> shift) & 0xFF) * (2f / 255f)) - 1f;

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        var t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    /// <summary>xyz to signed bytes; the w byte is left 0.</summary>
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
