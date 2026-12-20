namespace Slowtrip.Sim.Terrain;

/// <summary>Immutable parameters of a generated terrain map.</summary>
public readonly record struct TerrainSettings
{
    /// <summary>Cells per chunk side. Each chunk stores (ChunkCells + 1)^2 height samples.</summary>
    public int ChunkCells { get; init; }

    public int ChunksX { get; init; }

    public int ChunksZ { get; init; }

    /// <summary>Cell edge length, in meters.</summary>
    public float CellSize { get; init; }

    public ulong Seed { get; init; }

    /// <summary>Mountain relief (mass plus detail) above <see cref="BiomeSettings.MountainsHeight"/>, in meters.</summary>
    public float HeightScale { get; init; }

    /// <summary>Wavelength of the lowest detail octave, in meters. Shared by every biome.</summary>
    public float BaseWavelength { get; init; }

    /// <summary>Detail noise octaves.</summary>
    public int Octaves { get; init; }

    /// <summary>Max horizontal sample displacement, as a fraction of <see cref="CellSize"/>. Must be below 0.5.</summary>
    public float Jitter { get; init; }

    public BiomeSettings Biomes { get; init; }

    /// <summary>
    /// Mean radius, in meters, of the guaranteed dry plain around <see cref="SpawnCenter"/>. The
    /// outline is irregular: the radius varies by up to half around it. 0 disables it.
    /// </summary>
    public float SpawnRadius { get; init; }

    /// <summary>Distance, in meters, over which the spawn plain blends into the surrounding terrain.</summary>
    public float SpawnFalloff { get; init; }

    public static TerrainSettings Default => new()
    {
        ChunkCells = 32,
        ChunksX = 15,
        ChunksZ = 15,
        CellSize = 2f,
        Seed = 1337,
        HeightScale = 110f,
        BaseWavelength = 280f,
        Octaves = 6,
        Jitter = 0.3f,
        Biomes = BiomeSettings.Default,
        SpawnRadius = 50f,
        SpawnFalloff = 100f,
    };

    public int SamplesPerSide => ChunkCells + 1;

    /// <summary>Upper bound of generated heights, for scaling debug geometry.</summary>
    public float MaxHeight => Biomes.MountainsHeight + HeightScale;

    /// <summary>True when both settings describe the same chunk grid, so a map can be regenerated in place.</summary>
    public bool SameLayout(in TerrainSettings other) =>
        ChunkCells == other.ChunkCells && ChunksX == other.ChunksX && ChunksZ == other.ChunksZ && CellSize == other.CellSize;

    /// <summary>Global samples along X, across the whole map.</summary>
    public int SamplesX => (ChunksX * ChunkCells) + 1;

    /// <summary>Global samples along Z, across the whole map.</summary>
    public int SamplesZ => (ChunksZ * ChunkCells) + 1;

    public float ChunkWorldSize => ChunkCells * CellSize;

    public float WorldSizeX => ChunksX * ChunkWorldSize;

    public float WorldSizeZ => ChunksZ * ChunkWorldSize;

    /// <summary>Future player spawn point: the map centre, in world XZ.</summary>
    public System.Numerics.Vector2 SpawnCenter => new(WorldSizeX * 0.5f, WorldSizeZ * 0.5f);
}
