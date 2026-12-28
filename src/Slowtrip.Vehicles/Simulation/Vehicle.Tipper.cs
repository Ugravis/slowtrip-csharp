using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// The vehicle under a <see cref="Simulation.Tipper"/>: its engine gives the oil, the bed stops against the world and other vehicles, and its weight goes
/// with it. While it moves, a torque stands for the balance the physics body does not have yet: like the collision boxes, that is set once it comes to rest.
/// </summary>
public sealed partial class Vehicle
{
    private const float LiftPower = 0.1f; // Share of the engine's torque it takes to raise a bed.

    private Vector3 _weighedCenter; // Centre of mass the physics body has.
    private Vector3 _gateVelocity; // At the last step, for the jolts of the tailgate.
    private ColliderBox _loweredBed;
    private int _bedCollider;
    private BoxProbe? _bedProbe;
    private Tipper.Clear? _bedClear;
    private PhysicsWorld? _bedWorld;
    private float _bedSettled; // Where the colliders are.

    /// <summary>Null for a vehicle without one.</summary>
    public Tipper? Tipper { get; private set; }

    private float LiftLoad => Tipper is { Lifting: true } ? LiftPower : 0f;

    /// <summary>How far the bed takes the centre of mass of the vehicle without goods.</summary>
    private Vector3 BedShift
    {
        get
        {
            if (Tipper is not { Lowered: false } tipper)
            {
                return Vector3.Zero;
            }

            var d = tipper.Definition;
            return (Vector3.Transform(_loweredBed.Center, d.Tilt(tipper.Angle)) - _loweredBed.Center) * (d.Mass / Definition.RunningMass);
        }
    }

    private static ColliderBox[] TipperBox(VehicleDefinition d) => d.Tipper is not { Bed: var bed } ? [] :
        [new ColliderBox(new Vector3(bed.Offset, (bed.Bottom + bed.Top) * 0.5f, -bed.Forward), new Vector3(bed.Width, bed.Top - bed.Bottom, bed.Length) * 0.5f)];

    /// <param name="collider">Its place among the colliders.</param>
    private void SetUpTipper(PhysicsWorld world, int collider)
    {
        if (Definition.Tipper is not { } definition)
        {
            return;
        }

        Tipper = new Tipper(definition);
        _bedWorld = world;
        _bedCollider = collider;
        _loweredBed = _colliders[collider];
        _bedProbe = world.CreateBoxProbe(_loweredBed.HalfExtents - new Vector3(ProbeShrink));
        _bedClear = angle => !BedMeets(angle) || BedMeets(Tipper.Angle); // Already in something: free to get out.
    }

    private bool BedMeets(float angle)
    {
        var box = TiltedBed(angle);
        return _bedWorld!.Overlaps(_bedProbe!, Body.Position + Vector3.Transform(box.Center, Body.Rotation), Body.Rotation * box.Rotation, Body, StrappedTo?.Body);
    }

    private ColliderBox TiltedBed(float angle) => _loweredBed with
    {
        Center = Vector3.Transform(_loweredBed.Center, Definition.Tipper!.Tilt(angle)),
        Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle),
    };

    /// <summary>Also for a sleeping vehicle. Costs nothing while the bed is down.</summary>
    private void StepTipper(float dt)
    {
        if (Tipper is not { } tipper)
        {
            return;
        }

        var tip = EngineRunning && StrappedTo == null ? Controls.Tip : 0f; // The engine drives the pump, up and down.
        if (tip == 0f && !tipper.Moving && (tipper.Lowered || !Body.IsActive))
        {
            return;
        }

        var velocity = Body.LinearVelocity;
        var jolt = tipper.Lowered ? Vector3.Zero : (_gateVelocity - velocity) / dt;
        _gateVelocity = velocity;
        var weight = Vector3.Transform(Tailgate.Felt(jolt) - (Vector3.UnitY * Gravity), Quaternion.Conjugate(Body.Rotation));
        if (tipper.Step(tip, weight, _bedClear!, dt))
        {
            Body.Wake();
            Rebalance();
        }

        if (!tipper.BedMoving && tipper.Angle != _bedSettled)
        {
            SettleBed();
        }
        else if (tipper.Angle != _bedSettled && StrappedTo == null)
        {
            var shift = Vector3.Transform(CenterOfMass - _weighedCenter, Body.Rotation);
            Body.AddTorque(Vector3.Cross(shift, Vector3.UnitY * (-Mass * Gravity)));
        }
    }

    /// <summary>The bed has moved: another balance, and springs set for it. Allocation-free, unlike <see cref="WeighCargo"/>.</summary>
    private void Rebalance()
    {
        CenterOfMass = LadenCenter(Goods().Center);
        UpdateBalance();
        LevelSuspension();
    }

    /// <summary>Allocates: once each time it comes to rest.</summary>
    private void SettleBed()
    {
        _bedSettled = Tipper!.Angle;
        _colliders[_bedCollider] = TiltedBed(_bedSettled);
        if (_walkColliders != null)
        {
            _walkColliders[_bedCollider] = _colliders[_bedCollider]; // They come first.
        }

        _loadsChanged = true; // Weighed again.
        if (StrappedTo == null) // Else its carrier has its boxes.
        {
            RefreshColliders();
        }
    }
}
