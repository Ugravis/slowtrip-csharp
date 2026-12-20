using System.Numerics;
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
/// Land biome weights quantized to bytes: plains is the remainder (lakes count as plains, their
/// extent comes from the water level). Interpolated across faces, its argmax draws smooth borders.
/// </summary>
public readonly record struct LandBlend(byte Hills, byte Mountains)
{
    public static LandBlend From(in BiomeWeights w)
    {
        var land = MathF.Max(w.Plains + w.Lake + w.Hills + w.Mountains, 1e-6f);
        return new LandBlend(ToByte(w.Hills / land), ToByte(w.Mountains / land));
    }

    /// <summary>Plains weight in [0, 1].</summary>
    public float Plains => MathF.Max(1f - ((Hills + Mountains) / 255f), 0f);

    public Biome Dominant
    {
        get
        {
            var plains = Plains * 255f;
            return Mountains >= Hills ? (Mountains > plains ? Biome.Mountains : Biome.Plains) : (Hills > plains ? Biome.Hills : Biome.Plains);
        }
    }

    private static byte ToByte(float x) => (byte)MathF.Round(Math.Clamp(x, 0f, 1f) * 255f);
}

/// <summary>
/// Continuous terrain function: world XZ to height and biome. One height function covers the
/// whole map, so biomes have no seams and slopes vary naturally:
/// <list type="bullet">
/// <item>Domain warping bends every shape, so regions and coasts are never blobs.</item>
/// <item>A low-frequency "elevation" field sets the base height and relief amplitude: plains,
/// then hills, then massifs. Mountain mass grows gradually towards the core of the region, so
/// a range is steep where elevation climbs fast and has long foothills elsewhere.</item>
/// <item>Detail is an eroded fractal: octaves fade where the terrain is already steep, giving
/// smooth slopes, rounded crests and valleys instead of spikes.</item>
/// <item>Lakes carve lowlands where a "wetness" field is high, with gently sloping banks.</item>
/// </list>
/// Deterministic per seed, allocation-free after construction.
/// </summary>
public sealed class TerrainField
{
    /// <summary>Elevation span, above the mountains threshold, over which a massif reaches full height.</summary>
    private const float MountainCoreWidth = 0.3f;

    /// <summary>Spawn radius varies by up to this share around its mean: an irregular, seed-dependent outline.</summary>
    private const float SpawnRadiusVariation = 0.5f;

    /// <summary>Wavelength, in meters, of the spawn outline noise.</summary>
    private const float SpawnOutlineWavelength = 70f;

    /// <summary>Share of the elevation field taken by ridged chains.</summary>
    private const float RangeShare = 0.45f;

    /// <summary>Wetness gained per unit of elevation below the hills threshold.</summary>
    private const float BasinBias = 0.8f;

    /// <summary>How strongly accumulated slope damps finer octaves.</summary>
    private const float Erosion = 0.35f;

    private readonly TerrainSettings _settings;
    private readonly SimplexNoise2D _warp;
    private readonly SimplexNoise2D _elevation;
    private readonly SimplexNoise2D _wetness;
    private readonly SimplexNoise2D _detail;
    private readonly SimplexNoise2D _ranges;
    private readonly SimplexNoise2D _spawn;
    private readonly SpawnZone _spawnZone;
    private readonly float _spawnHeight;

    public TerrainField(TerrainSettings settings)
    {
        _settings = settings;
        _elevation = new SimplexNoise2D(LatticeHash.Hash(settings.Seed, 1, 0));
        _wetness = new SimplexNoise2D(LatticeHash.Hash(settings.Seed, 2, 0));
        _detail = new SimplexNoise2D(LatticeHash.Hash(settings.Seed, 3, 0));
        _warp = new SimplexNoise2D(LatticeHash.Hash(settings.Seed, 4, 0));
        _ranges = new SimplexNoise2D(LatticeHash.Hash(settings.Seed, 5, 0));
        _spawn = new SimplexNoise2D(LatticeHash.Hash(settings.Seed, 6, 0));
        _spawnZone = settings.Spawn;
        _spawnHeight = SampleRelief(_spawnZone.Center.X, _spawnZone.Center.Y, out _, out _);
    }

    /// <summary>Height of the flat spawn rectangle: the relief at its centre.</summary>
    public float SpawnHeight => _spawnHeight;

    public BiomeWeights Weights(float worldX, float worldZ)
    {
        Regions(ref worldX, ref worldZ, out var elevation, out var wetness, out _);
        return WeightsFrom(_settings.Biomes, elevation, wetness);
    }

    /// <summary>
    /// Terrain height, in meters, the biome at a world position (<see cref="Biome.Lake"/> wherever
    /// the ground lies below the water level, else the dominant land biome) and the land biome
    /// weights, which renderers interpolate to draw smooth biome borders.
    /// </summary>
    public float Sample(float worldX, float worldZ, out Biome biome, out LandBlend blend)
    {
        var height = SampleRelief(worldX, worldZ, out biome, out blend);

        // Spawn rectangle: exactly flat inside, easing into the relief over a short transition.
        // The flat area overhangs the rectangle by two cells, so jittered triangles straddling
        // its edges are flat too.
        var s = _settings;
        var outside = MathF.Max(_spawnZone.DistanceOutside(new Vector2(worldX, worldZ)) - (2f * s.CellSize), 0f);
        var flat = 1f - SmoothStep01(outside / MathF.Max(s.SpawnTransition, 1e-3f));
        if (flat > 0f)
        {
            height += (_spawnHeight - height) * flat;
            biome = height < s.Biomes.WaterLevel ? Biome.Lake : blend.Dominant;
        }

        return height;
    }

    /// <summary>Natural relief, before the spawn rectangle is flattened.</summary>
    private float SampleRelief(float worldX, float worldZ, out Biome biome, out LandBlend blend)
    {
        var s = _settings;
        var b = s.Biomes;
        Regions(ref worldX, ref worldZ, out var elevation, out var wetness, out var spawn);
        var w = WeightsFrom(b, elevation, wetness);

        // Wide, asymmetric ramps: a massif rises over a long stretch of elevation towards its core,
        // so it has foothills where elevation climbs slowly and steep sides only where it climbs fast.
        var upland = SmoothStep01((elevation - b.HillsThreshold + b.BlendWidth) / (2f * b.BlendWidth));
        var massif = SmoothStep01((elevation - b.MountainsThreshold + b.BlendWidth) / (b.BlendWidth + MountainCoreWidth));

        var f = 1.0 / s.BaseWavelength;
        var detail = Eroded(_detail, worldX * f, worldZ * f, s.Octaves);
        var peaks = Math.Clamp((detail * 0.75f) + 0.5f, 0f, 1f); // Contrast: eroded fBm clusters near 0.

        var height = b.PlainsHeight + (b.PlainsRelief * detail * (1f - upland))
            + (upland * (b.HillsHeight - b.PlainsHeight + (b.HillsRelief * peaks)))
            + (massif * (b.MountainsHeight - b.HillsHeight + (s.HeightScale * massif * peaks)));

        // Lakes sink lowlands towards a bed below the water level; the smooth mask makes the banks.
        var lake = w.Lake / MathF.Max(w.Lake + w.Plains, 1e-6f) * (1f - upland);
        height += lake * (b.WaterLevel - b.LakeDepth - height);
        height = FlattenBanks(height, b.WaterLevel, b.BankWidth);

        // Ordinary plain at spawn, but never a puddle: lift dips just above the banks.
        height = MathF.Max(height, height + ((b.WaterLevel + b.BankWidth - height) * spawn));

        blend = LandBlend.From(w);
        biome = height < b.WaterLevel ? Biome.Lake : blend.Dominant;
        return height;
    }

    /// <summary>
    /// Region fields at a world position, which is warped in place. Around the spawn point,
    /// elevation is pulled down to pure plains and wetness to zero: a dry, gentle plain.
    /// </summary>
    private void Regions(ref float x, ref float z, out float elevation, out float wetness, out float spawn)
    {
        var s = _settings;
        var b = s.Biomes;
        spawn = 0f;
        if (s.SpawnRadius > 0f)
        {
            var f = 1.0 / SpawnOutlineWavelength;
            var radius = s.SpawnRadius * (1f + (SpawnRadiusVariation * Fbm(_spawn, x * f, z * f, 2)));
            var distance = Vector2.Distance(new Vector2(x, z), s.SpawnCenter);
            spawn = 1f - SmoothStep01((distance - radius) / MathF.Max(s.SpawnFalloff, 1e-3f));
        }

        Warp(ref x, ref z);
        var plains = b.HillsThreshold - (1.5f * b.BlendWidth);
        elevation = Elevation(x, z);
        elevation += (MathF.Min(elevation, plains) - elevation) * spawn;
        wetness = Wetness(x, z, elevation) * (1f - spawn);
    }

    /// <summary>
    /// Eases heights within <paramref name="width"/> of the water level towards it: banks become
    /// wide, gentle beaches and shallows. C1-continuous, sign-preserving (land stays land).
    /// </summary>
    private static float FlattenBanks(float height, float water, float width)
    {
        var d = height - water;
        var t = MathF.Abs(d) / width;
        if (width <= 0f || t >= 1f)
        {
            return height;
        }

        // f(t) = t^2 (2 - t): f(0) = f'(0) = 0, f(1) = f'(1) = 1.
        return water + (MathF.Sign(d) * width * t * t * (2f - t));
    }

    /// <summary>Offsets a position by a smooth vector field, in meters.</summary>
    private void Warp(ref float x, ref float z)
    {
        var b = _settings.Biomes;
        if (b.WarpStrength <= 0f)
        {
            return;
        }

        var f = 1.0 / b.RegionWavelength;
        var wx = Fbm(_warp, x * f, z * f, 3);
        var wz = Fbm(_warp, (x * f) + 41.3, (z * f) - 17.9, 3);
        x += wx * b.WarpStrength;
        z += wz * b.WarpStrength;
    }

    /// <summary>
    /// Region field ordering plains, hills and mountains, in [0, 1]. Part fBm (broad uplands),
    /// part ridged noise (elongated chains), so mountains form ranges rather than round blobs.
    /// </summary>
    private float Elevation(float worldX, float worldZ)
    {
        var f = 1.0 / _settings.Biomes.RegionWavelength;
        var broad = Unit(Fbm(_elevation, worldX * f, worldZ * f, 4));
        // Smoothed |n|: a rounded crest line instead of a crease, so ranges have no knife edges.
        var n = Fbm(_ranges, worldX * f * 0.8, worldZ * f * 0.8, 2);
        var chain = 1f - MathF.Sqrt((n * n) + 0.02f) + 0.14f;
        return Math.Clamp((broad * (1f - RangeShare)) + (chain * chain * RangeShare), 0f, 1f);
    }

    /// <summary>
    /// Region field turning lowlands into lakes, in [0, 1]. Finer than elevation, so lakes are
    /// smaller, and biased by low elevation, so they settle in basins rather than on slopes.
    /// </summary>
    private float Wetness(float worldX, float worldZ, float elevation)
    {
        var f = 3.0 / _settings.Biomes.RegionWavelength;
        var basin = (_settings.Biomes.HillsThreshold - elevation) * BasinBias;
        return Math.Clamp(Unit(Fbm(_wetness, worldX * f, worldZ * f, 3)) + basin, 0f, 1f);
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
    private static float SmoothBand(float threshold, float width, float x) =>
        SmoothStep01((x - threshold + width) / (2f * width));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SmoothStep01(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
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

    /// <summary>
    /// Fractal sum, about [-1, 1], whose octaves fade with the slope accumulated by coarser ones
    /// (derivative-damped fBm). Steep flanks stay smooth, detail gathers on crests and flats.
    /// Octaves are rotated to break grid alignment.
    /// </summary>
    private static float Eroded(SimplexNoise2D noise, double x, double z, int octaves)
    {
        const double Cos = 0.8, Sin = 0.6; // Rotation between octaves (about 37 degrees).
        var sum = 0f;
        var amplitude = 1f;
        var norm = 0f;
        float gx = 0f, gz = 0f;
        for (var o = 0; o < octaves; o++)
        {
            var n = noise.Sample(x, z, out var dx, out var dz);
            gx += dx * amplitude;
            gz += dz * amplitude;
            sum += amplitude * n / (1f + (Erosion * ((gx * gx) + (gz * gz))));
            norm += amplitude;
            amplitude *= 0.5f;
            (x, z) = (2.0 * ((Cos * x) - (Sin * z)), 2.0 * ((Sin * x) + (Cos * z)));
        }

        return sum / norm;
    }
}
