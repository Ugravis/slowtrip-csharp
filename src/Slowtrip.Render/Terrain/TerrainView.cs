using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.Render.Terrain;

/// <summary>How terrain faces are colored. Values match the shader's mode index.</summary>
public enum TerrainViewMode
{
    /// <summary>Natural albedo.</summary>
    Normal,

    /// <summary>One flat color per biome.</summary>
    Biomes,

    /// <summary>Color ramp over the altitude range.</summary>
    Altitude,

    /// <summary>Face inclination bins, purple for the steepest.</summary>
    Slope,
}

/// <summary>Terrain debug visualization state. Changing it costs nothing: the shader reads it each frame.</summary>
public record struct TerrainView
{
    public const int ModeCount = 4;

    public TerrainViewMode Mode { get; set; }

    public bool Contours { get; set; }

    /// <summary>Height between contour lines, in meters.</summary>
    public float ContourInterval { get; set; }

    /// <summary>Altitude mapped to the first and last ramp color.</summary>
    public float AltitudeMin { get; set; }

    public float AltitudeMax { get; set; }

    /// <summary>Every how many contour lines a thicker major one is drawn.</summary>
    public int MajorContourEvery { get; set; }

    /// <summary>Water level of the map: lakes in the biome view end exactly at the shoreline.</summary>
    public float WaterLevel { get; set; }

    /// <summary>Floor grid cell size, in meters; 0 hides the grid. Every 10th line is a thicker major one.</summary>
    public float GridSpacing { get; set; }

    /// <summary>Grid origin, world XZ: its axis lines are drawn red (along X) and blue (along Z).</summary>
    public Vector2 GridOrigin { get; set; }

    /// <summary>Spawn rectangle, outlined in white on the ground. Zero size hides it.</summary>
    public SpawnZone Spawn { get; set; }

    /// <summary>Parking row, outlined like the spawn and split along X into <see cref="ParkingSlots"/> equal slots. Zero size hides it.</summary>
    public SpawnZone Parking { get; set; }

    /// <summary>Number of slots of <see cref="Parking"/>; 0 hides it.</summary>
    public int ParkingSlots { get; set; }

    /// <summary>Spawn outline width, in meters.</summary>
    public const float SpawnLineWidth = 0.1f;

    /// <summary>Spawn outline opacity.</summary>
    public const float SpawnLineOpacity = 0.7f;

    public static TerrainView Default => new() { Mode = TerrainViewMode.Normal, ContourInterval = 5f, MajorContourEvery = 5, AltitudeMax = 150f };
}

/// <summary>Colors of the debug views. Single source for the shader uniforms and the on-screen legend.</summary>
public static class TerrainPalette
{
    /// <summary>Indexed by <see cref="Biome"/>.</summary>
    public static ReadOnlySpan<Vector3> BiomeColors => BiomeColorsValues;

    private static readonly Vector3[] BiomeColorsValues =
    [
        new(0.55f, 0.80f, 0.30f), // Plains
        new(0.85f, 0.65f, 0.25f), // Hills
        new(0.55f, 0.45f, 0.40f), // Mountains
        new(0.20f, 0.45f, 0.90f), // Lake
    ];

    /// <summary>Evenly spaced from <see cref="TerrainView.AltitudeMin"/> to <see cref="TerrainView.AltitudeMax"/>.</summary>
    public static ReadOnlySpan<Vector3> AltitudeRamp => AltitudeRampValues;

    private static readonly Vector3[] AltitudeRampValues =
    [
        new(0.10f, 0.35f, 0.60f),
        new(0.20f, 0.65f, 0.30f),
        new(0.90f, 0.85f, 0.30f),
        new(0.65f, 0.35f, 0.15f),
        new(0.97f, 0.97f, 0.97f),
    ];

    /// <summary>Angle, in degrees, of each slope ramp stop. Colors interpolate between stops; steeper than the last stays purple.</summary>
    public static ReadOnlySpan<float> SlopeStops => [0f, 8f, 16f, 25f, 35f, 50f];

    public static ReadOnlySpan<Vector3> SlopeColors => SlopeColorsValues;

    private static readonly Vector3[] SlopeColorsValues =
    [
        new(0.25f, 0.70f, 0.30f),
        new(0.65f, 0.85f, 0.30f),
        new(0.95f, 0.85f, 0.25f),
        new(0.95f, 0.55f, 0.15f),
        new(0.85f, 0.20f, 0.15f),
        new(0.60f, 0.20f, 0.75f),
    ];
}

/// <summary>Fragment uniforms of terrain.frag.hlsl. Layout must match the HLSL cbuffer.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct TerrainFragmentUniforms
{
    public TerrainLighting Lighting;
    public Vector4 View;
    public Vector4 View2;
    public Vec4x4 BiomeColors;
    public Vec4x5 AltitudeRamp;
    public Vec4x6 SlopeStops;
    public Vector4 Markings;
    public Vector4 SpawnRect;
    public Vector4 GridOrigin;
    public Vector4 ParkingRect;

    /// <summary>Palette part: constant, filled once.</summary>
    public static TerrainFragmentUniforms WithPalette()
    {
        var u = default(TerrainFragmentUniforms);
        for (var i = 0; i < 4; i++)
        {
            u.BiomeColors[i] = new Vector4(TerrainPalette.BiomeColors[i], 1f);
        }

        for (var i = 0; i < 5; i++)
        {
            u.AltitudeRamp[i] = new Vector4(TerrainPalette.AltitudeRamp[i], 1f);
        }

        for (var i = 0; i < 6; i++)
        {
            u.SlopeStops[i] = new Vector4(TerrainPalette.SlopeColors[i], TerrainPalette.SlopeStops[i]);
        }

        return u;
    }

    public void SetView(in TerrainView view)
    {
        View = new Vector4((float)view.Mode, view.Contours ? MathF.Max(view.ContourInterval, 0.1f) : 0f, view.AltitudeMin, view.AltitudeMax);
        View2 = new Vector4(Math.Max(view.MajorContourEvery, 1), view.WaterLevel, 0f, 0f);
        var parking = view.Parking;
        var slots = parking.Size.X > 0f && parking.Size.Y > 0f ? view.ParkingSlots : 0;
        Markings = new Vector4(view.GridSpacing, TerrainView.SpawnLineWidth, TerrainView.SpawnLineOpacity, slots);
        ParkingRect = new Vector4(parking.Center.X, parking.Center.Y, parking.Size.X * 0.5f, parking.Size.Y * 0.5f);
        GridOrigin = new Vector4(view.GridOrigin, 0f, 0f);
        var spawn = view.Spawn;
        SpawnRect = new Vector4(spawn.Center.X, spawn.Center.Y, spawn.Size.X * 0.5f, spawn.Size.Y * 0.5f);
    }
}

[InlineArray(4)]
public struct Vec4x4
{
    private Vector4 _element;
}

[InlineArray(5)]
public struct Vec4x5
{
    private Vector4 _element;
}

[InlineArray(6)]
public struct Vec4x6
{
    private Vector4 _element;
}
