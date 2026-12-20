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

    public static TerrainView Default => new() { Mode = TerrainViewMode.Normal, ContourInterval = 5f, AltitudeMax = 150f };

    public static ReadOnlySpan<byte> Name(TerrainViewMode mode) => mode switch
    {
        TerrainViewMode.Biomes => "Biomes"u8,
        TerrainViewMode.Altitude => "Altitude"u8,
        TerrainViewMode.Slope => "Slope"u8,
        _ => "Normal"u8,
    };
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

    /// <summary>Upper bound, in degrees, of each slope bin. The last bin is open-ended.</summary>
    public static ReadOnlySpan<float> SlopeBounds => [5f, 15f, 25f, 35f, 45f, 90f];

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
    public Vec4x4 BiomeColors;
    public Vec4x5 AltitudeRamp;
    public Vec4x6 SlopeBins;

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
            u.SlopeBins[i] = new Vector4(TerrainPalette.SlopeColors[i], TerrainPalette.SlopeBounds[i]);
        }

        return u;
    }

    public void SetView(in TerrainView view) => View = new Vector4(
        (float)view.Mode, view.Contours ? MathF.Max(view.ContourInterval, 0.1f) : 0f, view.AltitudeMin, view.AltitudeMax);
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
