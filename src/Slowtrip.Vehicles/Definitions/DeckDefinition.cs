using System.Numerics;
using Slowtrip.Physics;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>Where the ramps of a <see cref="DeckDefinition"/> wait.</summary>
public enum RampStow
{
    /// <summary>In slots right under the floor: they slide out, then come down.</summary>
    Under,

    /// <summary>Folded up at the rear end of the floor.</summary>
    Upright,
}

/// <summary>
/// The floor of a trailer that carries vehicles. It covers the body, whose top it is (<see cref="ChassisDefinition.BeltHeight"/>),
/// and its <see cref="ChassisDefinition.Neck"/> if any; two ramps at the rear lead to it.
/// </summary>
public sealed record DeckDefinition
{
    /// <summary>Most it carries, kg.</summary>
    public required int MaxWeight { get; init; }

    /// <summary>Half the width left open between two runways; 0 for a whole floor.</summary>
    public float OpenHalfWidth { get; init; }

    public required RampsDefinition Ramps { get; init; }

    /// <summary>Way along the floor of the inner ramps, from it up to the neck, on which they fold; 0 without a neck.</summary>
    public float NeckRampLength { get; init; }

    /// <summary>What wheels ride on, in vehicle space, but for the ramps: the floor or its two runways, and the neck.</summary>
    public ColliderBox[] Floors(ChassisDefinition chassis)
    {
        var c = chassis;
        var half = new Vector3(c.Width * 0.5f, (c.BeltHeight - c.CollisionBottom) * 0.5f, c.LowerLength * 0.5f);
        var center = new Vector3(0f, c.CollisionBottom + half.Y, -c.LowerForward);
        var boxes = new List<ColliderBox>();
        if (OpenHalfWidth > 0f)
        {
            var runway = (half.X - OpenHalfWidth) * 0.5f;
            boxes.Add(new ColliderBox(center with { X = -OpenHalfWidth - runway }, half with { X = runway }));
            boxes.Add(new ColliderBox(center with { X = OpenHalfWidth + runway }, half with { X = runway }));
        }
        else
        {
            boxes.Add(new ColliderBox(center, half));
        }

        if (c.Neck is { } neck)
        {
            boxes.AddRange(neck.Boxes(c));
        }

        return [.. boxes];
    }

    private const float RampSink = 0.02f; // m between the floor's underside and a ramp under it.

    /// <summary>A ramp in vehicle space. <paramref name="side"/>: 0 left, 1 right.</summary>
    /// <param name="slid">Out of its slot under the floor, 0 to 1.</param>
    /// <param name="hooked">Its near end raised onto its hinge, 0 to 1.</param>
    /// <param name="angle">See <see cref="Board"/>.</param>
    public ColliderBox Ramp(ChassisDefinition chassis, int side, float slid, float hooked, float angle) =>
        Board(RampEnd(chassis, side, slid, hooked), angle, Ramps.Length, Ramps.Width, Ramps.Thickness);

    /// <summary>Middle of the hinge of a ramp, in vehicle space.</summary>
    public Vector3 RampHinge(ChassisDefinition chassis, int side) =>
        new((side == 0 ? -1f : 1f) * Ramps.Offset, chassis.BeltHeight, -chassis.BodyForward + (chassis.Length * 0.5f));

    /// <summary>Where the near end of a ramp is: on its hinge, or on its way there from its slot under the floor.</summary>
    public Vector3 RampEnd(ChassisDefinition chassis, int side, float slid, float hooked)
    {
        var end = RampHinge(chassis, side);
        if (Ramps.Stow == RampStow.Under)
        {
            var sunk = chassis.BeltHeight - chassis.CollisionBottom - Ramps.Thickness - RampSink;
            end += new Vector3(0f, -sunk * (1f - hooked), -Ramps.Length * (1f - slid));
        }

        return end;
    }

    /// <summary>Angle of a ramp whose far end is on level ground under the trailer.</summary>
    public float RampDown(ChassisDefinition chassis) => -MathF.Asin(MathF.Min(chassis.BeltHeight / Ramps.Length, 1f));

    /// <summary>Length of the ramps up to the neck.</summary>
    public float NeckRampReach(ChassisDefinition chassis) =>
        MathF.Sqrt((NeckRampLength * NeckRampLength) + MathF.Pow(chassis.Neck!.Top - chassis.BeltHeight, 2f));

    /// <summary>Angle of the ramps up to the neck, down: their far end lies on the floor, all its thickness over it.</summary>
    public float NeckRampDown(ChassisDefinition chassis) =>
        -MathF.Asin((chassis.Neck!.Top - chassis.BeltHeight - Ramps.Thickness) / NeckRampReach(chassis));

    /// <summary>One of the ramps up to the neck, in vehicle space. <paramref name="side"/>: 0 left, 1 right.</summary>
    public ColliderBox NeckRamp(ChassisDefinition chassis, int side, float angle) =>
        Board(new Vector3((side == 0 ? -1f : 1f) * Ramps.Offset, chassis.Neck!.Top, -chassis.Neck.RearForward(chassis)), angle, NeckRampReach(chassis), Ramps.Width, Ramps.Thickness);

    /// <summary>
    /// A board hinged at <paramref name="hinge"/>, the front end of its upper face when it lies level to the rear.
    /// </summary>
    /// <param name="angle">Radians its far end is turned up from there: past a quarter turn it leans forward.</param>
    public static ColliderBox Board(Vector3 hinge, float angle, float length, float width, float thickness)
    {
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -angle);
        return new ColliderBox(hinge + Vector3.Transform(new Vector3(0f, -thickness * 0.5f, length * 0.5f), rotation), new Vector3(width, thickness, length) * 0.5f) { Rotation = rotation };
    }
}

/// <summary>A pair of loading ramps, hinged to the rear end of the floor.</summary>
public sealed record RampsDefinition
{
    public required RampStow Stow { get; init; }

    public required float Length { get; init; }

    public required float Width { get; init; }

    /// <summary>Distance of the middle of each from the centreline.</summary>
    public required float Offset { get; init; }

    public float Thickness { get; set; } = 0.08f;
}

/// <summary>The raised front of a trailer, over what tows it.</summary>
public sealed record NeckDefinition
{
    /// <summary>Of the drop from the neck to the floor behind it; 0 for a body that comes straight down.</summary>
    public float DropLength { get; set; } = 0.22f;

    /// <summary>Dev visual: how much its top front edge is cut back, as far down as along; 0 for a square nose.</summary>
    public float Rake { get; init; }

    public required float Length { get; init; }

    public required float Bottom { get; init; }

    public required float Top { get; init; }

    /// <summary>Distance of its rear end ahead of the origin.</summary>
    public float RearForward(ChassisDefinition chassis) => chassis.BodyForward + (chassis.Length * 0.5f) - Length;

    /// <summary>The neck and its drop, in vehicle space.</summary>
    /// <param name="carriesWheels">Vehicles drive on it.</param>
    public ColliderBox[] Boxes(ChassisDefinition chassis, bool carriesWheels = true)
    {
        var rear = RearForward(chassis);
        ColliderBox[] drop = DropLength > 0f ? [Between(chassis.CollisionBottom, rear, DropLength)] : [];
        return [Between(Bottom, rear, Length), .. drop];

        ColliderBox Between(float bottom, float from, float length) =>
            new(new Vector3(0f, (bottom + Top) * 0.5f, -from - (length * 0.5f)), new Vector3(chassis.Width * 0.5f, (Top - bottom) * 0.5f, length * 0.5f)) { CarriesWheels = carriesWheels };
    }
}
