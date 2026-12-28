using System.Numerics;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>
/// A bed that tips about an axis across the vehicle, raised by hydraulic rams, with or without a tailgate. Any vehicle whose goods lie in one box may
/// have one; how it moves is in <see cref="Simulation.Tipper"/>.
/// </summary>
public sealed record TipperDefinition
{
    /// <summary>The bed, lowered. It is no part of <see cref="ChassisDefinition.Boxes"/>.</summary>
    public required BodyBoxDefinition Bed { get; init; }

    /// <summary>Under its floor; null for a bed right on the frame.</summary>
    public BedBeamsDefinition? Beams { get; init; }

    /// <summary>Height of the axis it turns about.</summary>
    public required float PivotHeight { get; init; }

    /// <summary>The axis, distance ahead of the origin.</summary>
    public required float PivotForward { get; init; }

    /// <summary>Highest it goes, degrees.</summary>
    public float MaxAngle { get; set; } = 50f;

    /// <summary>Of the empty bed, part of the vehicle's: its weight goes with it, kg.</summary>
    public required float Mass { get; init; }

    /// <summary>What raises it. They all follow the first one, whose course sets the angle.</summary>
    public required RamDefinition[] Rams { get; init; }

    /// <summary>How fast the rams come out, m/s: the flow of the pump.</summary>
    public float RaiseSpeed { get; set; } = 0.1f;

    /// <summary>How fast they go back in, m/s: the rod takes some of the room, less oil does.</summary>
    public float LowerSpeed { get; set; } = 0.12f;

    /// <summary>At its rear end; null for an open one.</summary>
    public TailgateDefinition? Tailgate { get; init; }

    /// <summary>Its rear end, distance ahead of the origin.</summary>
    public float BedRear => Bed.Forward - (Bed.Length * 0.5f);

    /// <summary>One of the <see cref="Beams"/>, 0 left, 1 right, the bed lowered.</summary>
    public (Vector3 Center, Vector3 HalfExtents) Beam(int side)
    {
        var front = Bed.Forward + (Bed.Length * 0.5f);
        var half = new Vector3(Beams!.Width, Beams.Height, front - PivotForward) * 0.5f;
        return (new Vector3(Bed.Offset + (side == 0 ? -Beams.Offset : Beams.Offset), Bed.Bottom - half.Y, half.Z - front), half);
    }

    /// <summary>In vehicle space.</summary>
    public Vector3 Pivot => new(0f, PivotHeight, -PivotForward);

    /// <summary>Highest angle, radians.</summary>
    public float Highest => MaxAngle * (MathF.PI / 180f);

    /// <summary>Takes what goes with the bed from where it is lowered to where it is at <paramref name="angle"/>, in vehicle space.</summary>
    public Matrix4x4 Tilt(float angle) => Matrix4x4.CreateRotationX(angle, Pivot);

    /// <summary>Hinge of the tailgate: along the top of the bed's rear end, in vehicle space, lowered.</summary>
    public Vector3 Hinge => new(Bed.Offset, Bed.Top, -BedRear - (TailgateDefinition.Thickness * 0.5f));

    /// <summary>Takes the tailgate from where it is shut to where it is <paramref name="open"/>, radians, the bed lowered.</summary>
    public Matrix4x4 Swing(float open) => Matrix4x4.CreateRotationX(-open, Hinge);

    /// <summary>The tailgate, shut, the bed lowered.</summary>
    public (Vector3 Center, Vector3 HalfExtents) Gate
    {
        get
        {
            var half = new Vector3(Bed.Width, Bed.Top - Bed.Bottom, TailgateDefinition.Thickness) * 0.5f;
            return (Hinge - new Vector3(0f, half.Y, 0f), half);
        }
    }
}

/// <summary>
/// Two beams under a bed, along it, from its front to its axis: they hold it off the frame, and leave the room for a ram between them. Looks only.
/// </summary>
public sealed record BedBeamsDefinition
{
    /// <summary>From the middle of the bed to the middle of each, m.</summary>
    public required float Offset { get; init; }

    public required float Width { get; init; }

    public required float Height { get; init; }
}

/// <summary>
/// A hydraulic ram between two anchors, one on what holds it, one on what it moves: a barrel and the one rod that comes out of it. Where it is and how
/// long, at any moment, is in <see cref="Simulation.RamLinkage"/>.
/// </summary>
public sealed record RamDefinition
{
    /// <summary>Anchor of the barrel, which only pivots there.</summary>
    public required PathPointDefinition Base { get; init; }

    /// <summary>Anchor of the rod, on what it moves, all the way in.</summary>
    public required PathPointDefinition Tip { get; init; }

    /// <summary>Of the barrel, m.</summary>
    public float Radius { get; init; } = 0.07f;

    /// <summary>Of the rod, m.</summary>
    public float RodRadius => Radius * 0.6f;

    /// <summary>Least of its length that is neither course nor rod: ends, piston, guide, m.</summary>
    public const float LeastDeadLength = 0.25f;

    /// <summary>From the end of the barrel to the rod's anchor, all the way in, m.</summary>
    public const float RodEnd = 0.1f;
}

/// <summary>A gate hinged along its top: it hangs plumb by its own weight as the bed tips, and is latched while the bed is down.</summary>
public sealed record TailgateDefinition
{
    /// <summary>m.</summary>
    public const float Thickness = 0.05f;

    /// <summary>Widest it opens, degrees.</summary>
    public float MaxAngle { get; set; } = 100f;
}
