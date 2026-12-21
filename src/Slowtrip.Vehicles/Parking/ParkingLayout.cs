using System.Numerics;

namespace Slowtrip.Vehicles.Parking;

/// <summary>
/// Row of identical, adjoining parking slots in world XZ. Every slot fits the largest vehicle
/// plus a margin. Vehicles face +Z; slot 0 is on their left (+X), the next ones go right (-X).
/// </summary>
public sealed class ParkingLayout
{
    private readonly Vector2[] _slotCenters;

    private ParkingLayout(Vector2 slotSize, Vector2[] slotCenters)
    {
        SlotSize = slotSize;
        _slotCenters = slotCenters;
    }

    /// <summary>Width (X) and length (Z) of one slot.</summary>
    public Vector2 SlotSize { get; }

    public ReadOnlySpan<Vector2> SlotCenters => _slotCenters;

    /// <summary>Footprint of the whole row (X, Z).</summary>
    public Vector2 Size => new(SlotSize.X * _slotCenters.Length, SlotSize.Y);

    /// <summary>
    /// Lays out <paramref name="footprints"/> (width, length of each vehicle, in parking order)
    /// as a row centred on <paramref name="center"/>.
    /// </summary>
    public static ParkingLayout Create(ReadOnlySpan<Vector2> footprints, Vector2 center, float margin)
    {
        var slot = Vector2.Zero;
        foreach (var f in footprints)
        {
            slot = Vector2.Max(slot, f);
        }

        slot += new Vector2(margin * 2f);
        var centers = new Vector2[footprints.Length];
        var leftEdge = center.X + (slot.X * footprints.Length * 0.5f);
        for (var i = 0; i < centers.Length; i++)
        {
            centers[i] = new Vector2(leftEdge - (slot.X * (i + 0.5f)), center.Y);
        }

        return new ParkingLayout(slot, centers);
    }

    /// <summary>Footprint of the row <see cref="Create"/> would lay out for <paramref name="footprints"/>.</summary>
    public static Vector2 Measure(ReadOnlySpan<Vector2> footprints, float margin) =>
        Create(footprints, Vector2.Zero, margin).Size;
}
