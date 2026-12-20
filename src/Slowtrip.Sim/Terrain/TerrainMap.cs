namespace Slowtrip.Sim.Terrain;

/// <summary>Bounded grid of heightfield chunks. World origin at the map's (0, 0) corner, Y up.</summary>
public sealed class TerrainMap
{
    private readonly TerrainChunk[] _chunks;

    public TerrainMap(TerrainSettings settings)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.ChunkCells, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.ChunksX, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(settings.ChunksZ, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(settings.CellSize, 0f);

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

    public TerrainSettings Settings { get; }

    public ReadOnlySpan<TerrainChunk> Chunks => _chunks;

    public TerrainChunk GetChunk(int chunkX, int chunkZ) => _chunks[(chunkZ * Settings.ChunksX) + chunkX];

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

    /// <summary>Bilinearly interpolated height at a world position, clamped to the map bounds.</summary>
    public float SampleHeight(float worldX, float worldZ)
    {
        var gx = worldX / Settings.CellSize;
        var gz = worldZ / Settings.CellSize;
        var x0 = (int)MathF.Floor(gx);
        var z0 = (int)MathF.Floor(gz);
        var tx = gx - x0;
        var tz = gz - z0;

        var h00 = GetSample(x0, z0);
        var h10 = GetSample(x0 + 1, z0);
        var h01 = GetSample(x0, z0 + 1);
        var h11 = GetSample(x0 + 1, z0 + 1);

        var a = h00 + ((h10 - h00) * tx);
        var b = h01 + ((h11 - h01) * tx);
        return a + ((b - a) * tz);
    }
}
