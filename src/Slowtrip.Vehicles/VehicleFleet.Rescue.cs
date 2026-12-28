using System.Numerics;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles;

/// <summary>
/// Vehicles that fall off the map come back where they last stood safely, else inside the nearest edge. What moves
/// together (a vehicle, its trailer, their strapped loads) is rescued together. Allocation-free.
/// </summary>
public sealed partial class VehicleFleet
{
    private const float WatchPeriod = 0.25f; // s between two looks at where everything is.
    private const float FallDepth = 10f; // m under the ground, or under the edge beside it.
    private const float EdgeMargin = 10f; // m from the edge to a safe place...
    private const float EndMargin = 2f; // ...and to both ends of what stands there.
    private const float SearchStep = 5f; // m towards the centre, when something stands there already.
    private const int SearchSteps = 40;
    private static readonly float SafeUpright = MathF.Cos(15f * (MathF.PI / 180f));

    private readonly SafePose[] _safePoses; // Per vehicle of _all; only those of what leads a convoy are used.
    private float _watchLeft;

    /// <summary>Where the ground ends; null for a ground without end, where nothing is rescued.</summary>
    public MapBounds? Bounds { get; set; }

    /// <summary>Times the driver was brought back onto the map: it only grows, so a reader sees a new one by comparing.</summary>
    public int DriverRescues { get; private set; }

    private readonly record struct SafePose(Vector3 Position, Quaternion Rotation, bool Known);

    /// <summary>What leads the convoy a vehicle is part of: itself, or what tows or carries it.</summary>
    private static Vehicle Lead(Vehicle vehicle)
    {
        var bearer = vehicle.Bearer;
        return bearer.TowedBy ?? bearer;
    }

    /// <summary>Notes where vehicles stand safely, and brings back those that fell.</summary>
    private void WatchFalls(float dt)
    {
        if (Bounds is not { } bounds)
        {
            return;
        }

        _watchLeft -= dt;
        if (_watchLeft > 0f)
        {
            return;
        }

        _watchLeft = WatchPeriod;
        for (var i = 0; i < _all.Length; i++)
        {
            var vehicle = _all[i];
            if (Lead(vehicle) != vehicle || !(vehicle.Body.IsActive || vehicle.Trailer is { Body.IsActive: true }))
            {
                continue;
            }

            if (HasFallen(vehicle, bounds) || (vehicle.Trailer is { } trailer && HasFallen(trailer, bounds)))
            {
                Rescue(vehicle, bounds);
            }
            else if (IsSafe(vehicle, bounds))
            {
                _safePoses[i] = new SafePose(vehicle.Body.Position, vehicle.Body.Rotation, true);
            }
        }
    }

    private bool HasFallen(Vehicle vehicle, in MapBounds bounds)
    {
        var p = vehicle.Body.Position;
        return p.Y < bounds.Floor - FallDepth || (!bounds.Contains(new Vector2(p.X, p.Z)) && p.Y < GroundHeight(p.X, p.Z) - FallDepth);
    }

    private static bool IsSafe(Vehicle lead, in MapBounds bounds) =>
        !lead.Dropping && Stands(lead) && (lead.Trailer is not { } trailer || Stands(trailer)) && Fits(lead, lead.Body.Position, lead.Body.Rotation, bounds);

    /// <summary>Upright on the ground itself, on half its wheels at least: lifted axles touch nothing.</summary>
    private static bool Stands(Vehicle vehicle)
    {
        if (Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation).Y < SafeUpright || vehicle.RidesOn != null)
        {
            return false;
        }

        var contacts = 0;
        foreach (ref readonly var wheel in vehicle.Wheels)
        {
            contacts += wheel.InContact ? 1 : 0;
        }

        return contacts * 2 >= vehicle.Wheels.Length;
    }

    /// <summary>True when the convoy, straight behind its lead at that pose, is all on the map.</summary>
    private static bool Fits(Vehicle lead, Vector3 position, Quaternion rotation, in MapBounds bounds)
    {
        var (front, rear) = Reach(lead);
        var ahead = Vector3.Transform(-Vector3.UnitZ, rotation);
        var at = new Vector2(position.X, position.Z);
        var forward = new Vector2(ahead.X, ahead.Z);
        return bounds.Contains(at, EdgeMargin) && bounds.Contains(at + (forward * front), EndMargin) && bounds.Contains(at - (forward * rear), EndMargin);
    }

    /// <summary>How far a convoy goes ahead of the origin of its lead, and behind it, m.</summary>
    private static (float Front, float Rear) Reach(Vehicle lead)
    {
        var chassis = lead.Definition.Chassis;
        var front = chassis.BodyForward + (chassis.Length * 0.5f);
        var rear = (chassis.Length * 0.5f) - chassis.BodyForward;
        front = lead.Definition.Articulation != null ? lead.Definition.FrontEnd : front;
        if (lead.Definition.Trailer is { } alone)
        {
            front = MathF.Max(front, alone.CouplerForward);
        }

        if (lead.Trailer is { } trailer)
        {
            var towed = trailer.Definition;
            rear = MathF.Max(rear, towed.Trailer!.OverallLength(towed.Chassis) - lead.HitchInUse!.Forward);
        }

        return (front, rear);
    }

    /// <summary>Puts a convoy back where it last stood safely; else, or when something else is there now, inside the nearest edge, facing the centre.</summary>
    private void Rescue(Vehicle lead, in MapBounds bounds)
    {
        if (Driving && Lead(Active) == lead)
        {
            DriverRescues++;
        }

        var safe = _safePoses[Array.IndexOf(_all, lead)];
        if (safe.Known && Fits(lead, safe.Position, safe.Rotation, bounds) && IsFree(lead, safe.Position, safe.Rotation))
        {
            Move(lead, safe.Position + (Vector3.UnitY * SpawnLift), safe.Rotation, SpawnLift, drop: false);
            return;
        }

        var from = safe.Known ? safe.Position : lead.Body.Position;
        var at = bounds.Clamp(new Vector2(from.X, from.Z), EdgeMargin + Reach(lead).Rear);
        var inwards = bounds.Center - at;
        inwards = inwards.LengthSquared() > 1f ? Vector2.Normalize(inwards) : -Vector2.UnitY;
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-inwards.X, -inwards.Y)); // About +Y, 0 facing -Z.
        for (var i = 0; i < SearchSteps && !IsFree(lead, new Vector3(at.X, 0f, at.Y), rotation); i++)
        {
            at += inwards * SearchStep;
        }

        var position = new Vector3(at.X, GroundHeight(at.X, at.Y) + RecoverHeight, at.Y);
        Move(lead, position, rotation, RecoverHeight, drop: true);
    }

    /// <summary>No other convoy around the place, by circles seen from above: it may refuse a free one, never the contrary.</summary>
    private bool IsFree(Vehicle lead, Vector3 position, Quaternion rotation)
    {
        var (center, radius) = Circle(lead, position, rotation, Reach(lead));
        foreach (var other in _all)
        {
            if (Lead(other) == lead)
            {
                continue;
            }

            var (otherCenter, otherRadius) = Circle(other, other.Body.Position, other.Body.Rotation, Reach(other));
            var apart = radius + otherRadius;
            if (Vector2.DistanceSquared(center, otherCenter) < apart * apart)
            {
                return false;
            }
        }

        return true;

        static (Vector2 Center, float Radius) Circle(Vehicle vehicle, Vector3 at, Quaternion facing, (float Front, float Rear) reach)
        {
            var middle = at + Vector3.Transform(new Vector3(0f, 0f, (reach.Rear - reach.Front) * 0.5f), facing);
            var half = new Vector2(vehicle.Definition.OverallWidth, reach.Front + reach.Rear) * 0.5f;
            return (new Vector2(middle.X, middle.Z), half.Length());
        }
    }

    /// <summary>The ground changed, or everything went back to its slot.</summary>
    private void ForgetSafePoses()
    {
        Array.Clear(_safePoses);
        _watchLeft = 0f;
    }
}
