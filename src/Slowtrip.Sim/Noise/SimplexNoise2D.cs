namespace Slowtrip.Sim.Noise;

/// <summary>
/// Seeded 2D simplex noise (Gustavson). Deterministic across platforms for a given seed.
/// Output range is approximately [-1, 1]. Allocation-free after construction.
/// </summary>
public sealed class SimplexNoise2D
{
    private const double F2 = 0.36602540378443864676; // (sqrt(3) - 1) / 2
    private const double G2 = 0.21132486540518711775; // (3 - sqrt(3)) / 6

    private static readonly sbyte[] GradX = [1, -1, 1, -1, 1, -1, 0, 0];
    private static readonly sbyte[] GradY = [1, 1, -1, -1, 0, 0, 1, -1];

    // Doubled permutation table avoids wrapping on lookups.
    private readonly byte[] _perm = new byte[512];

    public SimplexNoise2D(ulong seed)
    {
        Span<byte> p = stackalloc byte[256];
        for (var i = 0; i < 256; i++)
        {
            p[i] = (byte)i;
        }

        // Fisher-Yates shuffle driven by SplitMix64.
        var state = seed;
        for (var i = 255; i > 0; i--)
        {
            var j = (int)(SplitMix64(ref state) % (ulong)(i + 1));
            (p[i], p[j]) = (p[j], p[i]);
        }

        for (var i = 0; i < 512; i++)
        {
            _perm[i] = p[i & 255];
        }
    }

    public float Sample(double x, double y)
    {
        var s = (x + y) * F2;
        var i = (int)Math.Floor(x + s);
        var j = (int)Math.Floor(y + s);
        var t = (i + j) * G2;
        var x0 = x - (i - t);
        var y0 = y - (j - t);

        int i1, j1;
        if (x0 > y0)
        {
            i1 = 1;
            j1 = 0;
        }
        else
        {
            i1 = 0;
            j1 = 1;
        }

        var x1 = x0 - i1 + G2;
        var y1 = y0 - j1 + G2;
        var x2 = x0 - 1.0 + (2.0 * G2);
        var y2 = y0 - 1.0 + (2.0 * G2);

        var ii = i & 255;
        var jj = j & 255;
        var n0 = Corner(_perm[ii + _perm[jj]], x0, y0);
        var n1 = Corner(_perm[ii + i1 + _perm[jj + j1]], x1, y1);
        var n2 = Corner(_perm[ii + 1 + _perm[jj + 1]], x2, y2);

        // Scales the sum to roughly [-1, 1].
        return (float)(70.0 * (n0 + n1 + n2));
    }

    /// <summary>Noise value and its analytic gradient (per unit of input coordinate).</summary>
    public float Sample(double x, double y, out float dx, out float dy)
    {
        var s = (x + y) * F2;
        var i = (int)Math.Floor(x + s);
        var j = (int)Math.Floor(y + s);
        var t = (i + j) * G2;
        var x0 = x - (i - t);
        var y0 = y - (j - t);
        var i1 = x0 > y0 ? 1 : 0;
        var j1 = 1 - i1;
        var x1 = x0 - i1 + G2;
        var y1 = y0 - j1 + G2;
        var x2 = x0 - 1.0 + (2.0 * G2);
        var y2 = y0 - 1.0 + (2.0 * G2);

        var ii = i & 255;
        var jj = j & 255;
        double gx = 0, gy = 0;
        var n = CornerWithGradient(_perm[ii + _perm[jj]], x0, y0, ref gx, ref gy)
            + CornerWithGradient(_perm[ii + i1 + _perm[jj + j1]], x1, y1, ref gx, ref gy)
            + CornerWithGradient(_perm[ii + 1 + _perm[jj + 1]], x2, y2, ref gx, ref gy);

        dx = (float)(70.0 * gx);
        dy = (float)(70.0 * gy);
        return (float)(70.0 * n);
    }

    private static double CornerWithGradient(int hash, double x, double y, ref double gx, ref double gy)
    {
        var t = 0.5 - (x * x) - (y * y);
        if (t < 0)
        {
            return 0;
        }

        var g = hash & 7;
        var dot = (GradX[g] * x) + (GradY[g] * y);
        var t2 = t * t;
        var t4 = t2 * t2;

        // d/dp (t^4 * dot) = t^4 * grad - 8 t^3 * dot * p.
        var k = 8.0 * t2 * t * dot;
        gx += (t4 * GradX[g]) - (k * x);
        gy += (t4 * GradY[g]) - (k * y);
        return t4 * dot;
    }

    private static double Corner(int hash, double x, double y)
    {
        var t = 0.5 - (x * x) - (y * y);
        if (t < 0)
        {
            return 0;
        }

        var g = hash & 7;
        t *= t;
        return t * t * ((GradX[g] * x) + (GradY[g] * y));
    }

    private static ulong SplitMix64(ref ulong state)
    {
        var z = state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
