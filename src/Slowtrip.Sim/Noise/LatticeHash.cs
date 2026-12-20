namespace Slowtrip.Sim.Noise;

/// <summary>Stateless, seed-dependent hash of integer lattice coordinates (SplitMix64 finalizer).</summary>
public static class LatticeHash
{
    public static ulong Hash(ulong seed, int x, int z, uint salt = 0)
    {
        var key = ((ulong)(uint)x << 32) | (uint)z;
        return Mix(seed ^ Mix(key ^ Mix(salt + 0x9E3779B97F4A7C15UL)));
    }

    /// <summary>Maps 24 bits of <paramref name="hash"/>, starting at <paramref name="shift"/>, to [-1, 1).</summary>
    public static float SignedUnit(ulong hash, int shift = 40) =>
        ((uint)(hash >> shift) & 0xFFFFFF) * (1f / (1 << 23)) - 1f;

    private static ulong Mix(ulong z)
    {
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
