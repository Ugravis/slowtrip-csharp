using System.Numerics;

namespace Slowtrip.Sim.Terrain;

/// <summary>
/// Axis-aligned, perfectly flat rectangle where players start, in world XZ. Its front edge is
/// the +Z side.
/// </summary>
public readonly record struct SpawnZone(Vector2 Center, Vector2 Size)
{
    public Vector2 Min => Center - (Size * 0.5f);

    public Vector2 Max => Center + (Size * 0.5f);

    /// <summary>Distance, in meters, from <paramref name="point"/> to the zone; 0 inside.</summary>
    public float DistanceOutside(Vector2 point)
    {
        var q = Vector2.Abs(point - Center) - (Size * 0.5f);
        return Vector2.Max(q, Vector2.Zero).Length();
    }

    /// <summary>Point on the centre line, <paramref name="inset"/> meters behind the front (+Z) edge.</summary>
    public Vector2 FrontAnchor(float inset) => new(Center.X, Max.Y - inset);
}
