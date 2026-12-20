using Slowtrip.Sim.Noise;

namespace Slowtrip.Sim.Terrain;

/// <summary>Fills a <see cref="TerrainMap"/> from fractal simplex noise. Deterministic per seed.</summary>
public static class TerrainGenerator
{
    public static TerrainMap Generate(TerrainSettings settings)
    {
        var map = new TerrainMap(settings);
        var noise = new SimplexNoise2D(settings.Seed);

        foreach (var chunk in map.Chunks)
        {
            FillChunk(chunk, settings, noise);
        }

        return map;
    }

    private static void FillChunk(TerrainChunk chunk, TerrainSettings s, SimplexNoise2D noise)
    {
        var heights = chunk.WritableHeights;
        var side = s.SamplesPerSide;
        var originX = chunk.ChunkX * s.ChunkCells;
        var originZ = chunk.ChunkZ * s.ChunkCells;
        var baseFrequency = 1.0 / s.BaseWavelength;

        for (var z = 0; z < side; z++)
        {
            for (var x = 0; x < side; x++)
            {
                // Sample from global indices so shared borders match exactly.
                var wx = (originX + x) * (double)s.CellSize;
                var wz = (originZ + z) * (double)s.CellSize;
                heights[(z * side) + x] = HeightAt(noise, wx * baseFrequency, wz * baseFrequency, s);
            }
        }

        chunk.MarkChanged();
    }

    private static float HeightAt(SimplexNoise2D noise, double x, double z, TerrainSettings s)
    {
        var sum = 0f;
        var amplitude = 1f;
        var norm = 0f;
        for (var o = 0; o < s.Octaves; o++)
        {
            sum += noise.Sample(x, z) * amplitude;
            norm += amplitude;
            amplitude *= 0.5f;
            x *= 2.0;
            z *= 2.0;
        }

        // [-1, 1] to [0, 1], then bias towards flat lowlands with steeper hills.
        var n = Math.Clamp((sum / norm * 0.5f) + 0.5f, 0f, 1f);
        return n * n * s.HeightScale;
    }
}
