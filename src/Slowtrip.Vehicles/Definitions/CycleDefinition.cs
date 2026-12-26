using System.Numerics;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>
/// What makes a vehicle a bicycle: its rider, who balances and pedals it, and the shape of its frame.
/// <para>
/// Its two axles have one wheel each, simulated as two halves on the same spot (a <see cref="AxleDefinition.Track"/> of 0): everything
/// given per wheel (stiffness, damping, inertia, brakes) is that of one half.
/// </para>
/// </summary>
public sealed record CycleDefinition
{
    /// <summary>Always part of the weight simulated, on the bike or not: springs and balance are set for it. kg.</summary>
    public float RiderMass { get; set; } = 75f;

    /// <summary>Hardest turn the rider dares, g...</summary>
    public float Cornering { get; set; } = 0.7f;

    /// <summary>...and how far the bike leans in it, degrees. Less than the turn asks for: the rider does the rest by moving over.</summary>
    public float MaxLean { get; set; } = 24f;

    /// <summary>Lean to the left at rest, degrees: on its stand, or on the rider's foot.</summary>
    public float RestLean { get; set; } = 7f;

    /// <summary>What the rider keeps up, W...</summary>
    public required float Power { get; init; }

    /// <summary>...and gives standing on the pedals.</summary>
    public required float SprintPower { get; init; }

    /// <summary>Most the rider pushes the cranks with, over a turn, N·m.</summary>
    public float CrankTorque { get; set; } = 75f;

    /// <summary>How high a hop takes the bike, m.</summary>
    public float HopHeight { get; set; } = 0.15f;

    /// <summary>Turns of the rear wheel per turn of the cranks, easiest first.</summary>
    public required float[] Gears { get; init; }

    public CrankDefinition Crank { get; set; } = new();

    /// <summary>How far the rider stands to the left of the saddle when stopped, m: it is too high to stay on it.</summary>
    public float StopBeside { get; set; }

    public required CycleFrameDefinition Frame { get; init; }

    public required HandlebarDefinition Handlebar { get; init; }
}

/// <summary>Cranks and front chainring, on the centreline.</summary>
public sealed record CrankDefinition
{
    /// <summary>Of the axle the cranks turn about, above the ground.</summary>
    public float Height { get; set; } = 0.27f;

    /// <summary>Ahead of the origin.</summary>
    public float Forward { get; set; }

    /// <summary>To the middle of a pedal.</summary>
    public float Length { get; set; } = 0.172f;

    /// <summary>Of the chainring.</summary>
    public float RingRadius { get; set; } = 0.1f;

    /// <summary>From the centreline to the middle of a pedal.</summary>
    public float PedalOffset { get; set; } = 0.13f;

    public Vector3 Position => new(0f, Height, -Forward);
}

/// <summary>The tubes of the frame, by their ends: height above the ground, distance ahead of the origin.</summary>
public sealed record CycleFrameDefinition
{
    public required FramePoint HeadTop { get; init; }

    public required FramePoint HeadBottom { get; init; }

    /// <summary>Where the seat tube ends and the seat post comes out.</summary>
    public required FramePoint SeatTop { get; init; }

    /// <summary>Top of the saddle, its middle.</summary>
    public required FramePoint Saddle { get; init; }

    /// <summary>Of the down tube; the others follow.</summary>
    public float TubeRadius { get; set; } = 0.022f;

    /// <summary>The rear wheel is on a swingarm, held by a shock under the top tube.</summary>
    public bool RearShock { get; set; }

    /// <summary>The fork slides on its springs.</summary>
    public bool SuspensionFork { get; set; }

    /// <summary>Unit axis the front wheel, fork and handlebar turn about, upwards.</summary>
    public Vector3 SteeringAxis => Vector3.Normalize(HeadTop.Position - HeadBottom.Position);
}

/// <summary>A point of the centreline.</summary>
public sealed record FramePoint
{
    public required float Height { get; init; }

    public required float Forward { get; init; }

    public Vector3 Position => new(0f, Height, -Forward);
}

public sealed record HandlebarDefinition
{
    public required float Height { get; init; }

    public required float Forward { get; init; }

    /// <summary>From the centreline to the end of the bar.</summary>
    public required float HalfWidth { get; init; }

    /// <summary>Road bike: the ends go forward to the brake hoods, then curve down and back.</summary>
    public bool Drop { get; set; }

    /// <summary>Speed from which the rider lies down on the extensions, m/s; 0 without any.</summary>
    public float AeroSpeed { get; set; }

    public Vector3 Position => new(0f, Height, -Forward);

    /// <summary>Top of the straight extensions, raised over the bar.</summary>
    public float AeroHeight => Height + 0.07f;

    /// <summary>Hand on the end of an extension...</summary>
    public Vector3 AeroGrip(float side) => new(side * 0.075f, AeroHeight + ForearmRise, -Forward - 0.31f);

    /// <summary>Middle of a forearm over the bar it lies on.</summary>
    public const float ForearmRise = 0.045f;

    /// <summary>...and the pad under the elbow.</summary>
    public Vector3 AeroPad(float side) => new(side * 0.095f, AeroHeight, -Forward + 0.03f);

    /// <summary>Low on a <see cref="Drop"/> bar.</summary>
    public Vector3 DropGrip(float side) => new(side * HalfWidth, Height - 0.1f, -Forward - 0.06f);

    /// <summary>Where a hand holds it, wheel straight. <paramref name="side"/>: -1 left, 1 right.</summary>
    public Vector3 Grip(float side) => Drop
        ? new Vector3(side * HalfWidth, Height + 0.02f, -Forward - HoodReach)
        : new Vector3(side * (HalfWidth - 0.065f), Height, -Forward + SweepBack);

    /// <summary>From the bar forward to the brake hoods of a <see cref="Drop"/> one.</summary>
    public const float HoodReach = 0.09f;

    /// <summary>How far the ends of a flat bar come back.</summary>
    public const float SweepBack = 0.035f;
}
