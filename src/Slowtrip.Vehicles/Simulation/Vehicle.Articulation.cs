using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// A vehicle in two frames (<see cref="Simulation.Articulation"/>): <see cref="Body"/> is the main one, with the cab, and the hinged one is a second body on a
/// motorized hinge. Each has its own weight and boxes, so folding changes the balance and the outline of the vehicle by itself, without rebuilding
/// anything. Vehicle space is that of the main frame; that of the hinged one is the same, straight ahead. One that also rolls hangs from a third body, the joint: it
/// steers on the hinge, and the frame rolls on it, freely until the vehicle is parked.
/// </summary>
public sealed partial class Vehicle
{
    private const float RollLockBelow = 0.1f; // m/s.
    private const float SteeringPower = 0.06f; // Share of the engine's torque the steering pump takes.
    private const float CornerEaseFrom = 0.75f; // Of the side acceleration that is the most in a turn: from there on the throttle fades...
    private const float CornerEaseTo = 1f; // ...to nothing here: kept folded, it must not speed up until it tips over.

    /// <summary>One of the bodies, during a step.</summary>
    private struct BodyFrame
    {
        public PhysicsBody Body;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Up;
        public Vector3 Forward;
        public Vector3 Right;
        public int Contacts; // Wheels of its own on the ground.

        public void Place()
        {
            Position = Body.Position;
            Rotation = Body.Rotation;
            Up = Vector3.Transform(Vector3.UnitY, Rotation);
            Forward = Vector3.Transform(-Vector3.UnitZ, Rotation);
            Right = Vector3.Transform(Vector3.UnitX, Rotation);
        }
    }

    private BodyFrame[] _frames = []; // The main one, then the hinged one if any.
    private int[] _axleFrame = []; // Per axle.
    private PhysicsBody? _hingedBody;
    private PhysicsBody? _hingedProxy; // As _wheelProxy.
    private PhysicsJoint? _hinge;
    private PhysicsBody? _knuckle; // Between the two, for one that rolls...
    private PhysicsJoint? _bearing; // ...on this.
    private bool _rollLocked;
    private ColliderBox[] _straightBoxes = []; // Boxes, then wheel boxes, then underbody ones of the hinged frame, straight ahead.
    private int _mainBoxes; // How many of _colliders are the main frame's: the others follow.
    private float _placedAngle; // Where the colliders are.
    private float _placedRoll;
    private Vector3 _hingedInertiaBox;

    /// <summary>Null for a vehicle in one frame.</summary>
    public Articulation? Articulation { get; private set; }

    /// <summary>The body of the hinged frame, as <see cref="Body"/> is that of the main one; null for a vehicle in one frame.</summary>
    public PhysicsBody? HingedBody => _hingedBody;

    private PhysicsBody BodyOf(int axle) => _frames[_axleFrame[axle]].Body;

    /// <summary>What a cable or a tow bar at that end pulls on.</summary>
    internal PhysicsBody BodyAt(VehicleSide side) => Definition.IsHinged(side) ? _hingedBody! : Body;

    /// <summary>World position of something fitted at that end, given in vehicle space straight ahead, between the last two steps.</summary>
    public Vector3 InterpolatePoint(Vector3 local, VehicleSide side, float alpha) =>
        InterpolatePoint(Definition.IsHinged(side) ? Vector3.Transform(local, InterpolateHinge(alpha)) : local, alpha);

    /// <summary>The boxes of a tow bar go with the hinged frame; none to take them off. Allocates.</summary>
    private void SetHingedBar(ColliderBox[] bar) => PhysicsWorld.SetColliders(
        _hingedBody!, [.. HingedBoxes(Definition), .. bar], WheelsOn(Definition, _straightBoxes[(_colliders.Length - _mainBoxes)..][.._wheelColliders.Length], hinged: true));

    /// <summary>What the main body meets the world with.</summary>
    private ReadOnlySpan<ColliderBox> MainColliders => _colliders.AsSpan(0, _mainBoxes);

    private float SteeringLoad => Articulation is { Steering: true } ? SteeringPower : 0f;

    /// <summary>Where the hinged frame is, between the last two steps, in vehicle space; the identity for a vehicle in one frame.</summary>
    public Matrix4x4 InterpolateHinge(float alpha) => Articulation is { } hinge ? hinge.Definition.Turn(hinge.Interpolate(alpha), hinge.InterpolateRoll(alpha)) : Matrix4x4.Identity;

    /// <summary>Pose of the frame the engine is on, between the last two steps: placed there, it shows where it is defined. That of <see cref="InterpolateBodywork"/> for most.</summary>
    public void InterpolateEngine(float alpha, out Vector3 position, out Quaternion rotation)
    {
        if (Definition.Chassis.Undercarriage.Length > 0 && !Definition.EngineHinged)
        {
            InterpolateBody(alpha, out position, out rotation); // Only the cab turns.
            return;
        }

        InterpolateAt(Definition.EngineHinged, alpha, out position, out rotation);
    }

    /// <summary>The same for the goods.</summary>
    public void InterpolateCargo(float alpha, out Vector3 position, out Quaternion rotation) => InterpolateAt(Definition.CargoHinged, alpha, out position, out rotation);

    private void InterpolateAt(bool hinged, float alpha, out Vector3 position, out Quaternion rotation)
    {
        if (!hinged || Articulation is not { } hinge)
        {
            InterpolateBodywork(alpha, out position, out rotation);
            return;
        }

        InterpolateBody(alpha, out var at, out var facing);
        (position, rotation) = HingedPose(at, facing, hinge.Interpolate(alpha), hinge.InterpolateRoll(alpha));
    }

    /// <summary>The boxes of the hinged frame, straight ahead, in vehicle space.</summary>
    private static ColliderBox[] HingedBoxes(VehicleDefinition d) => [.. Array.ConvertAll(d.Articulation!.Boxes, BoxOf), .. BogieBoxes(d, hinged: true)];

    private static ColliderBox BoxOf(BodyBoxDefinition b) =>
        new(new Vector3(b.Offset, (b.Bottom + b.Top) * 0.5f, -b.Forward), new Vector3(b.Width, b.Top - b.Bottom, b.Length) * 0.5f);

    /// <summary>Those of the boxes of wheels, in pairs, that go with a frame.</summary>
    private static ColliderBox[] WheelsOn(VehicleDefinition d, ColliderBox[] wheels, bool hinged) =>
        d.Articulation == null ? hinged ? [] : wheels : [.. wheels.Where((_, i) => d.IsHinged(i / 2) == hinged)];

    /// <summary>The main body is what is left of the vehicle without its hinged frame.</summary>
    private static DynamicBodyDesc WithoutHinged(VehicleDefinition d, in DynamicBodyDesc whole)
    {
        if (d.Articulation is not { } hinge)
        {
            return whole;
        }

        var mass = whole.Mass - hinge.Mass - hinge.JointMass;
        return whole with { Mass = mass, CenterOfMass = ((whole.CenterOfMass * whole.Mass) - (hinge.CenterOfMass * hinge.Mass) - (hinge.RollPivot * hinge.JointMass)) / mass };
    }

    private void SetUpFrames(PhysicsWorld world, Vector3 position, Quaternion rotation)
    {
        _axleFrame = new int[_axles.Length];
        _frames = new BodyFrame[Definition.Articulation != null ? 2 : 1];
        _frames[0].Body = Body;
        _mainBoxes = _colliders.Length;
        if (Definition.Articulation is not { } definition)
        {
            return;
        }

        for (var a = 0; a < _axleFrame.Length; a++)
        {
            _axleFrame[a] = Definition.IsHinged(a) ? 1 : 0;
        }

        Articulation = new Articulation(definition);
        var boxes = HingedBoxes(Definition);
        var wheels = WheelsOn(Definition, _wheelColliders, hinged: true);
        var (front, rear) = definition.Ends;
        var top = boxes.Max(b => b.Center.Y + b.HalfExtents.Y);
        _hingedBody = world.CreateDynamicBody(new DynamicBodyDesc(
            Boxes: boxes,
            WheelBoxes: wheels,
            CenterOfMass: definition.CenterOfMass,
            Mass: definition.Mass,
            InertiaBoxSize: _hingedInertiaBox = new Vector3(Definition.OverallWidth * 0.85f, top * 0.75f, front - rear), // The wheels are the heavy part, at both sides.
            Friction: 0.6f), position, rotation);
        _frames[1].Body = _hingedBody;
        if (definition.MaxRoll > 0f)
        {
            JoinRolling(world, definition, position, rotation);
        }
        else
        {
            world.JoinAsOne(Body, _hingedBody);
            _hinge = world.CreateHinge(Body, _hingedBody, definition.Pivot, definition.Pivot, Vector3.UnitY, definition.Most, definition.Torque);
        }

        _colliders = [.. _colliders, .. boxes];
    }

    /// <summary>
    /// The joint, as heavy as a real one but harder to turn, as if its weight were spread wider: all that the rams push goes through it, and between two frames of several
    /// tonnes the solver would leave a light one soft. Next to theirs, what that adds does not show.
    /// </summary>
    private void JoinRolling(PhysicsWorld world, ArticulationDefinition definition, Vector3 position, Quaternion rotation)
    {
        const float Half = 0.15f; // m. Well within the plates of both frames: it meets nothing before them.
        const float Spread = 3f; // m.
        var pivot = definition.RollPivot;
        _knuckle = world.CreateDynamicBody(new DynamicBodyDesc(
            Boxes: [new ColliderBox(pivot, new Vector3(Half))],
            WheelBoxes: [],
            CenterOfMass: pivot,
            Mass: definition.JointMass,
            InertiaBoxSize: new Vector3(Spread),
            Friction: 0.6f), position, rotation);
        world.JoinAsOne(Body, _knuckle, _hingedBody!);
        _hinge = world.CreateHinge(Body, _knuckle, pivot, pivot, Vector3.UnitY, definition.Most, definition.Torque);
        _bearing = world.CreateHinge(_knuckle, _hingedBody!, pivot, pivot, Vector3.UnitZ, definition.MostRoll, definition.RollLock, definition.RollFriction);
        _bearing.FreeHinge();
    }

    /// <summary>Once the parts under the body are known.</summary>
    private void SetUpHingedProxy(PhysicsWorld world, Vector3 position, Quaternion rotation)
    {
        if (Articulation == null)
        {
            return;
        }

        var wheels = WheelsOn(Definition, _wheelColliders, hinged: true);
        ColliderBox[] parts = [.. _underbodyColliders.Where((_, i) => Definition.IsHinged(_underbody[i].Axle))];
        _hingedProxy = world.CreateWheelProxy([.. wheels, .. parts], position, rotation);
        _straightBoxes = [.. _colliders.AsSpan(_mainBoxes), .. _wheelColliders, .. _underbodyColliders];
    }

    /// <summary>What pushes loose props and goes with the main body.</summary>
    private ColliderBox[] MainProxyBoxes() =>
        [.. WheelsOn(Definition, _wheelColliders, hinged: false), .. _underbodyColliders.Where((_, i) => !Definition.IsHinged(_underbody[i].Axle))];

    private void PlaceFrames()
    {
        for (var i = 0; i < _frames.Length; i++)
        {
            _frames[i].Place();
            _frames[i].Contacts = 0;
        }
    }

    /// <summary>The driver folds the vehicle, or lets it straighten as it rolls; standing, or without the engine, it stays as it is.</summary>
    private void StepArticulation(float dt)
    {
        if (Articulation is not { } articulation)
        {
            return;
        }

        _steer = BogieTracks is { Moving: true } ? 0f : Controls.Steer;
        var rate = articulation.Step(_steer, EngineRunning, FurthestFold(), ForwardSpeed, dt);
        _hinge!.DriveHinge(articulation.Definition.Yaw(rate));
        _steering = articulation.Share;
        LockRoll(HandbrakeEngaged && MathF.Abs(ForwardSpeed) < RollLockBelow);
        if (articulation.Moving)
        {
            Body.ResetSleepTimer();
            _hingedBody!.ResetSleepTimer();
            _knuckle?.ResetSleepTimer();
        }
    }

    /// <summary>The brake on the bearing comes in by itself once the vehicle is parked, and goes as it drives off.</summary>
    private void LockRoll(bool locked)
    {
        if (_bearing == null || locked == _rollLocked)
        {
            return;
        }

        _rollLocked = locked;
        if (locked)
        {
            _bearing.DriveHinge(0f);
        }
        else
        {
            _bearing.FreeHinge();
        }
    }

    /// <summary>Most side acceleration to turn with, m/s².</summary>
    private float MostCornering => MathF.Min(Definition.Tire.Friction, Definition.Handling.SteerTipShare * _tipThreshold) * Gravity;

    /// <summary>Angle that turns as tight as is safe at this speed, radians: both frames share it.</summary>
    private float FurthestFold() => 2f * MathF.Atan(Definition.FoldingBase * 0.5f * MostCornering / MathF.Max(ForwardSpeed * ForwardSpeed, 0.1f));

    /// <summary>1, less to 0 as a vehicle kept folded nears the speed at which it cannot hold that turn.</summary>
    private float CornerThrottle()
    {
        if (Articulation is not { } articulation)
        {
            return 1f;
        }

        var cornering = ForwardSpeed * ForwardSpeed * 2f * MathF.Tan(MathF.Abs(articulation.Angle) * 0.5f) / Definition.FoldingBase;
        return Math.Clamp((CornerEaseTo - (cornering / MostCornering)) / (CornerEaseTo - CornerEaseFrom), 0f, 1f);
    }

    /// <summary>Straight ahead again, still, where it is.</summary>
    internal void Straighten() => Fold(0f);

    /// <summary>Folded at once, still, where it is: -1 all the way left to 1 right. Nothing for a vehicle in one frame.</summary>
    public void Fold(float share)
    {
        if (Articulation != null)
        {
            Articulation.Set(share * Articulation.Definition.Most);
            PlaceHinged(Body.Position, Body.Rotation);
        }
    }

    /// <summary>Puts the hinged frame, still, where it goes with the main one at that pose.</summary>
    private void PlaceHinged(Vector3 position, Quaternion rotation)
    {
        if (Articulation is not { } articulation)
        {
            return;
        }

        var (at, turned) = HingedPose(position, rotation, articulation.Angle, articulation.Roll);
        if (_knuckle != null)
        {
            var (jointAt, jointTurned) = HingedPose(position, rotation, articulation.Angle, 0f);
            if (_knuckle.InWorld)
            {
                _knuckle.Reset(jointAt, jointTurned);
                _bearing!.Reset();
            }
            else
            {
                _knuckle.Carry(jointAt, jointTurned);
            }
        }

        if (_hingedBody!.InWorld)
        {
            _hingedBody.Reset(at, turned);
            _hingedProxy!.Reset(at, turned);
            _hinge!.Reset();
        }
        else
        {
            _hingedBody.Carry(at, turned);
        }

        PlaceHingedBoxes();
    }

    private (Vector3 Position, Quaternion Rotation) HingedPose(Vector3 position, Quaternion rotation, float angle, float roll)
    {
        var definition = Articulation!.Definition;
        var turn = definition.Rotation(angle, roll);
        var pivot = definition.RollPivot;
        return (position + Vector3.Transform(pivot - Vector3.Transform(pivot, turn), rotation), Quaternion.Normalize(rotation * turn));
    }

    /// <summary>After the physics step.</summary>
    private void MeasureArticulation()
    {
        if (Articulation is { } articulation)
        {
            articulation.Measure(articulation.Definition.Yaw(_hinge!.HingeAngle), _bearing?.HingeAngle ?? 0f); // Yaw is its own inverse.
            _steering = articulation.Share;
            PlaceHingedBoxes();
        }
    }

    /// <summary>What people on foot meet, and what is shown, where the hinged frame is now.</summary>
    private void PlaceHingedBoxes()
    {
        const float Close = 1e-4f; // rad
        var articulation = Articulation!;
        if (MathF.Abs(articulation.Angle - _placedAngle) < Close && MathF.Abs(articulation.Roll - _placedRoll) < Close)
        {
            return;
        }

        _placedAngle = articulation.Angle;
        _placedRoll = articulation.Roll;
        var turn = articulation.Definition.Rotation(_placedAngle, _placedRoll);
        var pivot = articulation.Definition.RollPivot;
        var own = _colliders.Length - _mainBoxes;
        for (var i = 0; i < own; i++)
        {
            _colliders[_mainBoxes + i] = Turned(_straightBoxes[i]);
        }

        for (var i = 0; i < _wheelColliders.Length; i++)
        {
            _wheelColliders[i] = Definition.IsHinged(i / 2) ? Turned(_straightBoxes[own + i]) : _wheelColliders[i];
        }

        for (var i = 0; i < _underbodyColliders.Length; i++)
        {
            _underbodyColliders[i] = Definition.IsHinged(_underbody[i].Axle) ? Turned(_straightBoxes[own + _wheelColliders.Length + i]) : _underbodyColliders[i];
        }

        ColliderBox Turned(in ColliderBox box) => box with { Center = pivot + Vector3.Transform(box.Center - pivot, turn), Rotation = turn };
    }

    /// <summary>A wheel as the main frame sees it.</summary>
    private void TurnPose(int wheel, ref WheelPose pose)
    {
        if (Articulation is { } articulation && _axleFrame[wheel / 2] == 1)
        {
            var yaw = articulation.Definition.Yaw(articulation.Angle);
            var pivot = articulation.Definition.RollPivot;
            pose.Center = pivot + Vector3.Transform(pose.Center - pivot, articulation.Definition.Rotation(articulation.Angle, articulation.Roll));
            pose.Steer -= yaw; // To the right.
            pose.Camber += articulation.Roll;
        }
    }

    /// <summary>Velocity of the whole vehicle: that of its centre of mass.</summary>
    private Vector3 WholeVelocity => _hingedBody is { } hinged
        ? ((Body.LinearVelocity * Body.Mass) + (hinged.LinearVelocity * hinged.Mass) + ((_knuckle?.LinearVelocity ?? default) * (_knuckle?.Mass ?? 0f))) / Mass : Body.LinearVelocity;

    /// <summary>Forces added to it since the last physics step, N.</summary>
    private Vector3 WholeForce => _hingedBody is { } hinged ? Body.AccumulatedForce + hinged.AccumulatedForce : Body.AccumulatedForce;

    /// <summary>The same acceleration for all of it, m/s².</summary>
    private void Accelerate(Vector3 acceleration)
    {
        Body.AddForce(acceleration * (_hingedBody != null ? Body.Mass : Mass));
        _hingedBody?.AddForce(acceleration * _hingedBody.Mass);
        _knuckle?.AddForce(acceleration * _knuckle.Mass);
    }

    /// <summary>Puts it to sleep at once, as it is.</summary>
    internal void Sleep()
    {
        Body.Sleep();
        _hingedBody?.Sleep();
        _knuckle?.Sleep();
    }

    private void LeaveWorld()
    {
        if (_hingedBody != null)
        {
            _hinge!.Enabled = false;
            if (_knuckle != null)
            {
                _bearing!.Enabled = false;
                _knuckle.Leave();
            }

            _hingedBody.Leave();
            _hingedProxy!.Leave();
        }

        Body.Leave();
        _wheelProxy.Leave();
    }

    /// <param name="carrier">What it stood on.</param>
    private void ReturnToWorld(PhysicsBody carrier)
    {
        Body.Return(carrier.PointVelocity(Body.CenterOfMass), carrier.AngularVelocity);
        _wheelProxy.Return(Vector3.Zero, Vector3.Zero);
        if (_hingedBody != null)
        {
            _hingedBody.Return(carrier.PointVelocity(_hingedBody.CenterOfMass), carrier.AngularVelocity);
            _hingedProxy!.Return(Vector3.Zero, Vector3.Zero);
            if (_knuckle != null)
            {
                _knuckle.Return(carrier.PointVelocity(_knuckle.CenterOfMass), carrier.AngularVelocity);
                _bearing!.Enabled = true;
                _bearing.Reset();
            }

            _hinge!.Enabled = true;
            _hinge.Reset();
        }
    }
}
