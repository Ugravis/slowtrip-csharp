using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Simulation;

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

    private readonly Vehicle[] _vehicles;
    private readonly PhysicsWorld _world;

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

    /// <summary>Lightest first; ties by id, so the order is stable.</summary>
    public static VehicleDefinition[] ParkingOrder(IEnumerable<VehicleDefinition> definitions) =>
        [.. definitions.OrderBy(d => d.Mass).ThenBy(d => d.Id, StringComparer.Ordinal)];

    /// <summary>Hands the wheel to another vehicle; the previous one keeps its state, inputs released.</summary>
    public void Select(int index)
    {
        Active.Controls = VehicleControls.None;
        ActiveIndex = ((index % _vehicles.Length) + _vehicles.Length) % _vehicles.Length;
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

    /// <summary>One fixed step: vehicle forces, physics, pose snapshots.</summary>
    public void Tick(float dt)
    {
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

    /// <summary>Recovery: puts a vehicle back on its wheels, <see cref="RecoverHeight"/> above the ground where it is, same heading.</summary>
    public void Recover(Vehicle vehicle)
    {
        var position = vehicle.Body.Position;
        var forward = Vector3.Transform(-Vector3.UnitZ, vehicle.Body.Rotation);
        var yaw = MathF.Atan2(-forward.X, -forward.Z); // About +Y, 0 facing -Z.
        position.Y = GroundHeight(position.X, position.Z) + RecoverHeight;
        vehicle.Teleport(position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));
    }

    /// <summary>Puts every vehicle back in its slot, at rest.</summary>
    public void ResetToParking()
    {
        for (var i = 0; i < _vehicles.Length; i++)
        {
            _vehicles[i].Teleport(ParkedPosition(i), ParkedRotation);
        }
    }

    private Vector3 ParkedPosition(int slot)
    {
        var c = Parking.SlotCenters[slot];
        return new Vector3(c.X, GroundHeight(c.X, c.Y) + SpawnLift, c.Y);
    }
}
