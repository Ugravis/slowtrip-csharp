using System.Numerics;
using Slowtrip.Sim.Noise;

namespace Slowtrip.Sim.Terrain;

/// <summary>
/// Horizontal layout of the terrain surface. Samples sit on a regular grid displaced in X and Z
/// by a seed-dependent jitter; map edges stay straight. Each cell (x, z) is split into two
/// triangles over corners a = (x, z), b = (x, z + 1), c = (x + 1, z), d = (x + 1, z + 1):
/// (a, b, c) and (c, b, d), counter-clockwise seen from +Y.
/// </summary>
public static class TerrainLattice
{
    /// <summary>World XZ of a global sample. Deterministic per seed, shared by neighbour chunks.</summary>
    public static Vector2 VertexXZ(in TerrainSettings s, int sampleX, int sampleZ)
    {
        var x = sampleX * s.CellSize;
        var z = sampleZ * s.CellSize;
        if (s.Jitter <= 0f)
        {
            return new Vector2(x, z);
        }

        var amplitude = s.Jitter * s.CellSize;
        var hash = LatticeHash.Hash(s.Seed, sampleX, sampleZ);
        if (sampleX > 0 && sampleX < s.SamplesX - 1)
        {
            x += LatticeHash.SignedUnit(hash, 40) * amplitude;
        }

        if (sampleZ > 0 && sampleZ < s.SamplesZ - 1)
        {
            z += LatticeHash.SignedUnit(hash, 8) * amplitude;
        }

        return new Vector2(x, z);
    }
}
