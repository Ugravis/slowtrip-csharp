using System.Numerics;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>
/// Driver's place, left-hand drive: the seat, the floor and pedals under the feet, and the steering wheel. The
/// eyes follow from the seated adult (<see cref="SeatedBody"/>), so the first-person view always matches the
/// body seen from outside. Defaults suit a pickup.
/// </summary>
public sealed record DriverDefinition
{
    /// <summary>Lateral distance of the seat's middle from the centreline, to the left.</summary>
    public float Offset { get; set; } = 0.37f;

    /// <summary>Height of the driver's hip joint above the ground: about 9 cm over the pressed cushion.</summary>
    public float SeatHeight { get; set; } = 0.9f;

    /// <summary>Distance of the hip joint ahead of the origin (negative behind).</summary>
    public float SeatForward { get; set; }

    /// <summary>Lean of the backrest from the vertical, degrees: about 10 in a truck, 35 in a race car.</summary>
    public float Recline { get; set; } = 22f;

    /// <summary>Height above the ground of the floor under the heels.</summary>
    public float FloorHeight { get; set; } = 0.64f;

    /// <summary>What the seat stands on, height above the ground: a housing under it. Null for the floor.</summary>
    public float? SeatBase { get; init; }

    /// <summary>Distance of the ankles ahead of the origin, feet on the pedals.</summary>
    public float PedalForward { get; set; } = 0.72f;

    public SeatShape Seat { get; set; }

    public SteeringWheelDefinition Wheel { get; set; } = new();

    /// <summary>Middle of the hips in vehicle space (X right, Y up, -Z forward).</summary>
    public Vector3 Hip => new(-Offset, SeatHeight, -SeatForward);

    /// <summary>Unit vector up the backrest.</summary>
    public Vector3 BackDirection
    {
        get
        {
            var (sin, cos) = MathF.SinCos(Recline * (MathF.PI / 180f));
            return new Vector3(0f, cos, sin);
        }
    }

    /// <summary>Base of the neck, in vehicle space.</summary>
    public Vector3 TorsoTop => Hip + (BackDirection * SeatedBody.TorsoLength);

    /// <summary>What the head turns about, at the top of the neck, in vehicle space. The head is upright whatever the recline.</summary>
    public Vector3 NeckPivot => TorsoTop + new Vector3(0f, SeatedBody.NeckRise, 0f);

    /// <summary>Between the eyes, looking ahead, in vehicle space.</summary>
    public Vector3 EyePosition => NeckPivot + new Vector3(0f, SeatedBody.EyeRise, -SeatedBody.EyeReach);
}

public enum SeatShape
{
    Standard,

    /// <summary>Race seat: raised sides hold the hips and shoulders.</summary>
    Bucket,
}

public enum SteeringWheelShape
{
    /// <summary>Three spokes.</summary>
    Round,

    /// <summary>Flattened at the top and bottom, two spokes, as in race cars.</summary>
    Flattened,
}

/// <summary>Steering wheel, straight ahead of the driver.</summary>
public sealed record SteeringWheelDefinition
{
    /// <summary>Height of its centre above the ground.</summary>
    public float Height { get; set; } = 1.24f;

    /// <summary>Distance of its centre ahead of the origin (negative behind).</summary>
    public float Forward { get; set; } = 0.28f;

    /// <summary>To the middle of the rim.</summary>
    public float Radius { get; set; } = 0.19f;

    /// <summary>Lean of the rim's plane from the vertical, top away from the driver, degrees: 10 in a race car, over 40 in a truck.</summary>
    public float Tilt { get; set; } = 26f;

    /// <summary>Of the rim.</summary>
    public float Thickness { get; set; } = 0.036f;

    /// <summary>
    /// Turn of the wheel from centre to lock, degrees. Less than on a real one: the keyboard goes to lock in a
    /// fraction of a second (<see cref="HandlingDefinition.SteerRate"/>), and hands have to follow.
    /// </summary>
    public float LockAngle { get; set; } = 270f;

    public SteeringWheelShape Shape { get; set; }
}

/// <summary>Of the driver's seat, from the hip joints, meters.</summary>
public static class SeatSize
{
    public const float HalfWidth = 0.25f;

    /// <summary>Sides of a <see cref="SeatShape.Bucket"/>, outside the seat's width.</summary>
    public const float BolsterHalfWidth = 0.03f;

    /// <summary>Front of the cushion.</summary>
    public const float CushionAhead = 0.36f;

    /// <summary>Top of the backrest, along the back...</summary>
    public const float BackTop = SeatedBody.TorsoLength + 0.12f;

    /// <summary>...and its far side, behind it.</summary>
    public const float BackReach = 0.2f;
}

/// <summary>Proportions of the seated 1.80 m adult, meters.</summary>
public static class SeatedBody
{
    /// <summary>Hip joint to the base of the neck, along the back.</summary>
    public const float TorsoLength = 0.52f;

    /// <summary>Base of the neck to the point the head turns about.</summary>
    public const float NeckRise = 0.13f;

    /// <summary>Eyes above that point...</summary>
    public const float EyeRise = 0.08f;

    /// <summary>...and ahead of it.</summary>
    public const float EyeReach = 0.1f;

    /// <summary>Middle of the head above the base of the neck.</summary>
    public const float HeadRise = 0.205f;

    public const float HeadRadius = 0.125f;

    /// <summary>Shoulder joints: below the base of the neck along the back, and either side of it.</summary>
    public const float ShoulderDrop = 0.06f;

    public const float ShoulderHalfWidth = 0.21f;
    public const float UpperArm = 0.3f;

    /// <summary>Elbow to the middle of the closed hand, wrist straight.</summary>
    public const float Forearm = 0.34f;

    /// <summary>Wrist to the middle of the closed hand.</summary>
    public const float Hand = 0.07f;

    public const float HipHalfWidth = 0.095f;
    public const float Thigh = 0.44f;
    public const float Shin = 0.42f;

    /// <summary>Ankle above the floor.</summary>
    public const float AnkleHeight = 0.09f;
}
