using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Slowtrip.Render.Lighting;

/// <summary>
/// Dynamic lights of a frame: a fixed budget of spot lights, forward-shaded (no shadows) by the
/// terrain and prop shaders. Fragment uniform buffer slot 1; layout must match lighting.hlsli.
/// Rebuilt every frame; allocation-free.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct SceneLights
{
    /// <summary>Spot budget: four vehicles' headlamps and a <see cref="Flashlight"/>; MAX_SPOTS in lighting.hlsli. Every lit spot costs each shaded pixel a few ALU ops.</summary>
    public const int MaxSpots = 9;

    private Vector4 _info; // x: spot count.
    private SpotData _spots;

    public readonly int SpotCount => (int)_info.X;

    public void Clear() => _info = default;

    /// <summary>
    /// Adds a spot light; false when the budget is full. Intensity fades smoothly to 0 at
    /// <paramref name="range"/> and between the inner and outer cone half-angles (radians).
    /// </summary>
    /// <param name="color">Linear color times intensity; the sun is 1.</param>
    public bool TryAddSpot(Vector3 position, Vector3 direction, float range, float innerAngle, float outerAngle, Vector3 color)
    {
        var i = SpotCount;
        if (i >= MaxSpots)
        {
            return false;
        }

        var cosOuter = MathF.Cos(outerAngle);
        var cosInner = MathF.Cos(innerAngle);
        _spots[i * 3] = new Vector4(position, 1f / (range * range));
        _spots[(i * 3) + 1] = new Vector4(Vector3.Normalize(direction), cosOuter);
        _spots[(i * 3) + 2] = new Vector4(color, 1f / MathF.Max(cosInner - cosOuter, 1e-3f));
        _info.X = i + 1;
        return true;
    }

    [InlineArray(MaxSpots * 3)]
    private struct SpotData
    {
        private Vector4 _element;
    }
}
