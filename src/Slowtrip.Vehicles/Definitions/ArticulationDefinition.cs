using System.Numerics;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>
/// A vehicle in two frames joined by an upright hinge, which steers by folding itself: its wheels do not turn on their axles. The main frame is the one
/// the rest of the definition describes, with the cab; this one describes the other, the hinged one, straight ahead. Which axles go with it follows from
/// which side of the hinge its weight is on. How it folds is in <see cref="Simulation.Articulation"/>.
/// </summary>
public sealed record ArticulationDefinition
{
    /// <summary>The hinge, distance ahead of the origin.</summary>
    public float Forward { get; init; }

    /// <summary>Furthest it folds either way, degrees.</summary>
    public float MaxAngle { get; set; } = 40f;

    /// <summary>Fastest it folds, standing, degrees per second.</summary>
    public float Rate { get; set; } = 28f;

    /// <summary>Fastest it straightens, by itself once it rolls and the driver no longer steers, or as they steer back, degrees per second.</summary>
    public float ReturnRate { get; set; } = 40f;

    /// <summary>How fast it gets there, and stops, degrees per second squared.</summary>
    public float Acceleration { get; set; } = 90f;

    /// <summary>Most the rams push the frames round, N·m.</summary>
    public required float Torque { get; init; }

    /// <summary>Of the hinged frame with its axles, part of the vehicle's, kg.</summary>
    public required float Mass { get; init; }

    public required float CenterOfMassHeight { get; init; }

    /// <summary>Distance ahead of the origin.</summary>
    public required float CenterOfMassForward { get; init; }

    /// <summary>What the hinged frame is made of: it collides and shows as they are.</summary>
    public required BodyBoxDefinition[] Boxes { get; init; }

    /// <summary>Looks only: what folds it, from the main frame to the hinged one, one each side.</summary>
    public required RamDefinition[] Rams { get; init; }

    /// <summary>Looks only: heights of the two plates the hinge pin goes through.</summary>
    public required float LowerPlate { get; init; }

    public required float UpperPlate { get; init; }

    /// <summary>
    /// Furthest the hinged frame rolls either way from the main one, about a bearing along the vehicle, degrees: each follows the bank it is on. 0 for a
    /// hinge that only steers.
    /// </summary>
    public float MaxRoll { get; init; }

    /// <summary>Height of that bearing.</summary>
    public float RollHeight { get; init; }

    /// <summary>What its seals and hoses resist rolling with, N·m.</summary>
    public float RollFriction { get; init; }

    /// <summary>What the brake on it holds once the vehicle is parked, N·m: it comes in by itself.</summary>
    public float RollLock { get; init; }

    /// <summary>Of the joint between the two frames, that steers with the hinged one and does not roll, part of the vehicle's, kg. Only with <see cref="MaxRoll"/>.</summary>
    public float JointMass { get; init; }

    /// <summary>The hinged frame is the one ahead.</summary>
    public bool HingedAhead => CenterOfMassForward > Forward;

    /// <summary>In vehicle space, on the ground.</summary>
    public Vector3 Pivot => new(0f, 0f, -Forward);

    /// <summary>Furthest, radians.</summary>
    public float Most => MaxAngle * (MathF.PI / 180f);

    /// <summary>Furthest it rolls, radians.</summary>
    public float MostRoll => MaxRoll * (MathF.PI / 180f);

    /// <summary>Where the two axes meet, in vehicle space.</summary>
    public Vector3 RollPivot => Pivot with { Y = RollHeight };

    public Vector3 CenterOfMass => new(0f, CenterOfMassHeight, -CenterOfMassForward);

    /// <summary>Ends of the hinged frame, distance ahead of the origin.</summary>
    public (float Front, float Rear) Ends => BodyBoxDefinition.Ends(Boxes);

    /// <summary>Looks only: ends of its rails, distances ahead of the origin, from its hinge pin to its far end.</summary>
    public (float Front, float Rear) Rails => HingedAhead ? (Ends.Front - ChassisDefinition.FrameInset, Forward) : (Forward, Ends.Rear + ChassisDefinition.FrameInset);

    /// <summary>What goes with the hinged frame turns by that about +Y when the vehicle is folded by <paramref name="angle"/>, radians, positive to steer right.</summary>
    public float Yaw(float angle) => HingedAhead ? -angle : angle;

    /// <summary>Takes what goes with the hinged frame from where it is straight ahead to where it is at <paramref name="angle"/>, in vehicle space.</summary>
    public Matrix4x4 Turn(float angle) => Matrix4x4.CreateRotationY(Yaw(angle), Pivot);

    /// <summary>The same rolled by <paramref name="roll"/> too, radians about +Z: about its own length, wherever it points.</summary>
    public Matrix4x4 Turn(float angle, float roll) => roll == 0f ? Turn(angle) : Matrix4x4.CreateRotationZ(roll, RollPivot) * Turn(angle);

    /// <summary>The turn alone.</summary>
    public Quaternion Rotation(float angle, float roll)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw(angle));
        return roll == 0f ? turn : turn * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll);
    }

    /// <summary>Length of a ram, anchor to anchor, as far in as it goes: with the vehicle folded all the way to its side.</summary>
    public float ShutLength(RamDefinition ram) => MathF.Min(LengthAt(ram, Most), LengthAt(ram, -Most));

    /// <summary>The same at an angle, radians.</summary>
    public float LengthAt(RamDefinition ram, float angle) => Vector3.Distance(ram.Base.Position, Vector3.Transform(ram.Tip.Position, Turn(angle)));
}
