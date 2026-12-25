using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Winching;

/// <summary>
/// What a vehicle nobody drives does while a cable pulls it: it steers along the cable, since a light pull cannot
/// turn it against its own tires, and brakes when it catches up with the vehicle pulling it: lightly while there is
/// room, then as it takes to stop short of it, but never harder than a calm driver would. A tractor that brakes
/// smoothly, or leaves some cable, is safe; one that slams on its brakes gets hit.
/// </summary>
/// <param name="Steer">Wanted angle of the front wheels, radians, positive to the right; not limited to the lock.</param>
/// <param name="Brake">0..1, share of the service brakes.</param>
public readonly record struct TowAssist(bool Active, float Steer, float Brake)
{
    private const float KeepAway = 1f; // m between the hooks it stops at...
    private const float RoomShare = 0.6f; // ...using this share of the way there: the rest is margin.
    private const float Hardest = 3.5f; // m/s² it brakes at, at most, whatever is coming.
    private const float Delay = 0.2f; // s the brakes take to bite.
    private const float Within = 0.3f; // m closer than that and still closing: that hard.
    private const float LightBrake = 0.09f; // Share of the brakes, at most, that takes up the slack while there is room...
    private const float LightSlack = 2f; // ...all of it from this much slack, m...
    private const float LightClosing = 0.8f; // ...catching up this fast, m/s...
    private const float LightSpeed = 2f; // ...and rolling this fast, m/s.
    private const float BrakeRise = 0.12f; // s to follow a cable going slack...
    private const float BrakeFall = 0.2f; // ...and one going taut.
    internal const float SteerFromSpeed = 0.3f; // m/s. Slower with a loose cable, the wheels stay as they are.
    private const float LookAhead = 6f; // m the trailer covers while it turns to the cable, about.
    private const float MostOff = 70f * (MathF.PI / 180f);
    private const float MostFold = 35f * (MathF.PI / 180f); // Between vehicle and trailer: well short of a jackknife.
    private const float FoldGain = 1.5f; // Steering angle per angle left to fold.
    private const float MinReach = 0.2f; // Share of the cable's direction along the ground needed to steer by it.

    /// <param name="side">Side of the vehicle the cable is hooked to.</param>
    /// <param name="cable">Unit direction from the tow point to the vehicle pulling, in the towed vehicle's space.</param>
    /// <param name="slack">Of the cable, m; 0 when taut: then it holds the vehicle ahead back, braking would only fight it.</param>
    /// <param name="gap">Way left between the two hooks, m.</param>
    /// <param name="closing">How fast the gap shrinks, m/s: left behind, it does not brake, or the cable would snap taut.</param>
    /// <param name="fullBraking">Deceleration the service brakes are built for, m/s².</param>
    /// <param name="speed">Along the towed vehicle's heading, m/s.</param>
    /// <param name="previous">Last step's assistance: the brakes follow the slack with a delay, so that a jerky driver ahead does not show.</param>
    public static TowAssist Compute(VehicleSide side, Vector3 cable, float slack, float gap, float closing, float fullBraking, float speed, in TowAssist previous, float dt)
    {
        var steer = previous.Steer;
        if (side is VehicleSide.Left or VehicleSide.Right)
        {
            steer = 0f;
        }
        else if ((slack <= 0f || MathF.Abs(speed) > SteerFromSpeed) && new Vector2(cable.X, cable.Z).Length() > MinReach)
        {
            // Front: the wheels point along the cable. Rear: backing up with the wheels to the right takes the tail to the right.
            steer = MathF.Atan2(cable.X, side == VehicleSide.Front ? -cable.Z : cable.Z);
        }

        var wanted = 0f;
        closing = MathF.Min(closing, MathF.Abs(speed)); // Its own share: the brakes do nothing about one backing into it.
        if (slack > 0f && closing > 0f)
        {
            var light = LightBrake * Ease(slack / LightSlack) * Ease(closing / LightClosing) * Ease(MathF.Abs(speed) / LightSpeed);
            var room = MathF.Max((gap - KeepAway - (closing * Delay)) * RoomShare, 0.01f);
            var needed = MathF.Max(closing * closing / (2f * room), Hardest * (KeepAway - gap) / Within);
            wanted = Math.Clamp(MathF.Min(needed, Hardest) / fullBraking, light, 1f);
        }

        var follow = MathF.Min(dt / (wanted > previous.Brake ? BrakeRise : BrakeFall), 1f);
        return new TowAssist(true, steer, previous.Brake + ((wanted - previous.Brake) * follow));
    }

    /// <summary>
    /// Steering of a vehicle pulled backwards by the tail of its trailer, as a driver reversing it would: the trailer turns its
    /// tail to the cable by swinging its coupler to the other side, so the vehicle's own tail goes there first, then follows.
    /// </summary>
    /// <param name="cable">Unit direction from the trailer's tail to the vehicle pulling, in the trailer's space.</param>
    /// <param name="heading">Unit heading of the vehicle, in the trailer's space.</param>
    /// <param name="length">From the trailer's axles to its coupler, m.</param>
    public static float SteerReversing(Vector3 cable, Vector3 heading, float length)
    {
        var off = Math.Clamp(MathF.Atan2(cable.X, cable.Z), -MostOff, MostOff);
        var wanted = -Math.Clamp(MathF.Atan(length / LookAhead * MathF.Sin(off)), -MostFold, MostFold); // Between the two, for the trailer to turn that much.
        var folded = MathF.Atan2(-heading.X, -heading.Z);
        return (wanted - folded) * FoldGain;
    }

    /// <summary>0..1, level at both ends.</summary>
    private static float Ease(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - (2f * x));
    }
}
