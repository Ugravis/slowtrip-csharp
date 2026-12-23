using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Winching;

namespace Slowtrip.Vehicles;

/// <summary>
/// Every vehicle of a map, in parking order (lightest first), and the one the player drives.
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

    private readonly Vehicle[] _vehicles;
    private readonly PhysicsWorld _world;
    private long _lightSwitches; // Stamps Vehicle.HeadlightsSince: larger is newer.
    private int _maxLitVehicles = DefaultMaxLitVehicles;

    /// <param name="definitions">In parking order: see <see cref="ParkingOrder"/>.</param>
    /// <param name="groundHeight">Terrain height at a world XZ position.</param>
    public VehicleFleet(PhysicsWorld world, ReadOnlySpan<VehicleDefinition> definitions, ParkingLayout parking, Func<float, float, float> groundHeight)
    {
        _world = world;
        Parking = parking;
        GroundHeight = groundHeight;
        _vehicles = new Vehicle[definitions.Length];
        for (var i = 0; i < _vehicles.Length; i++)
        {
            _vehicles[i] = new Vehicle(definitions[i], world, ParkedPosition(i), ParkedRotation);
        }
    }

    public ParkingLayout Parking { get; }

    public Func<float, float, float> GroundHeight { get; set; }

    public ReadOnlySpan<Vehicle> Vehicles => _vehicles;

    public int ActiveIndex { get; private set; }

    public Vehicle Active => _vehicles[ActiveIndex];

    /// <summary>True while the player drives <see cref="Active"/>; otherwise every vehicle is frozen.</summary>
    public bool Driving { get; private set; }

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
        index = ((index % _vehicles.Length) + _vehicles.Length) % _vehicles.Length;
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
            foreach (var vehicle in _vehicles)
            {
                count += vehicle.HeadlightsOn ? 1 : 0;
            }

            return count;
        }
    }

    public void SelectNext(int step) => Select(ActiveIndex + step);

    public int IndexOf(string id)
    {
        for (var i = 0; i < _vehicles.Length; i++)
        {
            if (_vehicles[i].Definition.Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>One fixed step: cables, vehicle forces, physics, pose snapshots.</summary>
    public void Tick(float dt)
    {
        WinchSystem.Step(_world, _vehicles, Driving ? Active : null, dt);
        foreach (var vehicle in _vehicles)
        {
            vehicle.Step(_world, dt);
        }

        _world.Step(dt);
        foreach (var vehicle in _vehicles)
        {
            vehicle.EndStep();
        }
    }

    /// <summary>Unhooks the vehicle's own cables, and those of others hooked to it. Moving a vehicle by hand does it first.</summary>
    public void ReleaseCables(Vehicle vehicle) => WinchSystem.Release(_vehicles, vehicle);

    /// <summary>Recovery: puts a vehicle back on its wheels, <see cref="RecoverHeight"/> above the ground where it is, same heading. The driver can shift it while it falls (<see cref="Vehicle.Drop"/>).</summary>
    public void Recover(Vehicle vehicle)
    {
        ReleaseCables(vehicle);
        var position = vehicle.Body.Position;
        var forward = Vector3.Transform(-Vector3.UnitZ, vehicle.Body.Rotation);
        var yaw = MathF.Atan2(-forward.X, -forward.Z); // About +Y, 0 facing -Z.
        position.Y = GroundHeight(position.X, position.Z) + RecoverHeight;
        vehicle.Drop(position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));
    }

    /// <summary>
    /// Puts <paramref name="vehicle"/> at rest on the ground at <paramref name="xz"/>, facing
    /// <paramref name="heading"/> (unit XZ direction). Engine and lights stay as they are.
    /// </summary>
    public void Place(Vehicle vehicle, Vector2 xz, Vector2 heading)
    {
        ReleaseCables(vehicle);
        var yaw = MathF.Atan2(-heading.X, -heading.Y); // About +Y, 0 facing -Z.
        var position = new Vector3(xz.X, GroundHeight(xz.X, xz.Y) + SpawnLift, xz.Y);
        vehicle.Teleport(position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));
    }

    /// <summary>Puts every vehicle back in its slot, at rest.</summary>
    public void ResetToParking()
    {
        for (var i = 0; i < _vehicles.Length; i++)
        {
            ReleaseCables(_vehicles[i]);
            _vehicles[i].Teleport(ParkedPosition(i), ParkedRotation);
        }
    }

    /// <summary>
    /// Initial state: every vehicle in its slot, frozen, engine and lights off; <paramref name="activeIndex"/>
    /// active. <see cref="Driving"/> is kept: the active vehicle takes the driver again.
    /// </summary>
    public void Reset(int activeIndex)
    {
        for (var i = 0; i < _vehicles.Length; i++)
        {
            ReleaseCables(_vehicles[i]);
            _vehicles[i].ResetState(ParkedPosition(i), ParkedRotation);
        }

        ActiveIndex = ((activeIndex % _vehicles.Length) + _vehicles.Length) % _vehicles.Length;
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
            foreach (var vehicle in _vehicles)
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

    private Vector3 ParkedPosition(int slot)
    {
        var c = Parking.SlotCenters[slot];
        return new Vector3(c.X, GroundHeight(c.X, c.Y) + SpawnLift, c.Y);
    }
}
