using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Interiors;

/// <summary>Where the leaves and the slope into a door are, from closed (0) to open (1), in vehicle space. Allocation-free.</summary>
public static class DoorShape
{
    public const int MaxLeaves = 2;

    /// <summary>How far the slope reaches out of the body.</summary>
    public const float SlopeReach = 0.65f;

    private const float Half = 0.02f; // Of a leaf's thickness.
    private const float SlideOut = 0.09f; // Clear of the body's side.
    private const float SlideOutShare = 0.18f; // Of the motion.
    private const float SlideGap = 0.03f;
    private const float WidestSwing = 105f * MathF.PI / 180f;
    /// <summary>Of a leaf hinged outside, pushed out as far as it goes, in shares of its opening: half a turn.</summary>
    public const float Widest = MathF.PI / WidestSwing;

    private const float QuarterTurn = MathF.PI * 0.5f;
    private const float InnerHalf = 0.012f; // As Half, inside.
    private const float Underground = 0.25f; // m: the slope goes on that far, for ground lower than under the wheels.
    private const float SlopeThickness = 0.06f;

    /// <summary>One leaf, its thin side across the wall it closes. Past open, one hinged outside folds back, up to <see cref="Widest"/>.</summary>
    public static ColliderBox Leaf(VehicleDefinition d, DoorDefinition door, int leaf, float open)
    {
        var room = d.Interior!;
        var middle = (room.Floor + door.Top) * 0.5f;
        var halfHeight = (door.Top - room.Floor) * 0.5f;
        switch (door.Kind)
        {
            case DoorKind.Sliding:
                {
                    var side = door.Side == VehicleSide.Left ? -1f : 1f;
                    var step = MathF.Min(open / SlideOutShare, 1f) * SlideOut;
                    var slide = MathF.Max(open - SlideOutShare, 0f) / (1f - SlideOutShare) * (door.Width + SlideGap);
                    return new ColliderBox(new Vector3(side * (d.CabHalfWidth - Half + step), middle, -door.Forward + slide), new Vector3(Half, halfHeight, door.Width * 0.5f));
                }

            case DoorKind.HingedPair:
                {
                    var side = leaf == 0 ? -1f : 1f;
                    var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, side * open * WidestSwing);
                    var hinge = new Vector3(side * door.Width * 0.5f, middle, RearFace(d) - Half);
                    return new ColliderBox(hinge + Vector3.Transform(new Vector3(-side * door.Width * 0.25f, 0f, 0f), turn), new Vector3(door.Width * 0.25f, halfHeight, Half)) { Rotation = turn };
                }

            case DoorKind.HingedSide:
                {
                    var side = door.Side == VehicleSide.Left ? -1f : 1f;
                    var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, side * open * WidestSwing);
                    var hinge = new Vector3(side * (d.CabHalfWidth - Half), middle, -door.Forward - (door.Width * 0.5f));
                    return new ColliderBox(hinge + Vector3.Transform(new Vector3(0f, 0f, door.Width * 0.5f), turn), new Vector3(Half, halfHeight, door.Width * 0.5f)) { Rotation = turn };
                }

            default:
                {
                    var inward = door.Offset > 0f ? -1f : 1f;
                    var angle = door.HingedAhead ? MathF.PI + (inward * open * QuarterTurn) : -inward * open * QuarterTurn; // Its free end is always the same.
                    var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle);
                    var hinge = new Vector3(door.Offset, middle, -door.Forward + (door.Width * (door.HingedAhead ? -0.5f : 0.5f)));
                    return new ColliderBox(hinge + Vector3.Transform(new Vector3(0f, 0f, -door.Width * 0.5f), turn), new Vector3(InnerHalf, halfHeight, door.Width * 0.5f)) { Rotation = turn };
                }
        }
    }

    /// <summary>The outer face of an outer door's leaf, or opening, as a flat box: how it is drawn, like the walls.</summary>
    public static ColliderBox Face(DoorDefinition door, in ColliderBox leaf)
    {
        const float Flat = 0.001f;
        var out0 = door.Kind == DoorKind.HingedPair ? new Vector3(0f, 0f, leaf.HalfExtents.Z) : new Vector3(door.Side == VehicleSide.Left ? -leaf.HalfExtents.X : leaf.HalfExtents.X, 0f, 0f);
        var half = door.Kind == DoorKind.HingedPair ? leaf.HalfExtents with { Z = Flat } : leaf.HalfExtents with { X = Flat };
        return leaf with { Center = leaf.Center + Vector3.Transform(out0, leaf.Rotation), HalfExtents = half };
    }

    /// <summary>What a pull on a leaf hinged outside does to it, in openings per second squared: a uniform board on its hinge.</summary>
    public static float SwingPull(DoorDefinition door, int leaf, float open, Vector3 pull)
    {
        var (sin, cos) = MathF.SinCos(open * WidestSwing);
        var side = (door.Kind == DoorKind.HingedPair ? leaf == 0 : door.Side == VehicleSide.Left) ? -1f : 1f;
        var tangent = door.Kind == DoorKind.HingedPair ? new Vector3(side * sin, 0f, cos) : new Vector3(side * cos, 0f, -sin); // Where its free end goes as it opens.
        return 1.5f * Vector3.Dot(pull, tangent) / (door.Width / door.LeafCount) / WidestSwing;
    }

    /// <summary>The opening itself, as a thin box.</summary>
    public static ColliderBox Opening(VehicleDefinition d, DoorDefinition door)
    {
        var closed = Leaf(d, door, 0, 0f);
        return door.Kind == DoorKind.HingedPair
            ? new ColliderBox(closed.Center with { X = 0f }, closed.HalfExtents with { X = door.Width * 0.5f })
            : closed;
    }

    /// <summary>
    /// The slope people walk up into a door, seen by nobody. It rises from the ground as the door opens, to lift whoever stands
    /// there rather than throw them. Out of the way, in the floor, when closed.
    /// </summary>
    public static ColliderBox Slope(VehicleDefinition d, DoorDefinition door, float open)
    {
        var floor = d.Interior!.Floor;
        open = Math.Clamp(open, 0f, 1f);
        if (open <= 0f)
        {
            return new ColliderBox(new Vector3(0f, floor - 0.1f, -d.Chassis.BodyForward), new Vector3(0.01f));
        }

        var rise = floor * open * open * (3f - (2f * open));
        var angle = MathF.Atan2(rise, SlopeReach);
        var (sin, cos) = MathF.SinCos(angle);
        var reach = SlopeReach + (Underground / MathF.Max(MathF.Tan(angle), 0.4f));
        var across = door.Width * 0.5f;
        var half = reach / cos * 0.5f;
        var down = new Vector2(cos, -sin); // Outwards, up.
        var middle = new Vector2(0f, rise) + (down * half) - (new Vector2(sin, cos) * SlopeThickness * 0.5f);
        if (door.Side == VehicleSide.Rear)
        {
            return new ColliderBox(new Vector3(0f, middle.Y, RearFace(d) + middle.X), new Vector3(across, SlopeThickness * 0.5f, half))
            {
                Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle),
                Stairs = true,
            };
        }

        var side = door.Side == VehicleSide.Left ? -1f : 1f;
        return new ColliderBox(new Vector3(side * ((d.Chassis.Width * 0.5f) + middle.X), middle.Y, -door.Forward), new Vector3(half, SlopeThickness * 0.5f, across))
        {
            Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -side * angle),
            Stairs = true,
        };
    }

    private static float RearFace(VehicleDefinition d) => -d.Chassis.BodyForward + (d.Chassis.Length * 0.5f);
}
