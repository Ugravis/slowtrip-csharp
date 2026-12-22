using System.Numerics;

namespace Slowtrip.Sim.Terrain;

/// <summary>What the ground is made of, as far as a tire is concerned.</summary>
public enum SurfaceKind : byte
{
    /// <summary>Asphalt, concrete, planks.</summary>
    Hard,

    /// <summary>Grass, earth, gravel.</summary>
    Soil,

    Rock,

    /// <summary>Sand, lake bed, snow.</summary>
    Sand,
}

/// <summary>Tells the kind of ground at a point. Asked for every wheel at every step: allocation-free.</summary>
public interface IGroundSurface
{
    SurfaceKind At(Vector3 point, Vector3 normal);
}

/// <summary>The same ground everywhere.</summary>
public sealed class UniformSurface(SurfaceKind kind) : IGroundSurface
{
    public static readonly UniformSurface Hard = new(SurfaceKind.Hard);

    public SurfaceKind At(Vector3 point, Vector3 normal) => kind;
}

/// <summary>
/// Ground of a generated terrain, from height and slope: the same thresholds as its drawn colors, so
/// a tire grips what is seen. The Lab floor is hard.
/// </summary>
public sealed class TerrainSurface(TerrainMap map) : IGroundSurface
{
    /// <summary>Height above the water level where sand ends.</summary>
    public const float ShoreHeight = 2f;

    private const float RockSlope = 0.42f; // 1 - normal Y, middle of the drawn grass-to-rock fade.
    private const float SandSlope = 0.32f;
    private const float SnowSlope = 0.47f;

    public SurfaceKind At(Vector3 point, Vector3 normal)
    {
        if (map.Settings.Kind == MapKind.Lab)
        {
            return SurfaceKind.Hard;
        }

        var b = map.Settings.Biomes;
        var slope = 1f - normal.Y;
        if ((point.Y > b.SnowLine && slope < SnowSlope) || (point.Y < b.WaterLevel + ShoreHeight && slope < SandSlope))
        {
            return SurfaceKind.Sand;
        }

        var treeLine = b.TreeLine + (slope < 0.1f ? b.FlatTreeLineBonus : 0f);
        return slope > RockSlope || point.Y > treeLine ? SurfaceKind.Rock : SurfaceKind.Soil;
    }
}
