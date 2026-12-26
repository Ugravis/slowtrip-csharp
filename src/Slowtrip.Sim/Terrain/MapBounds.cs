using System.Numerics;

namespace Slowtrip.Sim.Terrain;

/// <summary>Where the ground of a map ends: its rectangle in world XZ, and its lowest height.</summary>
public readonly record struct MapBounds(Vector2 Min, Vector2 Max, float Floor)
{
    public Vector2 Center => (Min + Max) * 0.5f;

    /// <summary>True at least <paramref name="margin"/> metres inside the edges.</summary>
    public bool Contains(Vector2 xz, float margin = 0f) =>
        xz.X >= Min.X + margin && xz.X <= Max.X - margin && xz.Y >= Min.Y + margin && xz.Y <= Max.Y - margin;

    /// <summary>The nearest point at least <paramref name="margin"/> metres inside the edges; the centre when the map is too small for it.</summary>
    public Vector2 Clamp(Vector2 xz, float margin = 0f)
    {
        var inset = Vector2.Min(new Vector2(margin), (Max - Min) * 0.5f);
        return Vector2.Clamp(xz, Min + inset, Max - inset);
    }
}
