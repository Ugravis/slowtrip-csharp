using System.Numerics;
using Slowtrip.Physics;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// Standing on another vehicle's floor (<see cref="Platform"/>): speeds are taken against it, and what the ground gives to this
/// vehicle is taken from what carries it.
/// </summary>
public sealed partial class Vehicle
{
    private const float RideShift = 0.004f; // m its carrier may move under it before it wakes...
    private const float RideTurn = 0.004f; // ...and rad.
    private const float QuietSpeed = 0.05f; // m/s, and rad/s.
    private const float StirSpeed = 0.02f; // m/s from which it wakes its carrier.

    private Vector3 _ridePosition; // Pose of this vehicle on its carrier, when it was last awake.
    private Quaternion _rideRotation = Quaternion.Identity;
    private readonly Vector3[] _ridePush; // Per wheel: what it last pushed its platform with.

    /// <summary>What its wheels and axles meet: the static world, and the floors of trailers when some are near. Set by <see cref="VehicleFleet"/>.</summary>
    public GroundScope Scope { get; internal set; }

    /// <summary>The body whose floor or ramp one of its wheels or axles rests on; null when none does.</summary>
    public PhysicsBody? RidesOn
    {
        get
        {
            foreach (ref readonly var w in _wheels.AsSpan())
            {
                if (w.InContact && w.Platform is { } platform)
                {
                    return platform.Carrier;
                }
            }

            foreach (ref readonly var c in _underbodyContacts.AsSpan())
            {
                if (c.Load > 0f && c.Platform is { } platform)
                {
                    return platform.Carrier; // Hung on its edge by an axle.
                }
            }

            return null;
        }
    }

    /// <summary>One of its wheels is on, or against, a ramp of that trailer.</summary>
    public bool IsOnRampOf(Vehicle trailer)
    {
        if (trailer.Ramps is RampState.Stowed or RampState.Stowing)
        {
            return false; // Folded up against its wheels, they only move away.
        }

        foreach (ref readonly var w in _wheels.AsSpan())
        {
            if ((w.InContact && trailer.IsRamp(w.Platform)) || trailer.IsRamp(w.WallPlatform))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>It stands on that trailer's floor and touches nothing else: neither the ground nor a ramp. A wheel or two may hang in the air.</summary>
    public bool IsWholeOn(Vehicle trailer)
    {
        var on = 0;
        foreach (ref readonly var w in _wheels.AsSpan())
        {
            if (!w.InContact)
            {
                continue;
            }

            if (w.Platform is not { } platform || platform.Carrier != trailer.Body || trailer.IsRamp(platform))
            {
                return false;
            }

            on++;
        }

        return on * 2 > _wheels.Length;
    }

    /// <summary>
    /// Before the step: a vehicle asleep wakes when its carrier moved under it, and one that moves wakes its carrier.
    /// Neither keeps the other awake.
    /// </summary>
    internal void StirWith(PhysicsBody carrier)
    {
        if (Body.IsActive)
        {
            if (!carrier.IsActive && Body.LinearVelocity.LengthSquared() > StirSpeed * StirSpeed)
            {
                carrier.Wake();
            }

            (_ridePosition, _rideRotation) = PoseOn(carrier);
        }
        else if (carrier.IsActive)
        {
            var (position, rotation) = PoseOn(carrier);
            if (Vector3.DistanceSquared(position, _ridePosition) > RideShift * RideShift || MathF.Abs(Quaternion.Dot(rotation, _rideRotation)) < MathF.Cos(RideTurn * 0.5f))
            {
                Body.Wake();
            }
        }
    }

    /// <summary>Parked, with nothing asked of it, and all but still.</summary>
    internal bool IsQuiet =>
        HandbrakeEngaged && Controls.Drive == 0f && !CablePulling && !Dropping && !Gliding && !LoweringLegs && !_loadChanged && !_rampsLean && Ramps is RampState.Stowed or RampState.Deployed && (!HasNeckRamps || _platforms[3].Enabled)
        && Body.LinearVelocity.LengthSquared() < QuietSpeed * QuietSpeed && Body.AngularVelocity.LengthSquared() < QuietSpeed * QuietSpeed;

    /// <summary>Its pose in the space of another body.</summary>
    private (Vector3 Position, Quaternion Rotation) PoseOn(PhysicsBody carrier)
    {
        var back = Quaternion.Conjugate(carrier.Rotation);
        return (Vector3.Transform(Body.Position - carrier.Position, back), Quaternion.Normalize(back * Body.Rotation));
    }

    /// <summary>Asleep: goes on weighing on what carries it.</summary>
    private void PressGround()
    {
        for (var i = 0; i < _wheels.Length; i++)
        {
            ref readonly var w = ref _wheels[i];
            if (w.InContact && w.Platform is { } platform)
            {
                PushPlatform(platform, _ridePush[i], w.ContactPoint);
            }
        }

        foreach (ref readonly var c in _underbodyContacts.AsSpan())
        {
            if (c.Load > 0f)
            {
                PushPlatform(c.Platform, c.Push, c.Point);
            }
        }
    }

    /// <summary>What it weighs on that body along <paramref name="up"/>, N, and that times how far ahead of <paramref name="origin"/> it does.</summary>
    internal (float Weight, float Moment) WeightOn(PhysicsBody carrier, Vector3 origin, Vector3 up, Vector3 forward)
    {
        var weight = 0f;
        var moment = 0f;
        for (var i = 0; i < _wheels.Length; i++)
        {
            ref readonly var w = ref _wheels[i];
            Add(w.InContact ? w.Platform : null, _ridePush[i], w.ContactPoint);
        }

        foreach (ref readonly var c in _underbodyContacts.AsSpan())
        {
            Add(c.Load > 0f ? c.Platform : null, c.Push, c.Point);
        }

        return (weight, moment);

        void Add(Platform? platform, Vector3 push, Vector3 point)
        {
            if (platform?.Carrier != carrier)
            {
                return;
            }

            var held = -Vector3.Dot(push, up) * platform.ShareAt(point);
            var at = platform.Span == Vector3.Zero ? point : platform.Pivot;
            weight += held;
            moment += held * Vector3.Dot(at - origin, forward);
        }
    }

    /// <summary>A sleeping carrier holds without being told: forces would add up on it until it wakes.</summary>
    private static void PushPlatform(Platform? platform, Vector3 force, Vector3 point)
    {
        if (platform is { Carrier.IsActive: true })
        {
            platform.Push(force, point);
        }
    }

    /// <summary>Velocity of a point of the body over the ground there, which may move too.</summary>
    private Vector3 VelocityOver(Platform? ground, Vector3 point) => VelocityOver(Body, ground, point);

    private static Vector3 VelocityOver(PhysicsBody body, Platform? ground, Vector3 point) =>
        ground == null ? body.PointVelocity(point) : body.PointVelocity(point) - ground.Carrier.PointVelocity(point);

    /// <summary>Mass seen by an impulse between the body and the ground there: less than the body's own when the ground gives way.</summary>
    private float MassAgainst(Platform? ground, Vector3 point, Vector3 direction) => MassAgainst(Body, ground, point, direction);

    private static float MassAgainst(PhysicsBody body, Platform? ground, Vector3 point, Vector3 direction)
    {
        var own = body.EffectiveMass(point, direction);
        return ground is not { Carrier.IsActive: true } ? own : 1f / ((1f / own) + (1f / ground.Carrier.EffectiveMass(point, direction)));
    }
}
