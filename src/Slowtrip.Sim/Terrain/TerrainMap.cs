using System.Numerics;

namespace Slowtrip.Sim.Terrain;

/// <summary>Bounded grid of heightfield chunks. World origin at the map's (0, 0) corner, Y up.</summary>
public sealed class TerrainMap
{
    private readonly TerrainChunk[] _chunks;

    public TerrainMap(TerrainSettings settings)
    {
        Validate(settings);
        Settings = settings;
        _chunks = new TerrainChunk[settings.ChunksX * settings.ChunksZ];
        for (var z = 0; z < settings.ChunksZ; z++)
        {
            for (var x = 0; x < settings.ChunksX; x++)
            {
                _chunks[(z * settings.ChunksX) + x] = new TerrainChunk(x, z, settings.SamplesPerSide);
            }
        }
    }

    public TerrainSettings Settings { get; private set; }

    public ReadOnlySpan<TerrainChunk> Chunks => _chunks;

    /// <summary>Lowest stored height, updated by the generator.</summary>
    public float MinHeight { get; private set; }

    /// <summary>Where the ground ends, as last generated.</summary>
    public MapBounds Bounds => new(Vector2.Zero, new Vector2(Settings.WorldSizeX, Settings.WorldSizeZ), MinHeight);

    /// <summary>Highest stored height, updated by the generator.</summary>
    public float MaxHeight { get; private set; }

    public TerrainChunk GetChunk(int chunkX, int chunkZ) => _chunks[(chunkZ * Settings.ChunksX) + chunkX];

    /// <summary>
    /// Swaps in new generation parameters over the same chunk grid. Callers then refill every chunk.
    /// Chunks, their buffers and their versions are kept, so renderers update in place.
    /// </summary>
    internal void Reconfigure(TerrainSettings settings)
    {
        if (!settings.SameLayout(Settings))
        {
            throw new ArgumentException("Chunk layout differs: build a new map instead.", nameof(settings));
        }

        Validate(settings);
        Settings = settings;
    }

    /// <summary>Recomputes <see cref="MinHeight"/> and <see cref="MaxHeight"/> from every chunk.</summary>
    internal void UpdateHeightRange()
    {
        var min = float.MaxValue;
        var max = float.MinValue;
        foreach (var chunk in _chunks)
        {
            foreach (var h in chunk.Heights)
            {
                min = MathF.Min(min, h);
                max = MathF.Max(max, h);
            }
        }

        (MinHeight, MaxHeight) = (min, max);
    }

    private static void Validate(in TerrainSettings settings)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.ChunkCells, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.ChunksX, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.ChunksZ, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(settings.CellSize, 0f);
        ArgumentOutOfRangeException.ThrowIfNegative(settings.Jitter);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(settings.Jitter, 0.5f); // Keeps cells convex.
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.Octaves, 1);
    }

    /// <summary>Height at a global sample index, clamped to the map bounds.</summary>
    public float GetSample(int sampleX, int sampleZ)
    {
        var cells = Settings.ChunkCells;
        sampleX = Math.Clamp(sampleX, 0, Settings.ChunksX * cells);
        sampleZ = Math.Clamp(sampleZ, 0, Settings.ChunksZ * cells);

        // The last sample of the map belongs to the last chunk's border.
        var cx = Math.Min(sampleX / cells, Settings.ChunksX - 1);
        var cz = Math.Min(sampleZ / cells, Settings.ChunksZ - 1);
        return GetChunk(cx, cz)[sampleX - (cx * cells), sampleZ - (cz * cells)];
    }

    /// <summary>Dominant biome at a global sample index, clamped to the map bounds.</summary>
    public Biome GetBiome(int sampleX, int sampleZ)
    {
        var cells = Settings.ChunkCells;
        sampleX = Math.Clamp(sampleX, 0, Settings.ChunksX * cells);
        sampleZ = Math.Clamp(sampleZ, 0, Settings.ChunksZ * cells);
        var cx = Math.Min(sampleX / cells, Settings.ChunksX - 1);
        var cz = Math.Min(sampleZ / cells, Settings.ChunksZ - 1);
        return GetChunk(cx, cz).BiomeAt(sampleX - (cx * cells), sampleZ - (cz * cells));
    }

    /// <summary>Biome of the sample nearest to a world position (ignoring jitter), clamped to the map.</summary>
    public Biome BiomeAt(float worldX, float worldZ) =>
        GetBiome((int)MathF.Round(worldX / Settings.CellSize), (int)MathF.Round(worldZ / Settings.CellSize));

    /// <summary>World position of a global sample: jittered XZ, stored height.</summary>
    public Vector3 GetVertex(int sampleX, int sampleZ)
    {
        sampleX = Math.Clamp(sampleX, 0, Settings.SamplesX - 1);
        sampleZ = Math.Clamp(sampleZ, 0, Settings.SamplesZ - 1);
        var xz = TerrainLattice.VertexXZ(Settings, sampleX, sampleZ);
        return new Vector3(xz.X, GetSample(sampleX, sampleZ), xz.Y);
    }

    /// <summary>
    /// Height of the triangulated surface at a world position, clamped to the map bounds.
    /// Jitter stays below half a cell, so the containing triangle lies in the regular cell
    /// under the point or one of its eight neighbours.
    /// </summary>
    public float SampleHeight(float worldX, float worldZ)
    {
        var s = Settings;
        var p = new Vector2(Math.Clamp(worldX, 0f, s.WorldSizeX), Math.Clamp(worldZ, 0f, s.WorldSizeZ));
        var cx = Math.Clamp((int)(p.X / s.CellSize), 0, s.SamplesX - 2);
        var cz = Math.Clamp((int)(p.Y / s.CellSize), 0, s.SamplesZ - 2);

        if (TryCellHeight(p, cx, cz, out var height))
        {
            return height;
        }

        for (var dz = -1; dz <= 1; dz++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                var x = cx + dx;
                var z = cz + dz;
                if ((dx != 0 || dz != 0) && x >= 0 && z >= 0 && x < s.SamplesX - 1 && z < s.SamplesZ - 1
                    && TryCellHeight(p, x, z, out height))
                {
                    return height;
                }
            }
        }

        return GetSample(cx, cz); // Unreachable while jitter < 0.5; float-edge fallback.
    }

    private bool TryCellHeight(Vector2 p, int cellX, int cellZ, out float height)
    {
        var a = GetVertex(cellX, cellZ);
        var b = GetVertex(cellX, cellZ + 1);
        var c = GetVertex(cellX + 1, cellZ);
        return TryTriangleHeight(p, a, b, c, out height)
            || TryTriangleHeight(p, c, b, GetVertex(cellX + 1, cellZ + 1), out height);
    }

    /// <summary>Barycentric interpolation in the XZ plane; false when <paramref name="p"/> is outside.</summary>
    private static bool TryTriangleHeight(Vector2 p, Vector3 a, Vector3 b, Vector3 c, out float height)
    {
        const float Epsilon = 1e-5f;
        float e0x = b.X - a.X, e0z = b.Z - a.Z;
        float e1x = c.X - a.X, e1z = c.Z - a.Z;
        float px = p.X - a.X, pz = p.Y - a.Z;
        var det = (e0x * e1z) - (e1x * e0z);
        var u = ((px * e1z) - (e1x * pz)) / det;
        var v = ((e0x * pz) - (px * e0z)) / det;
        if (u < -Epsilon || v < -Epsilon || u + v > 1f + Epsilon)
        {
            height = 0f;
            return false;
        }

        height = a.Y + (u * (b.Y - a.Y)) + (v * (c.Y - a.Y));
        return true;
    }
}
