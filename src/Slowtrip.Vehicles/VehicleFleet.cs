using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Towing;
using Slowtrip.Vehicles.Winching;

namespace Slowtrip.Vehicles;

/// <summary>
/// Every vehicle of a map, in parking order (lightest first), the one the player drives, and the trailers.
/// Owns the physics stepping: vehicle forces, one Jolt step, pose snapshots.
/// </summary>
public sealed class VehicleFleet
{
    /// <summary>Vehicles face +Z when parked: half a turn from vehicle space's -Z forward.</summary>
    public static readonly Quaternion ParkedRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);

    private const float SpawnLift = 0.05f; // Meters above the ground: settles onto its springs.

    /// <summary>Drop height of <see cref="Recover"/>, meters.</summary>
    public const float RecoverHeight = 1.5f;

    /// <summary>Default of <see cref="MaxLitVehicles"/>.</summary>
    public const int DefaultMaxLitVehicles = 4;

    private readonly Vehicle[] _all; // The vehicles, then the trailers.
    private readonly int _drivable;
    private readonly TrailerCoupler _coupler = new();
    private readonly PhysicsWorld _world;
    private long _lightSwitches; // Stamps Vehicle.HeadlightsSince: larger is newer.
    private int _maxLitVehicles = DefaultMaxLitVehicles;

    /// <param name="definitions">In parking order: see <see cref="ParkingOrder"/>.</param>
    /// <param name="groundHeight">Terrain height at a world XZ position.</param>
    /// <param name="trailers">In parking order too, in their own row.</param>
    public VehicleFleet(PhysicsWorld world, ReadOnlySpan<VehicleDefinition> definitions, ParkingLayout parking, Func<float, float, float> groundHeight, ReadOnlySpan<VehicleDefinition> trailers = default, ParkingLayout? trailerParking = null)
    {
        _world = world;
        Parking = parking;
        TrailerParking = trailerParking;
        GroundHeight = groundHeight;
        _drivable = definitions.Length;
        _all = new Vehicle[definitions.Length + trailers.Length];
        for (var i = 0; i < _all.Length; i++)
        {
            var definition = i < _drivable ? definitions[i] : trailers[i - _drivable];
            _all[i] = new Vehicle(definition, world, ParkedPosition(i, definition), ParkedRotation);
        }
    }

    public ParkingLayout Parking { get; }

    /// <summary>The trailers' row; null without any.</summary>
    public ParkingLayout? TrailerParking { get; }

    public Func<float, float, float> GroundHeight { get; set; }

    /// <summary>Those that can be driven.</summary>
    public ReadOnlySpan<Vehicle> Vehicles => _all.AsSpan(0, _drivable);

    public ReadOnlySpan<Vehicle> Trailers => _all.AsSpan(_drivable);

    /// <summary><see cref="Vehicles"/>, then <see cref="Trailers"/>.</summary>
    public ReadOnlySpan<Vehicle> All => _all;

    public int ActiveIndex { get; private set; }

    public Vehicle Active => _all[ActiveIndex];

    /// <summary>True while the player drives <see cref="Active"/>; otherwise every vehicle is frozen.</summary>
    public bool Driving { get; private set; }

    /// <summary>The trailer <see cref="Active"/> can attach now; null when there is none, or nobody drives it.</summary>
    public Vehicle? TrailerInReach => Driving ? _coupler.FindTrailer(Active, Trailers) : null;

    /// <summary>The trailer <see cref="Active"/> could attach if it stopped where it is; null when there is none, or nobody drives it.</summary>
    public Vehicle? TrailerNearby => Driving ? _coupler.FindNearby(Active, Trailers) : null;

    /// <summary>The trailer <see cref="Active"/> has backed up to but has no hitch for; null when there is none, or nobody drives it.</summary>
    public Vehicle? TrailerIncompatible => Driving ? _coupler.FindIncompatible(Active, Trailers) : null;

    /// <summary><see cref="Active"/> can let its trailer go now.</summary>
    public bool CanDetachTrailer => Driving && _coupler.CanDetach(Active);

    /// <summary>A trailer is on its way to the hitch of <see cref="Active"/>.</summary>
    public bool AttachingTrailer => _coupler.IsAttaching(Active);

    /// <summary>The trailer of <see cref="Active"/> puts its legs down before it is let go.</summary>
    public bool DetachingTrailer => _coupler.IsDetaching(Active);

    /// <summary>Of either, 0..1.</summary>
    public float TrailerProgress => _coupler.Progress(Active);

    /// <summary>Detaches the trailer of <see cref="Active"/>, or attaches the one in reach. False when neither can be done now.</summary>
    public bool ToggleTrailer()
    {
        if (!CanDetachTrailer)
        {
            return Driving && _coupler.Attach(Active, Trailers);
        }

        return _coupler.Detach(Active);
    }

    /// <summary>
    /// Light budget: at most this many vehicles with their headlamps on. Switching on one more
    /// switches off the one lit the longest ago.
    /// </summary>
    public int MaxLitVehicles
    {
        get => _maxLitVehicles;
        set
        {
            _maxLitVehicles = Math.Max(value, 0);
            EnforceLightBudget();
        }
    }

    /// <summary>Lightest first; ties by id, so the order is stable.</summary>
    public static VehicleDefinition[] ParkingOrder(IEnumerable<VehicleDefinition> definitions) =>
        [.. definitions.OrderBy(d => d.Mass).ThenBy(d => d.Id, StringComparer.Ordinal)];

    /// <summary>
    /// Makes another vehicle the active one. The previous one is frozen (see <see cref="Vehicle.Freeze"/>);
    /// while <see cref="Driving"/>, the new one takes the driver.
    /// </summary>
    public void Select(int index)
    {
        index = ((index % _drivable) + _drivable) % _drivable;
        if (index == ActiveIndex)
        {
            return;
        }

        Active.Freeze();
        ActiveIndex = index;
        if (Driving)
        {
            Active.Unfreeze();
        }
    }

    /// <summary>The player takes the wheel of <see cref="Active"/>.</summary>
    public void Enter()
    {
        Driving = true;
        Active.Unfreeze();
    }

    /// <summary>The player leaves <see cref="Active"/>, which freezes: handbrake on, engine off, lights unchanged.</summary>
    public void Leave()
    {
        if (Driving)
        {
            Driving = false;
            Active.Freeze();
        }
    }

    /// <summary>Switches a vehicle's headlamps; switching on may switch off the oldest lit vehicle (<see cref="MaxLitVehicles"/>).</summary>
    public void SetHeadlights(Vehicle vehicle, bool on)
    {
        if (vehicle.HeadlightsOn == on)
        {
            return;
        }

        vehicle.HeadlightsOn = on;
        if (on)
        {
            vehicle.HeadlightsSince = ++_lightSwitches;
            EnforceLightBudget();
        }
    }

    public void ToggleHeadlights(Vehicle vehicle) => SetHeadlights(vehicle, !vehicle.HeadlightsOn);

    /// <summary>Vehicles with their headlamps on.</summary>
    public int LitCount
    {
        get
        {
            var count = 0;
            foreach (var vehicle in Vehicles)
            {
                count += vehicle.HeadlightsOn ? 1 : 0;
            }

            return count;
        }
    }

    public void SelectNext(int step) => Select(ActiveIndex + step);

    public int IndexOf(string id)
    {
        for (var i = 0; i < _drivable; i++)
        {
            if (_all[i].Definition.Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>One fixed step: cables, vehicle forces, physics, pose snapshots.</summary>
    public void Tick(float dt)
    {
        WinchSystem.Step(_world, _all, Driving ? Active : null, dt);
        _coupler.Step(_world, dt);
        foreach (var vehicle in _all) // Trailers last: they follow what tows them.
        {
            vehicle.Step(_world, dt);
        }

        _world.Step(dt);
        foreach (var vehicle in _all)
        {
            vehicle.EndStep();
        }
    }

    /// <summary>Unhooks the vehicle's own cables, and those of others hooked to it. Moving a vehicle by hand does it first.</summary>
    public void ReleaseCables(Vehicle vehicle) => WinchSystem.Release(_all, vehicle);

    /// <summary>Moves a vehicle, and its trailer straight behind it, still attached.</summary>
    private void Move(Vehicle vehicle, Vector3 position, Quaternion rotation, float lift, bool drop)
    {
        ReleaseCables(vehicle);
        if (_coupler.IsAttaching(vehicle) || _coupler.IsDetaching(vehicle))
        {
            _coupler.Cancel(_world);
        }

        if (vehicle.Trailer is { } trailer)
        {
            ReleaseCables(trailer);
            TrailerCoupler.PlaceBehind(vehicle, ref position, rotation, GroundHeight, lift, out var behind, out var tilted);
            Put(trailer, behind, tilted, drop);
            vehicle.ResetJoint();
        }

        Put(vehicle, position, rotation, drop);

        static void Put(Vehicle moved, Vector3 at, Quaternion facing, bool drop)
        {
            if (drop)
            {
                moved.Drop(at, facing);
            }
            else
            {
                moved.Teleport(at, facing);
            }
        }
    }

    /// <summary>Every trailer detached, those on their way to a hitch too.</summary>
    private void DetachAll()
    {
        _coupler.Cancel(_world);
        foreach (var vehicle in Vehicles)
        {
            vehicle.Detach(_world);
        }
    }

    /// <summary>Recovery: puts a vehicle, with its trailer, back on its wheels, <see cref="RecoverHeight"/> above the ground where it is, same heading. The driver can shift it while it falls (<see cref="Vehicle.Drop"/>).</summary>
    public void Recover(Vehicle vehicle)
    {
        var position = vehicle.Body.Position;
        var forward = Vector3.Transform(-Vector3.UnitZ, vehicle.Body.Rotation);
        var yaw = MathF.Atan2(-forward.X, -forward.Z); // About +Y, 0 facing -Z.
        position.Y = GroundHeight(position.X, position.Z) + RecoverHeight;
        Move(vehicle, position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw), RecoverHeight, drop: true);
    }

    /// <summary>
    /// Puts <paramref name="vehicle"/> at rest on the ground at <paramref name="xz"/>, facing
    /// <paramref name="heading"/> (unit XZ direction), its trailer behind it. Engine and lights stay as they are.
    /// </summary>
    public void Place(Vehicle vehicle, Vector2 xz, Vector2 heading)
    {
        var yaw = MathF.Atan2(-heading.X, -heading.Y); // About +Y, 0 facing -Z.
        var position = new Vector3(xz.X, GroundHeight(xz.X, xz.Y) + SpawnLift, xz.Y);
        Move(vehicle, position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw), SpawnLift, drop: false);
    }

    /// <summary>Puts every vehicle and trailer back in its slot, at rest.</summary>
    public void ResetToParking()
    {
        DetachAll();
        for (var i = 0; i < _all.Length; i++)
        {
            ReleaseCables(_all[i]);
            _all[i].Teleport(ParkedPosition(i, _all[i].Definition), ParkedRotation);
        }
    }

    /// <summary>
    /// Initial state: every vehicle in its slot, frozen, engine and lights off; <paramref name="activeIndex"/>
    /// active. <see cref="Driving"/> is kept: the active vehicle takes the driver again.
    /// </summary>
    public void Reset(int activeIndex)
    {
        DetachAll();
        for (var i = 0; i < _all.Length; i++)
        {
            ReleaseCables(_all[i]);
            _all[i].ResetState(ParkedPosition(i, _all[i].Definition), ParkedRotation);
        }

        ActiveIndex = ((activeIndex % _drivable) + _drivable) % _drivable;
        if (Driving)
        {
            Active.Unfreeze();
        }
    }

    private void EnforceLightBudget()
    {
        var lit = LitCount;
        while (lit > _maxLitVehicles)
        {
            Vehicle? oldest = null;
            foreach (var vehicle in Vehicles)
            {
                if (vehicle.HeadlightsOn && (oldest == null || vehicle.HeadlightsSince < oldest.HeadlightsSince))
                {
                    oldest = vehicle;
                }
            }

            oldest!.HeadlightsOn = false;
            lit--;
        }
    }

    /// <summary>The middle of its length, drawbar included, on the middle of the slot: its origin is between its axles, which may be far from it.</summary>
    private Vector3 ParkedPosition(int slot, VehicleDefinition definition)
    {
        var middle = definition.Trailer?.MiddleForward(definition.Chassis) ?? definition.Chassis.BodyForward;
        var c = (slot < _drivable ? Parking.SlotCenters[slot] : TrailerParking!.SlotCenters[slot - _drivable]) - new Vector2(0f, middle);
        return new Vector3(c.X, GroundHeight(c.X, c.Y) + SpawnLift, c.Y);
    }
}
