namespace Slowtrip.Sim.Terrain;

/// <summary>
/// Biome layout and landform parameters. Two low-frequency region fields pick the biomes:
/// "elevation" orders plains, hills and mountains; "wetness" turns lowlands into lakes.
/// Thresholds apply to fields normalized to [0, 1]; heights are absolute, in meters.
/// </summary>
public readonly record struct BiomeSettings
{
    /// <summary>Wavelength of the region fields, in meters: the typical biome patch size.</summary>
    public float RegionWavelength { get; init; }

    /// <summary>Max displacement of the domain warp, in meters: bends region shapes and coasts.</summary>
    public float WarpStrength { get; init; }

    /// <summary>Width of the blend band around each threshold, in normalized field units.</summary>
    public float BlendWidth { get; init; }

    public float HillsThreshold { get; init; }

    public float MountainsThreshold { get; init; }

    public float LakeThreshold { get; init; }

    /// <summary>Height of the water surface. Terrain below it is drawn as water.</summary>
    public float WaterLevel { get; init; }

    public float PlainsHeight { get; init; }

    public float PlainsRelief { get; init; }

    public float HillsHeight { get; init; }

    public float HillsRelief { get; init; }

    /// <summary>Foot height of mountains. Their relief is <see cref="TerrainSettings.HeightScale"/>.</summary>
    public float MountainsHeight { get; init; }

    /// <summary>Lake bed depth below <see cref="WaterLevel"/>.</summary>
    public float LakeDepth { get; init; }

    /// <summary>Height above which mountain faces turn to snow.</summary>
    public float SnowLine { get; init; }

    public static BiomeSettings Default => new()
    {
        RegionWavelength = 650f,
        WarpStrength = 80f,
        BlendWidth = 0.12f,
        HillsThreshold = 0.46f,
        MountainsThreshold = 0.56f,
        LakeThreshold = 0.63f,
        WaterLevel = 4f,
        PlainsHeight = 9f,
        PlainsRelief = 8f,
        HillsHeight = 16f,
        HillsRelief = 34f,
        MountainsHeight = 30f,
        LakeDepth = 8f,
        SnowLine = 120f,
    };
}
