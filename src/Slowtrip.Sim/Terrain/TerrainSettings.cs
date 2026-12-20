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

    /// <summary>Peak-to-trough height range, in meters.</summary>
    public float HeightScale { get; init; }

    /// <summary>Wavelength of the lowest noise octave, in meters.</summary>
    public float BaseWavelength { get; init; }

    public int Octaves { get; init; }

    public static TerrainSettings Default => new()
    {
        ChunkCells = 64,
        ChunksX = 8,
        ChunksZ = 8,
        CellSize = 1f,
        Seed = 1337,
        HeightScale = 60f,
        BaseWavelength = 384f,
        Octaves = 6,
    };

    public int SamplesPerSide => ChunkCells + 1;

    public float ChunkWorldSize => ChunkCells * CellSize;

    public float WorldSizeX => ChunksX * ChunkWorldSize;

    public float WorldSizeZ => ChunksZ * ChunkWorldSize;
}
