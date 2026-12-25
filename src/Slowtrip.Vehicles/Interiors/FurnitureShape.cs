using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Interiors;

/// <summary>What a piece of furniture is made of, for its look.</summary>
public enum FurnitureTone
{
    Wood,
    Worktop,
    Fabric,
    Metal,
    Dark,
    Panel,

    /// <summary>See-through, only there while on.</summary>
    Water,

    /// <summary>Glows, only there while on.</summary>
    Flame,

    /// <summary>Glows while on.</summary>
    Lamp,
}

/// <summary>One box of a piece of furniture, in vehicle space.</summary>
public readonly record struct FurniturePiece(Vector3 Center, Vector3 HalfExtents, FurnitureTone Tone);

/// <summary>The few boxes that tell pieces of furniture apart. Allocation-free.</summary>
public static class FurnitureShape
{
    /// <summary>At most, for one piece of furniture.</summary>
    public const int MaxPieces = 10;

    /// <summary>Writes the boxes of <paramref name="piece"/> and returns how many.</summary>
    /// <param name="on">Water runs, flames burn (<see cref="FurnitureDefinition.IsSwitched"/>).</param>
    public static int Build(FurnitureDefinition piece, bool on, Span<FurniturePiece> pieces)
    {
        const float Top = 0.03f; // Of a worktop, a table...
        var c = piece.Center;
        var h = piece.HalfExtents;
        var inward = c.X > 0f ? -1f : 1f; // Towards the middle of the room.
        var back = piece.Back.Outward();
        var count = 0;
        switch (piece.Kind)
        {
            case FurnitureKind.Bed:
                Add(pieces, Low(piece.Bottom, piece.Top - 0.12f), h with { Y = (piece.Top - 0.12f - piece.Bottom) * 0.5f }, FurnitureTone.Wood);
                Add(pieces, Low(piece.Top - 0.12f, piece.Top), new Vector3(h.X - 0.02f, 0.06f, h.Z - 0.02f), FurnitureTone.Fabric);
                for (var side = -1f; side <= 1f; side += 2f)
                {
                    Add(pieces, new Vector3(c.X + (side * h.X * 0.5f), piece.Top + 0.05f, c.Z + (back.Z * (h.Z - 0.22f))), new Vector3(h.X * 0.4f, 0.05f, 0.17f), FurnitureTone.Panel);
                }

                break;
            case FurnitureKind.Counter or FurnitureKind.Sink or FurnitureKind.Hob:
                if (!piece.Inset)
                {
                    Add(pieces, Low(piece.Bottom, piece.Top - Top), h with { Y = (piece.Top - Top - piece.Bottom) * 0.5f }, FurnitureTone.Wood);
                    Add(pieces, Low(piece.Top - Top, piece.Top) + new Vector3(inward * 0.01f, 0f, 0f), h with { Y = Top * 0.5f }, FurnitureTone.Worktop);
                }

                if (piece.Kind == FurnitureKind.Sink)
                {
                    var basin = new Vector3(c.X + (inward * 0.03f), piece.Top + 0.003f, c.Z);
                    Add(pieces, basin, new Vector3(h.X * 0.6f, 0.003f, h.Z * 0.65f), FurnitureTone.Dark);
                    var tap = new Vector3(c.X - (inward * h.X * 0.75f), piece.Top + 0.11f, c.Z);
                    Add(pieces, tap, new Vector3(0.015f, 0.11f, 0.015f), FurnitureTone.Metal);
                    Add(pieces, tap + new Vector3(inward * 0.08f, 0.1f, 0f), new Vector3(0.09f, 0.012f, 0.012f), FurnitureTone.Metal);
                    if (on)
                    {
                        Add(pieces, tap + new Vector3(inward * 0.15f, -0.01f, 0f), new Vector3(0.008f, 0.095f, 0.008f), FurnitureTone.Water);
                    }
                }
                else if (piece.Kind == FurnitureKind.Hob)
                {
                    Add(pieces, new Vector3(c.X, piece.Top + 0.004f, c.Z), new Vector3(h.X * 0.75f, 0.004f, h.Z * 0.8f), FurnitureTone.Dark);
                    for (var side = -1f; side <= 1f; side += 2f)
                    {
                        var burner = new Vector3(c.X, piece.Top + 0.016f, c.Z + (side * h.Z * 0.4f));
                        Add(pieces, burner, new Vector3(0.055f, 0.008f, 0.055f), FurnitureTone.Metal);
                        if (on)
                        {
                            Add(pieces, burner + new Vector3(0f, 0.023f, 0f), new Vector3(0.04f, 0.015f, 0.04f), FurnitureTone.Flame);
                        }
                    }
                }

                break;
            case FurnitureKind.Table:
                Add(pieces, Low(piece.Top - Top, piece.Top), h with { Y = Top * 0.5f }, FurnitureTone.Worktop);
                Add(pieces, Low(piece.Bottom, piece.Top - Top), new Vector3(0.03f, (piece.Top - Top - piece.Bottom) * 0.5f, 0.03f), FurnitureTone.Metal);
                break;
            case FurnitureKind.Bench:
                var seat = piece.Seat > 0f ? piece.Seat : piece.Bottom + ((piece.Top - piece.Bottom) * 0.45f);
                Add(pieces, Low(piece.Bottom, seat - 0.08f), h with { Y = (seat - 0.08f - piece.Bottom) * 0.5f }, FurnitureTone.Wood);
                Add(pieces, Low(seat - 0.08f, seat), h with { Y = 0.04f }, FurnitureTone.Fabric);
                Add(pieces, Low(seat, piece.Top) + (back * (h - new Vector3(0.05f))), new Vector3(back.X != 0f ? 0.05f : h.X, (piece.Top - seat) * 0.5f, back.X != 0f ? h.Z : 0.05f), FurnitureTone.Fabric);
                for (var end = -1f; piece.Wraps && end <= 1f; end += 2f)
                {
                    // Short of the back itself: no two faces meet.
                    var along = back.X != 0f ? Vector3.UnitZ : Vector3.UnitX;
                    var away = Vector3.Abs(back);
                    Add(pieces, Low(seat, piece.Top) + (along * end * (h - new Vector3(0.05f))) - (back * 0.05f), (along * 0.05f) + (away * (h - new Vector3(0.05f))) + new Vector3(0f, (piece.Top - seat) * 0.5f, 0f), FurnitureTone.Fabric);
                }

                break;
            case FurnitureKind.Shower:
                var head = ShowerHead(piece);
                Add(pieces, Low(piece.Bottom, piece.Bottom + 0.03f) with { Z = head.Z }, new Vector3(h.X - 0.02f, 0.015f, h.Z - MathF.Abs(head.Z - c.Z) - 0.035f), FurnitureTone.Panel);
                for (var end = -1f; end <= 1f; end += 2f)
                {
                    Add(pieces, c + new Vector3(0f, 0f, end * (h.Z - 0.015f)), h with { Z = 0.015f }, FurnitureTone.Wood);
                }

                Add(pieces, new Vector3(head.X - (inward * 0.12f), head.Y - 0.35f, head.Z), new Vector3(0.012f, 0.38f, 0.012f), FurnitureTone.Metal);
                Add(pieces, head, new Vector3(0.12f, 0.012f, 0.07f), FurnitureTone.Metal);
                if (on)
                {
                    var fall = (head.Y - piece.Bottom - 0.02f) * 0.5f; // From inside the head to inside the tray: no two faces meet.
                    for (var jet = 0; jet < 4; jet++)
                    {
                        Add(pieces, head + new Vector3((jet & 1) == 0 ? -0.05f : 0.07f, -fall, (jet & 2) == 0 ? -0.045f : 0.045f), new Vector3(0.006f, fall, 0.006f), FurnitureTone.Water);
                    }
                }

                break;
            case FurnitureKind.Toilet:
                const float Tank = 0.14f; // Deep.
                var rim = piece.Bottom + 0.4f;
                var size = Vector3.Abs(back);
                Add(pieces, Low(piece.Bottom, piece.Top) + (back * (h - new Vector3(Tank * 0.5f))), (((Vector3.One - size) * h * 0.95f) + (size * Tank * 0.5f)) with { Y = h.Y }, FurnitureTone.Panel);
                Add(pieces, Low(piece.Bottom, rim) - (back * Tank * 0.5f), (h - (size * Tank * 0.5f) - ((Vector3.One - size) * 0.04f)) with { Y = (rim - piece.Bottom) * 0.5f }, FurnitureTone.Panel);
                Add(pieces, Low(rim, rim + 0.03f) - (back * Tank * 0.5f), (h - (size * Tank * 0.5f) - ((Vector3.One - size) * 0.02f)) with { Y = 0.015f }, FurnitureTone.Worktop);
                break;
            case FurnitureKind.Lamp:
                Add(pieces, c, h, FurnitureTone.Lamp);
                break;
            default:
                Add(pieces, c, h, FurnitureTone.Wood);
                break;
        }

        return count;

        Vector3 Low(float bottom, float top) => c with { Y = (bottom + top) * 0.5f };

        void Add(Span<FurniturePiece> to, Vector3 center, Vector3 half, FurnitureTone tone) => to[count++] = new FurniturePiece(center, half, tone);
    }

    /// <summary>
    /// What one points at to switch a piece on or off: the fittings, not the whole of it.
    /// </summary>
    public static (Vector3 Center, Vector3 HalfExtents) Fittings(FurnitureDefinition piece)
    {
        var c = piece.Center;
        var h = piece.HalfExtents;
        return piece.Kind switch
        {
            FurnitureKind.Shower => (ShowerHead(piece) - new Vector3(0f, 0.35f, 0f), new Vector3(0.12f, 0.42f, 0.12f)),
            FurnitureKind.Lamp => (c, h + new Vector3(0.08f, 0.02f, 0.08f)),
            _ => (new Vector3(c.X, piece.Top + 0.02f, c.Z), new Vector3(h.X, 0.16f, h.Z)),
        };
    }

    /// <summary>On the outer wall, over the middle of the tray, no higher than one reaches.</summary>
    private static Vector3 ShowerHead(FurnitureDefinition piece)
    {
        var c = piece.Center;
        var outward = c.X > 0f ? 1f : -1f;
        return new Vector3(c.X + (outward * (piece.HalfExtents.X - 0.15f)), MathF.Min(piece.Top - 0.12f, piece.Bottom + 2.05f), piece.HeadForward is { } forward ? -forward : c.Z);
    }
}
