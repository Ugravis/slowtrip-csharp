using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// The vehicle under a <see cref="Simulation.Turret"/>: what turns with it stops against the world and other vehicles. Its collision boxes, and the centre of
/// mass of a body on its undercarriage, take their new place when it comes to rest.
/// </summary>
public sealed partial class Vehicle
{
    private const float SwingPower = 0.08f; // Share of the engine's torque it takes to turn a body.
    private const float ProbeShrink = 0.02f; // m off what is tested: it may already touch.

    private ColliderBox[] _straightColliders = []; // As the turret points ahead.
    private bool[] _turns = []; // Per collider.
    private BoxProbe?[] _turretProbes = [];
    private Turret.Clear? _turretClear;
    private PhysicsWorld? _turretWorld;
    private float _turretSettled; // Where the colliders are.

    /// <summary>Null for a vehicle without one.</summary>
    public Turret? Turret { get; private set; }

    /// <summary>
    /// Pose of what turns with a turret that <see cref="TurretDefinition.CarriesBody"/>, between the last two steps: placed there, the body as defined is
    /// where it shows. That of the vehicle for others.
    /// </summary>
    public void InterpolateBodywork(float alpha, out Vector3 position, out Quaternion rotation)
    {
        InterpolatePlate(alpha, out position, out rotation);
        if (Turret is not { Definition.CarriesBody: true } turret)
        {
            return;
        }

        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -turret.Interpolate(alpha));
        var axis = new Vector3(0f, 0f, -turret.Definition.Forward);
        position += Vector3.Transform(axis - Vector3.Transform(axis, turn), rotation);
        rotation = Quaternion.Normalize(rotation * turn);
    }

    /// <summary>The same for the plate under the ring its cab turns on (<see cref="LevelingDefinition"/>): kept level, it does not turn. That of the vehicle without one.</summary>
    public void InterpolatePlate(float alpha, out Vector3 position, out Quaternion rotation)
    {
        InterpolateBody(alpha, out position, out rotation);
        if (CabLeveling is { } leveling)
        {
            var level = leveling.Interpolate(alpha);
            var pivot = leveling.Definition.Pivot;
            position += Vector3.Transform(pivot - Vector3.Transform(pivot, level), rotation);
            rotation = Quaternion.Normalize(rotation * level);
        }
    }

    /// <summary>What keeps its cab level; null for a vehicle without.</summary>
    public CabLeveling? CabLeveling { get; private set; }

    /// <summary>What a turret carries shows somewhere else at each frame.</summary>
    public bool BodyworkMoving => Turret is { Moving: true } || CabLeveling is { Moving: true };

    /// <summary>Centre of mass without goods: that of a body on its undercarriage turns with it, that of a tipping bed goes up with it.</summary>
    private Vector3 EmptyCenterOfMass => Turret is { Definition.CarriesBody: true } turret && IsTracked // A cab alone weighs too little.
        ? Vector3.Transform(Definition.Chassis.CenterOfMass, turret.Turn(turret.Angle))
        : Definition.Chassis.CenterOfMass + BedShift;

    /// <summary>What the engine gives to turn a body or raise a bed, as a share of its torque.</summary>
    private float WorkLoad => LiftLoad + SwingLoad + SteeringLoad;

    private float SwingLoad => Turret is { Definition.CarriesBody: true, Moving: true } ? SwingPower : 0f;

    /// <summary>The boxes of a turret, in vehicle space, straight ahead.</summary>
    private static ColliderBox[] TurretBoxes(VehicleDefinition d) => d.Turret is not { } turret ? [] : Array.ConvertAll(turret.Boxes, b =>
        new ColliderBox(new Vector3(b.Offset, (b.Bottom + b.Top) * 0.5f, -turret.Forward - b.Forward), new Vector3(b.Width, b.Top - b.Bottom, b.Length) * 0.5f));

    private void SetUpTurret(PhysicsWorld world, int boxes)
    {
        if (Definition.Turret is not { } definition)
        {
            return;
        }

        Turret = new Turret(definition);
        CabLeveling = definition.Leveling != null ? new CabLeveling(definition.Leveling) : null;
        _turretWorld = world;
        _straightColliders = [.. _colliders];
        _turns = new bool[_colliders.Length];
        _turretProbes = new BoxProbe?[_colliders.Length];
        var hull = Definition.Hull is { } h ? (h.Bottom + h.Top) * 0.5f : float.NaN;
        var carried = IsTracked ? _colliders.Length : 2 + Definition.Chassis.Boxes.Length; // The lower body, the cab and their boxes: the undercarriage comes after.
        for (var i = 0; i < _colliders.Length; i++)
        {
            var isHull = _colliders[i].Center is { X: 0f } at && MathF.Abs(at.Y - hull) < 1e-4f;
            _turns[i] = definition.CarriesBody ? !isHull && i < carried : i >= _colliders.Length - boxes;
            _turretProbes[i] = _turns[i] ? world.CreateBoxProbe(Vector3.Max(_colliders[i].HalfExtents - new Vector3(ProbeShrink), new Vector3(0.01f))) : null;
        }

        _turretClear = TurretClears;
    }

    private bool TurretClears(float angle) => !TurretMeets(angle) || TurretMeets(Turret!.Angle); // Already in something: free to get out.

    private bool TurretMeets(float angle)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -angle);
        for (var i = 0; i < _turns.Length; i++)
        {
            if (_turns[i])
            {
                var box = Turned(i, turn);
                if (_turretWorld!.Overlaps(_turretProbes[i]!, Body.Position + Vector3.Transform(box.Center, Body.Rotation), Body.Rotation * box.Rotation, Body, _hingedBody ?? StrappedTo?.Body))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private ColliderBox Turned(int i, Quaternion turn)
    {
        var axis = new Vector3(0f, 0f, -Definition.Turret!.Forward);
        var box = _straightColliders[i];
        return box with { Center = axis + Vector3.Transform(box.Center - axis, turn), Rotation = Quaternion.Normalize(turn * box.Rotation) };
    }

    /// <summary>Also for a sleeping vehicle: its driver may look around.</summary>
    private void StepTurret(float dt)
    {
        if (Turret is not { } turret)
        {
            return;
        }

        if (Frozen)
        {
            turret.Leave();
        }
        else
        {
            var ahead = Vector3.Transform(-Vector3.UnitZ, Body.Rotation);
            float? view = Controls.Aims && EngineRunning ? Controls.Aim - MathF.Atan2(ahead.X, -ahead.Z) : null;
            var swing = EngineRunning ? Controls.Swing : 0f; // The engine turns both.
            turret.Step(view, swing, _turretClear!, dt);
        }

        StepLeveling(dt);

        if (!turret.Moving && turret.Angle != _turretSettled)
        {
            SettleTurret();
        }
    }

    private void StepLeveling(float dt)
    {
        if (CabLeveling is not { } leveling)
        {
            return;
        }

        if (Frozen)
        {
            leveling.Settle();
            return;
        }

        var facing = Body.Rotation;
        var pitch = MathF.Asin(Math.Clamp(Vector3.Transform(-Vector3.UnitZ, facing).Y, -1f, 1f));
        var roll = MathF.Asin(Math.Clamp(Vector3.Transform(Vector3.UnitX, facing).Y, -1f, 1f));
        leveling.Step(pitch, roll, EngineRunning, dt);
    }

    /// <summary>Allocates: once each time it comes to rest.</summary>
    private void SettleTurret()
    {
        _turretSettled = Turret!.Angle;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -_turretSettled);
        for (var i = 0; i < _turns.Length; i++)
        {
            _colliders[i] = _turns[i] ? Turned(i, turn) : _colliders[i];
            if (_walkColliders != null)
            {
                _walkColliders[i] = _colliders[i]; // They come first.
            }
        }

        if (StrappedTo == null) // Else its carrier has its boxes.
        {
            RefreshColliders();
            _loadsChanged |= Definition.Turret!.CarriesBody && IsTracked; // Weighed again.
        }
    }
}
