using System.Runtime.CompilerServices;
using Slowtrip.Sim.Noise;

namespace Slowtrip.Sim.Terrain;

/// <summary>Blend weights of the four biomes at one point. They sum to 1.</summary>
public readonly record struct BiomeWeights(float Plains, float Hills, float Mountains, float Lake)
{
    /// <summary>Land biome with the largest weight; <see cref="Biome.Lake"/> only if it outweighs all three.</summary>
    public Biome Dominant
    {
        get
        {
            var biome = Biome.Plains;
            var best = Plains;
            if (Hills > best)
            {
                (biome, best) = (Biome.Hills, Hills);
            }

            if (Mountains > best)
            {
                (biome, best) = (Biome.Mountains, Mountains);
            }

            return Lake > best ? Biome.Lake : biome;
        }
    }
}

/// <summary>
/// Continuous terrain function: world XZ to biome weights and height. Each biome has its own
/// landform (gentle plains, rolling hills, ridged mountains, flat lake beds); heights blend by
/// weight, so borders stay seamless. Deterministic per seed, allocation-free after construction.
/// </summary>
public sealed class TerrainField
{
    private const float PlainsWavelength = 220f;
    private const float HillsWavelength = 170f;
    private const int PlainsOctaves = 3;
    private const int HillsOctaves = 4;

    /// <summary>Elevation span, above the mountains threshold, over which peaks reach full relief.</summary>
    private const float MountainCoreWidth = 0.18f;

    private readonly TerrainSettings _settings;
    private readonly SimplexNoise2D _elevation;
    private readonly SimplexNoise2D _wetness;
    private readonly SimplexNoise2D _plains;
    private readonly SimplexNoise2D _hills;
    private readonly SimplexNoise2D _mountains;

    public TerrainField(TerrainSettings settings)
    {
        _settings = settings;
        _elevation = new SimplexNoise2D(LatticeHash.Hash(settings.Seed, 1, 0));
        _wetness = new SimplexNoise2D(LatticeHash.Hash(settings.Seed, 2, 0));
        _plains = new SimplexNoise2D(LatticeHash.Hash(settings.Seed, 3, 0));
        _hills = new SimplexNoise2D(LatticeHash.Hash(settings.Seed, 4, 0));
        _mountains = new SimplexNoise2D(LatticeHash.Hash(settings.Seed, 5, 0));
    }

    public BiomeWeights Weights(float worldX, float worldZ) =>
        WeightsFrom(_settings.Biomes, Elevation(worldX, worldZ), Wetness(worldX, worldZ));

    /// <summary>Region field ordering plains, hills and mountains, in [0, 1].</summary>
    private float Elevation(float worldX, float worldZ)
    {
        var f = 1.0 / _settings.Biomes.RegionWavelength;
        return Unit(Fbm(_elevation, worldX * f, worldZ * f, 3));
    }

    /// <summary>Region field turning lowlands into lakes, in [0, 1]. Finer than elevation: lakes are smaller.</summary>
    private float Wetness(float worldX, float worldZ)
    {
        var f = 1.7 / _settings.Biomes.RegionWavelength;
        return Unit(Fbm(_wetness, worldX * f, worldZ * f, 2));
    }

    /// <summary>
    /// Terrain height, in meters, and the biome at a world position: <see cref="Biome.Lake"/>
    /// wherever the ground lies below the water level, else the dominant land biome.
    /// </summary>
    public float Sample(float worldX, float worldZ, out Biome biome)
    {
        var s = _settings;
        var b = s.Biomes;
        var elevation = Elevation(worldX, worldZ);
        var w = WeightsFrom(b, elevation, Wetness(worldX, worldZ));

        // Landforms are evaluated only where they contribute.
        var height = 0f;
        if (w.Plains > 0f)
        {
            var f = 1.0 / PlainsWavelength;
            height += w.Plains * (b.PlainsHeight + (b.PlainsRelief * Fbm(_plains, worldX * f, worldZ * f, PlainsOctaves)));
        }

        if (w.Hills > 0f)
        {
            var f = 1.0 / HillsWavelength;
            var n = Unit(Fbm(_hills, worldX * f, worldZ * f, HillsOctaves));
            height += w.Hills * (b.HillsHeight + (b.HillsRelief * n));
        }

        if (w.Mountains > 0f)
        {
            var f = 1.0 / s.BaseWavelength;
            var core = Math.Clamp((elevation - b.MountainsThreshold) / MountainCoreWidth, 0f, 1f);
            var relief = s.HeightScale * (0.35f + (0.65f * core));
            height += w.Mountains * (b.MountainsHeight + (relief * Ridged(_mountains, worldX * f, worldZ * f, s.Octaves)));
        }

        if (w.Lake > 0f)
        {
            height += w.Lake * (b.WaterLevel - b.LakeDepth);
        }

        biome = height < b.WaterLevel ? Biome.Lake : (w with { Lake = 0f }).Dominant;
        return height;
    }

    private static BiomeWeights WeightsFrom(in BiomeSettings b, float elevation, float wetness)
    {
        // Products, not differences: every weight stays non-negative under rounding.
        var mountains = SmoothBand(b.MountainsThreshold, b.BlendWidth, elevation);
        var upland = SmoothBand(b.HillsThreshold, b.BlendWidth, elevation);
        var hills = upland * (1f - mountains);
        var lowland = (1f - upland) * (1f - mountains);
        var wet = SmoothBand(b.LakeThreshold, b.BlendWidth, wetness);
        return new BiomeWeights(lowland * (1f - wet), hills, mountains, lowland * wet);
    }

    /// <summary>Smoothstep from threshold - width to threshold + width.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SmoothBand(float threshold, float width, float x)
    {
        var t = Math.Clamp((x - threshold + width) / (2f * width), 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Unit(float signed) => Math.Clamp((signed * 0.5f) + 0.5f, 0f, 1f);

    /// <summary>Fractal sum normalized to about [-1, 1].</summary>
    private static float Fbm(SimplexNoise2D noise, double x, double z, int octaves)
    {
        var sum = 0f;
        var amplitude = 1f;
        var norm = 0f;
        for (var o = 0; o < octaves; o++)
        {
            sum += noise.Sample(x, z) * amplitude;
            norm += amplitude;
            amplitude *= 0.5f;
            x *= 2.0;
            z *= 2.0;
        }

        return sum / norm;
    }

    /// <summary>Ridged multifractal in [0, 1]: sharp crests where the noise crosses zero.</summary>
    private static float Ridged(SimplexNoise2D noise, double x, double z, int octaves)
    {
        var sum = 0f;
        var amplitude = 1f;
        var norm = 0f;
        var weight = 1f;
        for (var o = 0; o < octaves; o++)
        {
            var ridge = 1f - MathF.Abs(noise.Sample(x, z));
            ridge *= ridge * weight;
            weight = Math.Clamp(ridge * 2f, 0f, 1f); // Detail follows crests, valleys stay smooth.
            sum += ridge * amplitude;
            norm += amplitude;
            amplitude *= 0.5f;
            x *= 2.0;
            z *= 2.0;
        }

        return sum / norm;
    }
}
