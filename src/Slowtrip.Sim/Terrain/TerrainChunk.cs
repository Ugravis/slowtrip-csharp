namespace Slowtrip.Sim.Terrain;

/// <summary>
/// Square heightfield tile. Border samples are duplicated with neighbours so each chunk
/// can be meshed and collided independently.
/// </summary>
public sealed class TerrainChunk
{
    private readonly float[] _heights;

    internal TerrainChunk(int chunkX, int chunkZ, int samplesPerSide)
    {
        ChunkX = chunkX;
        ChunkZ = chunkZ;
        SamplesPerSide = samplesPerSide;
        _heights = new float[samplesPerSide * samplesPerSide];
    }

    public int ChunkX { get; }

    public int ChunkZ { get; }

    public int SamplesPerSide { get; }

    /// <summary>Bumped on every height change. Consumers (mesh, collider) compare it to rebuild.</summary>
    public int Version { get; private set; }

    /// <summary>Row-major (z, x) height samples, in meters.</summary>
    public ReadOnlySpan<float> Heights => _heights;

    public float this[int x, int z] => _heights[(z * SamplesPerSide) + x];

    /// <summary>Writable view for generators and deformers. Call <see cref="MarkChanged"/> afterwards.</summary>
    internal Span<float> WritableHeights => _heights;

    internal void MarkChanged() => Version++;
}
