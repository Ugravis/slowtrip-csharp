using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Sim.Cargo;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Interiors;
using Slowtrip.Vehicles.Towing;
using Slowtrip.Vehicles.Winching;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// One simulated vehicle: a Jolt rigid body carried by cast wheels (a ray and a swept tire). Per-wheel state lives in
/// arrays sized once at creation: stepping allocates nothing. Keeps the last two step poses so the
/// renderer can interpolate between them.
/// </summary>
public sealed partial class Vehicle
{
    private readonly WheelLayout[] _layout;
    private readonly WheelState[] _wheels;
    private readonly WheelPose[] _pose;
    private readonly WheelPose[] _previousPose;
    private readonly float[] _rollCenterHeight; // Per axle: where side forces reach the body.
    private readonly float[] _pitchCenterHeight; // Per axle: where drive and brake forces do.
    private readonly float[] _axleSideForce; // Per axle: last step's tire side forces, body right axis.
    private readonly bool[] _axleDriven; // Per axle, this step: always-driven axles, plus all in four-wheel drive.
    private readonly TireInput[] _tireInputs; // Per wheel, this step's scratch from here on.
    private readonly Vector3[] _contactX;
    private readonly Vector3[] _contactY;
    private readonly Vector3[] _tireForce; // Per wheel, this step: the tire's force on the body.
    private readonly WheelSpin[] _spins;
    private readonly float[] _spinOmega;
    private readonly float[] _spinTorque;
    private readonly int[] _bogiePartner; // Per axle: the other axle of its bogie, or -1.
    private readonly float[] _bogieEnds; // Per wheel, this step: spring seat compression at the other end of its leaf pack.
    private readonly float[] _swingHold; // Per wheel, this step, the first one of a beam that rocks: its load less the other one's that a stop holds, N...
    private readonly bool[] _swingStopped; // ...when they are on one.
    private readonly float _fixedSteerPivot;
    private float _rearSteerBlend; // 0..1: how far the rear axles steer.
    private float _tipThreshold; // Side acceleration that lifts the inner wheels of a rigid vehicle, g.
    private readonly float _driveRadius; // Wheel radius of the first always-driven axle.
    private PowertrainState _powertrain;
    private DrivelineState _driveline;
    private float _launch; // 0..1: revs held when the handbrake is released at rest, fading out over the launch.
    private float _rangeShiftBlend; // 0..1: how far the ease-down for low range has faded in.
    private Vector3 _position;
    private Vector3 _previousPosition;
    private float _steeringPose; // -1..1, at the last step and the one before.
    private float _previousSteeringPose;
    private Quaternion _rotation;
    private Quaternion _previousRotation;
    private ColliderBox[] _colliders;
    private readonly ColliderBox[] _wheelColliders;
    private ColliderBox[] _barColliders = [];
    private int _restSnapshots; // EndStep calls since the body fell asleep, capped at 2.
    private readonly PhysicsBody _wheelProxy; // Wheel boxes that push loose props: the wheels themselves are swept cylinders.
    private readonly ColliderBox[]? _walkColliders; // Null: the same as those of the body.
    private bool _wheelProxyMoving;
    private readonly WheelShape[] _wheelShapes; // Per axle: the tire swept along the suspension axis.
    private readonly UnderbodyPart[] _underbody; // Axles, springs and arms, axle by axle.
    private readonly WheelShape[] _underbodyShapes;
    private readonly UnderbodyContact[] _underbodyContacts;
    private readonly ColliderBox[] _underbodyColliders;
    private readonly Winch[] _winches;
    private readonly LeafTest? _doorMeets;
    private readonly (int Door, int Leaf, PhysicsBody Proxy)[] _doorProxies = [];
    private Vector3 _doorVelocity; // Of the body at the last step, for its doors.
    private const float MostJolt = 60f; // m/s² its doors feel, at most.
    private float _tirePressureTarget;
    private readonly Vector3[] _met; // Per wheel: where its tire first touches, as found: not eased like its contact. For display.
    private readonly TireContact[] _tires; // Per wheel, this step: what its tire meets.
    private readonly TireGrip[] _grip = new TireGrip[Enum.GetValues<SurfaceKind>().Length]; // At the current pressure, per SurfaceKind.

    /// <summary>Wheels' spin angles (<see cref="WheelPose.Spin"/>) go back by this much once past it, rad: small angles keep their precision.</summary>
    public const float SpinWrap = 64f * MathF.Tau;

    public Vehicle(VehicleDefinition definition, PhysicsWorld world, Vector3 position, Quaternion rotation)
    {
        Definition = definition;
        _axles = RollingAxles(definition);
        _layout = BuildLayout(definition, _axles, world.Gravity.Length());
        _fifthWheel = Array.Find(definition.Hitches, h => h.Kind.IsFifthWheel());
        _plateHeight = _fifthWheel != null ? _fifthWheel.Height - HitchDefinition.WaitingDrop : 0f;
        _postFoot = PostRaised;
        _suspensions = Array.ConvertAll(_axles, axle => axle.Suspension with { });
        _wheels = new WheelState[_layout.Length];
        _pose = new WheelPose[definition.WheelCount];
        _previousPose = new WheelPose[definition.WheelCount];
        _rollCenterHeight = new float[_axles.Length];
        _pitchCenterHeight = new float[_axles.Length];
        _axleSideForce = new float[_axles.Length];
        _axleDriven = new bool[_axles.Length];
        _bogiePartner = new int[_axles.Length];
        _bogieEnds = new float[_layout.Length];
        _swingHold = new float[_layout.Length];
        _swingStopped = new bool[_layout.Length];
        _fixedSteerPivot = definition.FixedSteerPivot;
        _driveline = InitialDriveline;
        _tireInputs = new TireInput[_layout.Length];
        _contactX = new Vector3[_layout.Length];
        _contactY = new Vector3[_layout.Length];
        _tireForce = new Vector3[_layout.Length];
        _tires = new TireContact[_layout.Length];
        _met = new Vector3[_layout.Length];
        _spins = new WheelSpin[_layout.Length];
        _spinOmega = new float[_layout.Length];
        _spinTorque = new float[_layout.Length];
        _wheelShapes = new WheelShape[_axles.Length];
        _tirePressureTarget = TirePressure = definition.Tire.Pressure.Road;
        SetUpBogies(world);
        UpdateGrip();
        Mass = definition.RunningMass;
        CenterOfMass = definition.Chassis.CenterOfMass;
        Cargo = new CargoHold(definition.Cargo.MaxVolume, definition.Cargo.MaxWeight, definition.Cargo.Liquid);
        UpdateBalance();
        for (var a = 0; a < _axles.Length; a++)
        {
            var axle = _axles[a];
            _bogiePartner[a] = a < definition.Axles.Length ? definition.BogiePartner(a) : -1;
            if (axle.Driven && _driveRadius == 0f)
            {
                _driveRadius = axle.Wheel.Radius;
            }

            _wheelShapes[a] = world.CreateWheelShape(axle.Wheel.Radius, TreadHalfWidth(axle.Wheel));
            var linkHeight = axle.Suspension.IsBeam ? axle.Wheel.Radius : 0.1f;
            _rollCenterHeight[a] = axle.Suspension.RollCenterHeight ?? linkHeight;
            _pitchCenterHeight[a] = IsTracked ? BeltPitchHeight * definition.Chassis.CenterOfMassHeight : AntiPitch * linkHeight; // Tuning the roll leaves squat, dive and climbing alone.
            if (IsCycle)
            {
                (_rollCenterHeight[a], _pitchCenterHeight[a]) = CycleForceHeights(definition.Chassis);
            }
        }

        if (definition.Tracks is { } tracks)
        {
            _driveRadius = tracks.Driving.Radius;
            SetUpTracks();
        }

        _wheelColliders = WheelBoxes();
        var turretBoxes = TurretBoxes(definition);
        var desc = WithoutHinged(definition, BodyDesc(definition, WheelsOn(definition, _wheelColliders, hinged: false)));
        var bedCollider = desc.Boxes.Length;
        desc = desc with { Boxes = [.. desc.Boxes, .. TipperBox(definition), .. turretBoxes] };
        _colliders = [.. desc.Boxes];
        _emptyInertiaBox = desc.InertiaBoxSize;
        (_mainMass, _mainCenter) = (desc.Mass, desc.CenterOfMass);
        Body = world.CreateDynamicBody(desc, position, rotation);
        SetUpFrames(world, position, rotation);
        _walkColliders = IsTracked ? BodyAndBelts() : null;
        SetUpTurret(world, turretBoxes.Length);
        SetUpTipper(world, bedCollider);
        _underbody = UnderbodyPart.Build(definition, _layout);
        _underbodyContacts = new UnderbodyContact[_underbody.Length];
        _underbodyShapes = Array.ConvertAll(_underbody, p => world.CreateWheelShape(p.Radius, p.HalfWidth));
        _underbodyColliders = UnderbodyBoxes();
        _wheelProxy = world.CreateWheelProxy(MainProxyBoxes(), position, rotation);
        SetUpHingedProxy(world, position, rotation);
        _fuel = definition.Fuel.Capacity;
        _bottoming = new ImpactMeter[_layout.Length];
        _mostPerImpact = MostPerImpact * MathF.Pow(MostGrowth, (definition.Durability - 1000f) / 1000f);
        _winches = Array.ConvertAll(definition.Winches, w => new Winch(this, w));
        _ridePush = new Vector3[_layout.Length];
        _deck = definition.Trailer?.Deck;
        Scope = new GroundScope(false, Body);
        if (_deck != null)
        {
            var ramps = _deck.Ramps;
            var ramp = new ColliderBox(Vector3.Zero, new Vector3(ramps.Width, ramps.Thickness, ramps.Length) * 0.5f);
            _fixedFloors = _deck.Floors(definition.Chassis);
            _platforms = [world.CreatePlatform(_fixedFloors, Body), world.CreatePlatform([ramp], Body), world.CreatePlatform([ramp], Body)];
            if (definition.Chassis.Neck != null)
            {
                _neckAngle = _previousNeckAngle = NeckRampDown;
                _platforms = [.. _platforms, world.CreatePlatform([NeckBoard(-1f), NeckBoard(1f)], Body)];
                _platforms[3].SetEnabled(true);
            }

            _platforms[0].SetEnabled(true);
            StowRamps();
        }

        if (definition.Interior != null)
        {
            Interior = new VehicleInterior(definition);
            _doorMeets = DoorTest(world);
            _doorProxies = DoorProxies(world);
        }

        ResetCargo();
        Teleport(position, rotation);
        _parked = ParkedState.Settling;
        PlacePlatforms();
    }

    public VehicleDefinition Definition { get; }

    /// <summary>
    /// Collision shape, in vehicle space: the lower body (full length, up to the belt line) then the
    /// cab on top of it, then the other boxes of the body. People on foot meet <see cref="WalkColliders"/>.
    /// </summary>
    public ReadOnlySpan<ColliderBox> Colliders => _colliders;

    /// <summary>What stops people on foot, in vehicle space: <see cref="Colliders"/>, with the belts of a vehicle on tracks, or the walls, doors and furniture of an <see cref="Interior"/>. Always as many.</summary>
    public ReadOnlySpan<ColliderBox> WalkColliders => Interior != null ? Interior.Boxes : _walkColliders ?? _colliders;

    /// <summary>Doors, lights and taps of a body people walk in; null for others.</summary>
    public VehicleInterior? Interior { get; }

    /// <summary>Someone whose feet are at <paramref name="feet"/>, world space, stands in its <see cref="Interior"/>.</summary>
    public bool Holds(Vector3 feet) => Definition.Interior is { } room && room.Contains(ToLocal(feet));

    /// <summary>
    /// Where the driver stands after getting out, in vehicle space: on the ground beside the driver's door, <paramref name="clearance"/> meters from the
    /// body's side and from the belts, wherever the body points on its undercarriage.
    /// </summary>
    public Vector3 DriverExitPoint(float clearance)
    {
        var d = Definition;
        if (Turret is not { Definition.CarriesBody: true } turret)
        {
            return new Vector3(-((d.OverallWidth * 0.5f) + clearance), 0f, -d.Driver.SeatForward);
        }

        var way = Vector3.TransformNormal(-Vector3.UnitX, turret.Turn(turret.Angle)); // Their left.
        var aside = ((d.OverallWidth * 0.5f) + clearance) / MathF.Max(MathF.Abs(way.X), 1e-3f);
        var along = ((d.OverallLength * 0.5f) + clearance) / MathF.Max(MathF.Abs(way.Z), 1e-3f);
        return way * MathF.Min(aside, along);
    }

    /// <summary>World point in vehicle space, at the last step.</summary>
    public Vector3 ToLocal(Vector3 point) => Vector3.Transform(point - Body.Position, Quaternion.Conjugate(Body.Rotation));

    /// <summary>One step of the doors. Cheap when nothing moves. Allocates once when a sliding door has come to rest: it is then part of the body's shape.</summary>
    /// <param name="feet">Of someone on foot, world space, that doors do not close on; null for nobody.</param>
    public void StepInterior(float dt, Vector3? feet)
    {
        if (Interior == null)
        {
            return;
        }

        Interior.HoldGoods(Cargo.VolumeShare);
        // Loose things feel the vehicle's jolts the other way. The leaves' weight is on their hinges.
        var velocity = Body.LinearVelocity;
        var jolt = (_doorVelocity - velocity) / dt;
        _doorVelocity = velocity;
        jolt *= MathF.Min(MostJolt / MathF.Max(jolt.Length(), 1e-3f), 1f);
        Interior.Step(dt, ForwardSpeed, feet is { } at ? ToLocal(at) : null, _doorMeets, Vector3.Transform(jolt, Quaternion.Conjugate(Body.Rotation)));
        PushProps(dt);
        if (Interior.TakeSolidChange())
        {
            RefreshColliders();
        }
    }

    /// <summary>Boxes of the tow bar it is pulled by, in its space: they move with it. Empty without one. Allocates.</summary>
    /// <param name="end">The end the bar is at.</param>
    internal void SetBarColliders(ColliderBox[] boxes, VehicleSide end)
    {
        if (Definition.IsHinged(end))
        {
            SetHingedBar(boxes);
            return;
        }

        _barColliders = boxes;
        RefreshColliders();
    }

    private void RefreshColliders() =>
        PhysicsWorld.SetColliders(Body, [.. MainColliders, .. Interior?.SolidLeaves() ?? [], .. _barColliders], WheelsOn(Definition, _wheelColliders, hinged: false));

    /// <summary>Hinged leaves that stand open push loose props, which no door gives way to.</summary>
    private void PushProps(float dt)
    {
        for (var i = 0; i < _doorProxies.Length; i++)
        {
            var (door, leaf, proxy) = _doorProxies[i];
            var open = Interior!.Open(door, leaf, 1f);
            if (open == 0f)
            {
                proxy.Leave();
                continue;
            }

            if (proxy.InWorld && !Body.IsActive && !Interior.Moving)
            {
                continue;
            }

            var box = DoorShape.Leaf(Definition, Definition.Interior!.Doors[door], leaf, open);
            var position = Body.Position + Vector3.Transform(box.Center, Body.Rotation);
            var rotation = Body.Rotation * box.Rotation;
            if (proxy.InWorld)
            {
                proxy.MoveKinematic(position, rotation, dt);
            }
            else
            {
                proxy.Carry(position, rotation);
                proxy.Return(Vector3.Zero, Vector3.Zero);
            }
        }
    }

    private (int Door, int Leaf, PhysicsBody Proxy)[] DoorProxies(PhysicsWorld world)
    {
        var proxies = new List<(int, int, PhysicsBody)>();
        var doors = Definition.Interior!.Doors;
        for (var i = 0; i < doors.Length; i++)
        {
            for (var leaf = 0; doors[i].Swings && leaf < doors[i].LeafCount; leaf++)
            {
                var proxy = world.CreateWheelProxy([new ColliderBox(Vector3.Zero, DoorShape.Leaf(Definition, doors[i], leaf, 0f).HalfExtents)], Body.Position, Body.Rotation);
                proxy.Leave();
                proxies.Add((i, leaf, proxy));
            }
        }

        return [.. proxies];
    }

    /// <summary>Its doors meet the world and other vehicles.</summary>
    private LeafTest DoorTest(PhysicsWorld world)
    {
        const float Margin = 0.01f;
        var doors = Definition.Interior!.Doors;
        var probes = Array.ConvertAll(doors, door => world.CreateBoxProbe(DoorShape.Leaf(Definition, door, 0, 0f).HalfExtents + new Vector3(Margin)));
        return (int door, int leaf, in ColliderBox box) =>
            world.Overlaps(probes[door], Body.Position + Vector3.Transform(box.Center, Body.Rotation), Body.Rotation * box.Rotation, Body, StrappedTo?.Body);
    }

    /// <summary>One box per wheel at ride height, in vehicle space: what pushes loose props and stops other vehicles.</summary>
    public ReadOnlySpan<ColliderBox> WheelColliders => _wheelColliders;

    /// <summary>One box per axle, differential, spring or arm at ride height, in vehicle space: they too push loose props.</summary>
    public ReadOnlySpan<ColliderBox> UnderbodyColliders => _underbodyColliders;

    public PhysicsBody Body { get; }

    /// <summary>In <see cref="VehicleDefinition.Winches"/> order; empty when none is fitted.</summary>
    public ReadOnlySpan<Winch> Winches => _winches;

    /// <summary>The bar that tows it, or that it tows with; null for none.</summary>
    public TowBar? TowBar { get; internal set; }

    /// <summary>Steering and braking of a vehicle nobody drives, while a cable or a tow bar pulls it. Set by <see cref="WinchSystem"/> every step.</summary>
    public TowAssist Assist { get; internal set; }

    /// <summary>One of its winches is pulling it along: off the pedals, the brakes stay released. Set by <see cref="WinchSystem"/>.</summary>
    internal bool WinchPulling { get; set; }

    /// <summary>A taut cable pulls on it, its own or another's. Set by <see cref="WinchSystem"/>.</summary>
    internal bool CablePulling { get; set; }

    /// <summary>Deceleration all the service brakes would give with grip to spare, m/s².</summary>
    internal float FullBraking { get; private set; }

    /// <summary>One of its winches is reeling in a vehicle free to roll: off the pedals, the driver brakes. Set by <see cref="WinchSystem"/>.</summary>
    internal bool WinchAnchoring { get; set; }

    /// <summary>Driver inputs, read every step. Zero for vehicles nobody drives, and while <see cref="Dropping"/>.</summary>
    public VehicleControls Controls
    {
        get => Dropping ? VehicleControls.None : _controls;
        set => _controls = value;
    }

    public bool HandbrakeEngaged { get; set; } = true;

    /// <summary>
    /// Left by its driver: handbrake on, engine off, no inputs. Once Jolt puts the body to sleep it
    /// costs nothing: no forces, no ground probes, no pose snapshots (see <see cref="AtRest"/>). A
    /// contact still wakes it, and it settles again under its handbrake.
    /// </summary>
    public bool Frozen { get; private set; } = true;

    /// <summary>
    /// Frozen, asleep, and both step poses equal: its pose (interpolated or not) cannot change until
    /// something wakes it.
    /// </summary>
    public bool AtRest => Frozen && (StrappedTo?.AtRest ?? (_restSnapshots == 2 && !Body.IsActive));

    /// <summary>Headlamps (and tail lamps) on. A trailer's are those of the vehicle towing it. Set through <see cref="VehicleFleet.SetHeadlights"/>, which caps how many vehicles are lit.</summary>
    public bool HeadlightsOn { get => TowedBy?.HeadlightsOn ?? field; internal set; }

    /// <summary>When the headlamps were last switched on: a fleet-wide counter, larger is newer.</summary>
    internal long HeadlightsSince { get; set; }

    public bool EngineRunning => _powertrain.Running;

    /// <summary>-1 reverse, 0 neutral, 1..n forward.</summary>
    public int Gear => _powertrain.Gear;

    public float EngineRpm => _powertrain.EngineRpm;

    /// <summary>Engine torque delivered, as a fraction of its peak (0..1).</summary>
    public float EngineLoad => _powertrain.Load;

    /// <summary>A gear change is under way (torque reduced meanwhile).</summary>
    public bool Shifting => _powertrain.ShiftTimer > 0f;

    /// <summary>Four-wheel drive engaged (see <see cref="DrivelineDefinition.FourWheelDrive"/>).</summary>
    public bool FourWheelDrive => _driveline.FourWheelDrive;

    /// <summary>Differential locks engaged (see <see cref="DrivelineDefinition.DiffLocks"/>).</summary>
    public bool DiffLocked => _driveline.DiffLocked;

    /// <summary>Transfer case in low range.</summary>
    public bool LowRange => _driveline.LowRange;

    /// <summary>Range the driver asked for (see <see cref="LowRangePending"/>).</summary>
    public bool LowRangeRequested => _driveline.LowRangeRequested;

    /// <summary>
    /// Low range asked for but not engaged yet: the vehicle eases down, throttle faded out, to
    /// <see cref="LowRangeEngageSpeed"/>, then engages it in its top gear.
    /// </summary>
    public bool LowRangePending => _driveline.LowRangeRequested && !_driveline.LowRange;

    /// <summary>
    /// Fastest speed at which low range engages, m/s: its top gear (reverse when backing up) at
    /// <see cref="DrivelineDefinition.RangeShiftRpm"/> of the rev limiter.
    /// </summary>
    public float LowRangeEngageSpeed
    {
        get
        {
            var p = Definition.Powertrain;
            var gear = _powertrain.Gear == PowertrainState.Reverse ? p.ReverseGear : p.Gears[LowRangeTopGear - 1];
            var rpm = Definition.Driveline.RangeShiftRpm * p.MaxRpm;
            return rpm * (2f * MathF.PI / 60f) / (gear * p.FinalDrive * Definition.Driveline.LowRangeRatio) * _driveRadius;
        }
    }

    /// <summary>Rear steering switched on (see <see cref="DrivelineDefinition.RearSteer"/>).</summary>
    public bool RearSteer => _driveline.RearSteer;

    /// <summary>Rear steering switched on, but too fast for it: the rear axles are held straight.</summary>
    public bool RearSteerSuspended => _driveline.RearSteer && Definition.Driveline.RearSteer is { } rear && MathF.Abs(ForwardSpeed) >= rear.OffSpeed;

    private DrivelineState InitialDriveline => new() { RearSteer = Definition.Driveline.RearSteer != null, FourWheelDrive = Definition.Driveline.FourWheelDriveOn };

    private float TransferRatio => _driveline.LowRange ? Definition.Driveline.LowRangeRatio : 1f;

    private int LowRangeTopGear => Definition.Driveline.LowRangeMaxGear > 0
        ? Math.Min(Definition.Driveline.LowRangeMaxGear, Definition.Powertrain.Gears.Length)
        : Definition.Powertrain.Gears.Length;

    /// <summary>Highest gear allowed: low range's top gear; while easing down for it, no upshift at all.</summary>
    private int TopGear => _driveline.LowRange ? LowRangeTopGear
        : LowRangePending ? Math.Max(_powertrain.Gear, 1)
        : Definition.Powertrain.Gears.Length;

    /// <summary>Load on each wheel when the vehicle stands level: its weight shared evenly, N.</summary>
    public float NominalWheelLoad { get; private set; }

    /// <summary>Static rollover angle, radians: the roll at which the centre of mass passes over the narrowest track.</summary>
    public float RollTipAngle { get; private set; }

    /// <summary>Static tip-over angle, radians: the pitch at which the centre of mass passes over the first or the last axle, the nearer one.</summary>
    public float PitchTipAngle { get; private set; }

    /// <summary>
    /// Attitude against gravity at the last step, radians: <paramref name="pitch"/> positive nose up,
    /// <paramref name="roll"/> positive when the right side is lower.
    /// </summary>
    public void Attitude(out float pitch, out float roll)
    {
        var forward = Vector3.Transform(-Vector3.UnitZ, _rotation);
        var right = Vector3.Transform(Vector3.UnitX, _rotation);
        pitch = MathF.Asin(Math.Clamp(forward.Y, -1f, 1f));
        roll = MathF.Asin(Math.Clamp(-right.Y, -1f, 1f));
    }

    /// <summary>Inflation pressure of every tire, bar: follows <see cref="TirePressureTarget"/> at the rates of its <see cref="TireDefinition"/>.</summary>
    public float TirePressure { get; private set; }

    /// <summary>Pressure the driver asked for, bar, within its <see cref="PressureDefinition"/>.</summary>
    public float TirePressureTarget
    {
        get => _tirePressureTarget;
        set
        {
            var target = Math.Clamp(value, Definition.Tire.Pressure.Min, Definition.Tire.Pressure.Max);
            if (target != _tirePressureTarget)
            {
                _tirePressureTarget = target;
                Body.Wake();
            }
        }
    }

    /// <summary>Signed speed along the vehicle's heading, m/s.</summary>
    public float ForwardSpeed { get; private set; }

    /// <summary>Pedal positions after ramping, 0..1.</summary>
    public float Throttle { get; private set; }

    public float Brake { get; private set; }

    /// <summary>In the order of the definition's axles. On tracks, the road wheels only.</summary>
    public ReadOnlySpan<WheelLayout> Layout => _layout.AsSpan(0, _pose.Length);

    /// <summary>As <see cref="Layout"/>.</summary>
    public ReadOnlySpan<WheelState> Wheels => _wheels.AsSpan(0, _pose.Length);

    /// <summary>The lower body comes within <paramref name="range"/> metres of <paramref name="point"/>: what stands there reaches the vehicle.</summary>
    public bool IsWithin(float range, Vector3 point)
    {
        var at = ToLocal(point);
        var near = IsNear(_colliders[0]) || (_hingedBody != null && IsNear(_colliders[_mainBoxes]));
        for (var i = 0; !near && i < Definition.Chassis.Undercarriage.Length; i++)
        {
            near = IsNear(_colliders[2 + Definition.Chassis.Boxes.Length + i]); // The frame under a cab that turns.
        }

        return near;

        bool IsNear(in ColliderBox body)
        {
            var local = Vector3.Transform(at - body.Center, Quaternion.Conjugate(body.Rotation));
            return Vector3.DistanceSquared(local, Vector3.Clamp(local, -body.HalfExtents, body.HalfExtents)) <= range * range;
        }
    }

    /// <summary>Middle of its lower body, world space.</summary>
    internal Vector3 BodyCenter => Body.Position + Vector3.Transform(_colliders[0].Center, Body.Rotation);

    /// <summary>Its lower body comes within <paramref name="range"/> metres of the other's, about: as if each were as wide all round.</summary>
    internal bool IsWithin(float range, Vehicle other)
    {
        var half = _colliders[0].HalfExtents;
        var along = Vector3.Transform(Vector3.UnitZ, Body.Rotation) * MathF.Max(half.Z - half.X, 0f);
        var reach = range + half.X;
        return other.IsWithin(reach, BodyCenter) || other.IsWithin(reach, BodyCenter + along) || other.IsWithin(reach, BodyCenter - along);
    }

    /// <summary>
    /// Starts or stops the engine at once, without the starter (the driver's way is <see cref="ToggleIgnition"/>);
    /// it does not start without fuel, nor broken.
    /// </summary>
    public void ToggleEngine()
    {
        if (_powertrain.Running)
        {
            StopEngine();
            Body.Wake();
        }
        else if (CanRun && StrappedTo == null)
        {
            StartEngine();
        }
    }

    /// <summary>The driver leaves: handbrake on, engine off, inputs released. Lights stay as they are.</summary>
    public void Freeze()
    {
        if (Frozen)
        {
            return;
        }

        Controls = VehicleControls.None;
        foreach (var winch in _winches)
        {
            winch.Command = WinchCommand.Hold; // The cable stays hooked.
        }

        HandbrakeEngaged = true;
        Cranking = false;
        StopEngine();
        Frozen = true;
        Body.Wake(); // Settles under the handbrake, then Jolt puts it to sleep.
    }

    /// <summary>A driver takes the wheel; the vehicle stays parked until they start it. A two-wheeler comes off its stand.</summary>
    public void Unfreeze()
    {
        Frozen = false;
        _parked = ParkedState.Disturbed;
        if (IsCycle)
        {
            HandbrakeEngaged = false; // Off its stand: a motorcycle starts as it is asked to go.
            RiderFell = false;
            if (_fallen || IsDown(Body.Rotation))
            {
                StandUp();
            }

            Body.Wake();
        }
    }

    /// <summary>Back to the initial state at a pose: frozen, parked, engine and lights off, beacon as its trigger says, tanks full, no goods, no damage, tracks as <see cref="TracksAtFirst"/> says.</summary>
    public void ResetState(Vector3 position, Quaternion rotation)
    {
        Controls = VehicleControls.None;
        HandbrakeEngaged = true;
        Cranking = false;
        StopEngine();
        _powertrain.EngineRpm = 0f;
        _fuel = Definition.Fuel.Capacity;
        _pedals = default;
        Boost = 0f;
        FuelRate = 0f;
        Repair();
        FitTracks(TracksAtFirst);
        ResetCargo();
        Interior?.Reset();
        if (Turret != null)
        {
            Turret.Reset();
            CabLeveling?.Reset();
            SettleTurret();
        }

        if (Tipper != null)
        {
            Tipper.Reset();
            SettleBed();
        }

        Straighten();
        StowRamps();
        HeadlightsOn = false;
        ResetBeacon();
        _driveline = InitialDriveline;
        _rearSteerBlend = 0f;
        _launch = 0f;
        _rangeShiftBlend = 0f;
        _emergencyBlend = 0f;
        ResetCoast();
        _tirePressureTarget = TirePressure = Definition.Tire.Pressure.Road;
        UpdateGrip();
        Frozen = true;
        _steer = 0f;
        _steering = 0f;
        _drift = 0f;
        Array.Clear(_tireForce);
        Throttle = 0f;
        Brake = 0f;
        ForwardSpeed = 0f;
        Teleport(position, rotation);
        _parked = ParkedState.Settling;
    }

    /// <summary>Engages or releases four-wheel drive; does nothing when not fitted.</summary>
    public void ToggleFourWheelDrive()
    {
        if (Definition.Driveline.FourWheelDrive)
        {
            _driveline.FourWheelDrive = !_driveline.FourWheelDrive;
            Body.Wake();
        }
    }

    /// <summary>Engages or releases the differential locks; does nothing when not fitted.</summary>
    public void ToggleDiffLock()
    {
        if (Definition.Driveline.DiffLocks)
        {
            _driveline.DiffLocked = !_driveline.DiffLocked;
            Body.Wake();
        }
    }

    /// <summary>
    /// Asks for the other range. Low range engages once the vehicle is slow enough for its top gear (it
    /// eases down to that speed meanwhile); high range comes back at once. Does nothing when not fitted.
    /// </summary>
    public void ToggleLowRange()
    {
        if (Definition.Driveline.LowRangeRatio > 0f)
        {
            _driveline.LowRangeRequested = !_driveline.LowRangeRequested;
            Body.Wake();
        }
    }

    /// <summary>Switches the rear steering; does nothing when not fitted.</summary>
    public void ToggleRearSteer()
    {
        if (Definition.Driveline.RearSteer != null)
        {
            _driveline.RearSteer = !_driveline.RearSteer;
            Body.Wake();
        }
    }

    public void ToggleHandbrake()
    {
        if (TowedBy is { } tow)
        {
            tow.ToggleHandbrake(); // An attached trailer has no brake of its own: it follows.
            return;
        }

        if (StrappedTo != null)
        {
            return;
        }

        HandbrakeEngaged = !HandbrakeEngaged;
        Body.Wake();
    }

    private void StopEngine()
    {
        _powertrain.Running = false;
        _powertrain.Gear = PowertrainState.Neutral;
        _powertrain.ShiftTimer = 0f; // The engine spins down by itself (Powertrain.Step).
    }

    /// <summary>Puts the vehicle at rest at a pose: suspension at ride height, wheels still.</summary>
    public void Teleport(Vector3 position, Quaternion rotation)
    {
        _parked = ParkedState.Disturbed;
        ForgetFall();
        Body.Reset(position, rotation);
        _wheelProxy.Reset(position, rotation);
        Articulation?.Settle();
        PlaceHinged(position, rotation);
        _wheelProxyMoving = true; // Reset wakes it: the next step settles it.
        LockRoll(false);
        ForgetHits();
        ResetTracks();
        _platformsPlaced = false;
        _hingeSpeed = _pitchRate = 0f;
        _standing[0] = _standing[1] = false;
        _dropLeft = 0f;
        for (var i = 0; i < _wheels.Length; i++)
        {
            _wheels[i] = new WheelState
            {
                Compression = _layout[i].StaticCompression,
                PreviousCompression = _layout[i].StaticCompression,
                SpringCompression = _layout[i].StaticCompression,
                PreviousSpringCompression = _layout[i].StaticCompression,
                HubCompression = _layout[i].StaticCompression,
                Load = _layout[i].StaticLoad,
                TireDeflection = StaticDeflection(i),
            };
        }

        _position = _previousPosition = position;
        _rotation = _previousRotation = rotation;
        _restSnapshots = 0;
        if (Definition.Trailer != null)
        {
            _legFeet[0] = _legFeet[1] = TowedBy == null ? 0f : Definition.Trailer.Legs.RaisedHeight; // Down to level ground.
        }

        Snapshot();
        _pose.CopyTo(_previousPose, 0);
        _previousSteeringPose = _steeringPose;
        _previousCrankPose = _crankPose;
        SnapshotTracks();
    }

    /// <summary>Records the pose reached by the last physics step, and the damage it did. Call once per step, after it.</summary>
    public void EndStep()
    {
        if (StrappedTo != null)
        {
            return; // Its carrier moves it.
        }

        MeasureDamage();

        // Asleep: the pose cannot change. Two snapshots make both step poses equal, then nothing to do.
        if (Body.IsActive)
        {
            _restSnapshots = 0;
        }
        else if (_restSnapshots == 2)
        {
            return;
        }
        else
        {
            _restSnapshots++;
        }

        WatchParked();

        MeasureArticulation();
        _previousPosition = _position;
        _previousRotation = _rotation;
        _pose.CopyTo(_previousPose, 0);
        _previousSteeringPose = _steeringPose;
        _previousCrankPose = _crankPose;
        _position = Body.Position;
        _rotation = Body.Rotation;
        Snapshot();
        for (var i = 0; i < _loads.Count; i++)
        {
            _loads[i].FollowCarrier();
        }
    }

    /// <summary>Body pose between the last two steps (see <see cref="Interpolate"/>).</summary>
    public void InterpolateBody(float alpha, out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.Lerp(_previousPosition, _position, alpha);
        rotation = Quaternion.Slerp(_previousRotation, _rotation, alpha);
    }

    /// <summary>Steering between the last two steps as a share of the front wheels' lock, -1 (left) to 1: where the steering wheel is.</summary>
    public float InterpolateSteering(float alpha) => float.Lerp(_previousSteeringPose, _steeringPose, alpha);

    /// <summary>World position of a point of the body between the last two steps.</summary>
    public Vector3 InterpolatePoint(Vector3 local, float alpha)
    {
        InterpolateBody(alpha, out var position, out var rotation);
        return position + Vector3.Transform(local, rotation);
    }

    /// <summary>
    /// Pose between the last two steps: <paramref name="alpha"/> 0 is the previous step, 1 the last.
    /// <paramref name="wheels"/> must hold <see cref="VehicleDefinition.WheelCount"/> entries.
    /// </summary>
    public void Interpolate(float alpha, out Vector3 position, out Quaternion rotation, Span<WheelPose> wheels)
    {
        InterpolateBody(alpha, out position, out rotation);
        for (var i = 0; i < _pose.Length; i++)
        {
            ref readonly var a = ref _previousPose[i];
            ref readonly var b = ref _pose[i];
            wheels[i] = new WheelPose
            {
                Center = Vector3.Lerp(a.Center, b.Center, alpha),
                Steer = float.Lerp(a.Steer, b.Steer, alpha),
                Spin = float.Lerp(a.Spin, b.Spin, alpha),
                Camber = float.Lerp(a.Camber, b.Camber, alpha),
                SpringCompression = float.Lerp(a.SpringCompression, b.SpringCompression, alpha),
                Load = float.Lerp(a.Load, b.Load, alpha),
                InContact = b.InContact,
            };
        }
    }

    private void Snapshot()
    {
        _steeringPose = _steering;
        SnapshotCranks();
        SnapshotTracks();
        for (var i = 0; i < _pose.Length; i++)
        {
            ref var w = ref _wheels[i];
            if (MathF.Abs(w.SpinAngle) > SpinWrap)
            {
                var wrap = MathF.CopySign(SpinWrap, w.SpinAngle);
                w.SpinAngle -= wrap;
                _previousPose[i].Spin -= wrap;
            }

            _pose[i] = new WheelPose
            {
                Center = WheelCenter(i, w.Compression) - new Vector3(0f, IsTracked ? _axles[i / 2].Wheel.Radius - Definition.Axles[i / 2].Wheel.Radius - Definition.Tracks!.BeltThickness : 0f, 0f),
                Steer = w.Steer,
                Spin = w.SpinAngle,
                Camber = w.Camber,
                SpringCompression = w.SpringCompression,
                Load = w.Load,
                InContact = w.InContact,
            };
            TurnPose(i, ref _pose[i]);
        }
    }

    /// <summary>Wheel centre in vehicle space at a given compression.</summary>
    /// <summary>One box per wheel at ride height, in body space, for the wheel stand-ins.</summary>
    private ColliderBox[] WheelBoxes()
    {
        if (Definition.Tracks is { } tracks)
        {
            return BeltBoxes(Definition, tracks);
        }

        var halves = IsCycle ? 2 : 1; // Both of a bicycle's wheel are in the same place.
        var boxes = new ColliderBox[_layout.Length / halves];
        for (var b = 0; b < boxes.Length; b++)
        {
            var i = b * halves;
            var wheel = Definition.Axles[_layout[i].Axle].Wheel;
            boxes[b] = new ColliderBox(WheelCenter(i, _layout[i].StaticCompression), new Vector3(wheel.Width * 0.5f, wheel.Radius, wheel.Radius)) { CarriesWheels = Definition.Trailer?.Deck != null };
        }

        return boxes;
    }

    private void UpdateGrip()
    {
        for (var kind = 0; kind < _grip.Length; kind++)
        {
            _grip[kind] = TireGrip.At(Definition.Tire, TirePressure, IsTracked ? SurfaceKind.Hard : (SurfaceKind)kind); // Belts grip all grounds alike, for now.
        }

        UpdateTrackGrip();
    }

    /// <summary>Tire deflection under the static load at the current pressure, short of the rim.</summary>
    private float StaticDeflection(int wheel)
    {
        ref readonly var l = ref _layout[wheel];
        var rate = Simulation.TirePressure.Stiffness(Definition.Tire, l.TireRate, TirePressure);
        return MathF.Min(l.StaticLoad / rate, l.RimDeflection);
    }

    private Vector3 WheelCenter(int wheel, float compression)
    {
        ref readonly var l = ref _layout[wheel];
        var travel = _axles[l.Axle].Suspension.Travel;
        return l.Mount - new Vector3(0f, travel - compression - SwingOf(wheel), 0f);
    }

    private static WheelLayout[] BuildLayout(VehicleDefinition d, AxleDefinition[] axles, float gravity)
    {
        var layout = new WheelLayout[axles.Length * 2];
        StaticShares(d, d.Chassis.CenterOfMassForward, out var share, out var slope);
        for (var a = 0; a < axles.Length; a++)
        {
            var axle = axles[a];
            var s = axle.Suspension;
            var axleShare = a < d.Axles.Length ? MathF.Max(share + (slope * SupportForward(d, a)), 0f) : 0f;
            var wheelLoad = d.RunningMass * gravity * axleShare * 0.5f;
            var staticCompression = MathF.Min(Suspension.StaticFlex(s, wheelLoad), 0.85f * s.Travel);
            var wheel = axle.Wheel;
            var rimDeflection = d.Tire.RimContact * (wheel.Radius - wheel.RimFlangeRadius);
            var tireRate = MathF.Max(wheelLoad, axle.RatedLoad * gravity * 0.5f) / MathF.Max(d.Tire.RatedDeflection, 1e-3f);
            var tireDeflection = MathF.Min(wheelLoad / tireRate, rimDeflection); // The ride height is the definition's at road pressure.
            var extraDroop = s.Kind == SuspensionKind.FixedAxle ? 0f : s.Kind == SuspensionKind.OscillatingAxle ? s.SwingTravel(axle.Track) * 0.5f : s.Kind == SuspensionKind.WheelBogie ? s.SwingTravel(d.BogieSpan(a)) * 0.5f : s.IsBeam ? 0.6f * s.Travel : s.Kind == SuspensionKind.TrackBogie ? Suspension.BogieDroopStop * s.Travel : 0f;
            for (var side = 0; side < 2; side++)
            {
                var sign = side == 0 ? -1f : 1f;
                layout[(a * 2) + side] = new WheelLayout
                {
                    Mount = new Vector3(sign * axle.Track * 0.5f, wheel.Radius + Raised(d, a, axle.Forward) - tireDeflection + s.Travel - staticCompression, -axle.Forward),
                    Side = sign,
                    Axle = a,
                    Reach = s.Travel + extraDroop + axle.Wheel.Radius,
                    MinCompression = -extraDroop,
                    StaticCompression = staticCompression,
                    StaticLoad = wheelLoad,
                    TireRate = tireRate,
                    RimDeflection = rimDeflection,
                };
            }
        }

        return layout;
    }

    /// <summary>
    /// Share of the weight on each axle of the level vehicle: <paramref name="share"/> + <paramref name="slope"/>
    /// × <see cref="SupportForward"/>. In balance about a centre of mass
    /// <paramref name="centerForward"/> ahead of the origin; with two axles, the lever rule.
    /// With more, the most even split that balances: the springs are set for it.
    /// </summary>
    private static void StaticShares(VehicleDefinition d, float centerForward, out float share, out float slope)
    {
        var count = d.Axles.Length;
        if (d.Trailer is { } trailer)
        {
            share = AxlesShare(d, trailer, centerForward) / count; // The coupler holds the rest.
            slope = 0f;
            return;
        }

        var mean = 0f;
        for (var a = 0; a < count; a++)
        {
            mean += SupportForward(d, a) / count;
        }

        var spread = 0f;
        for (var a = 0; a < count; a++)
        {
            var offset = SupportForward(d, a) - mean;
            spread += offset * offset;
        }

        slope = (centerForward - mean) / spread;
        share = (1f / count) - (slope * mean);
    }

    /// <summary>Where an axle holds the body up, distance ahead of the origin: the pivot for the axles of a bogie, which share their load.</summary>
    private static float SupportForward(VehicleDefinition d, int axle) => d.SupportForward(axle);

    /// <summary>What hangs under a trailer's body or sticks out ahead of it: its rails as one box, the two beams of its drawbar, and their hangers if any.</summary>
    private static ColliderBox[] TrailerFrame(VehicleDefinition d, TrailerDefinition trailer)
    {
        const float ClearOfHitch = 0.25f; // Short of the coupler: the hitch has to get there.
        var c = d.Chassis;
        var front = trailer.FrameFront(c);
        var rear = c.BodyForward - (c.Length * 0.5f) + ChassisDefinition.FrameInset;
        var half = (d.FrameTop - d.FrameBottom) * 0.5f;
        var rails = new ColliderBox(new Vector3(0f, d.FrameTop - half, -(front + rear) * 0.5f), new Vector3(UnderbodyPart.FrameHalfWidth, half, (front - rear) * 0.5f));
        if (!trailer.Coupling.HasDrawbar())
        {
            return [rails];
        }

        ColliderBox[] hangers = trailer.DrawbarRoot is { } root ? [DrawbarHanger(d, root, -1f), DrawbarHanger(d, root, 1f)] : [];
        return [rails, DrawbarBeam(d, trailer.Coupler, -1f, ClearOfHitch), DrawbarBeam(d, trailer.Coupler, 1f, ClearOfHitch), .. hangers];
    }

    private const float DrawbarRailMiddle = 0.445f; // From the centreline to the middle of a rail.

    /// <summary>What holds the rear end of a low drawbar's beam under its rail.</summary>
    /// <param name="side">-1 left, 1 right.</param>
    public static ColliderBox DrawbarHanger(VehicleDefinition d, DrawbarRootDefinition root, float side) =>
        new(new Vector3(side * DrawbarRailMiddle, (d.FrameBottom + root.Height) * 0.5f, -root.Forward), new Vector3(0.036f, (d.FrameBottom - root.Height) * 0.5f, 0.12f));

    /// <summary>One of the two beams from the front of a trailer's rails, or its <see cref="TrailerDefinition.DrawbarRoot"/>, to its coupler, lying along its box's Z axis.</summary>
    /// <param name="coupler">In vehicle space: the drawbar goes up and down with it.</param>
    /// <param name="side">-1 left, 1 right.</param>
    /// <param name="shorter">m cut from the coupler's end.</param>
    public static ColliderBox DrawbarBeam(VehicleDefinition d, Vector3 coupler, float side, float shorter = 0f)
    {
        const float HalfWidth = 0.036f;
        const float TipBack = 0.1f; // Behind the coupler.
        var half = MathF.Min((d.FrameTop - d.FrameBottom) * 0.5f, 0.06f);
        var trailer = d.Trailer!;
        var from = trailer.DrawbarRoot is { } root
            ? new Vector3(side * DrawbarRailMiddle, root.Height, -root.Forward)
            : new Vector3(side * DrawbarRailMiddle, d.FrameTop - half, -trailer.FrameFront(d.Chassis));
        var to = coupler + new Vector3(side * half * 0.5f, 0f, TipBack);
        var along = Vector3.Normalize(to - from);
        to -= along * MathF.Max(shorter - TipBack, 0f);
        return new ColliderBox((from + to) * 0.5f, new Vector3(HalfWidth, half, Vector3.Distance(from, to) * 0.5f))
        {
            Rotation = Quaternion.CreateFromYawPitchRoll(MathF.Atan2(along.X, along.Z), -MathF.Asin(along.Y), 0f),
        };
    }

    private const float RimWeighted = 1.45f; // Two runways and wheels beside them, nothing between: as hard to roll as a full box that much wider.

    private static DynamicBodyDesc BodyDesc(VehicleDefinition d, ColliderBox[] wheels)
    {
        if (d.Cycle is { } cycle)
        {
            return CycleBodyDesc(d, cycle, wheels);
        }

        var c = d.Chassis;
        var bottom = c.CollisionBottom;
        var body = -c.BodyForward; // Vehicle space: forward is -Z.
        ColliderBox[] boxes =
        [
            new(new Vector3(0f, (bottom + c.BeltHeight) * 0.5f, -c.LowerForward), new Vector3(c.Width * 0.5f, (c.BeltHeight - bottom) * 0.5f, c.LowerLength * 0.5f)) { CarriesWheels = d.Trailer?.Deck != null },
            .. c.Neck?.Boxes(c, d.Trailer?.Deck != null) ?? [],
            .. d.Trailer != null ? (ColliderBox[])[] :
                [new(new Vector3(c.CabOffset, (c.BeltHeight + c.Height) * 0.5f, body - c.CabForward), new Vector3((c.Width * 0.5f) - c.CabInset, (c.Height - c.BeltHeight) * 0.5f, c.CabLength * 0.5f))],
            .. d.Hull is { } hull ? (ColliderBox[])[new(new Vector3(0f, (hull.Bottom + hull.Top) * 0.5f, -hull.Forward), new Vector3(hull.Width, hull.Top - hull.Bottom, hull.Length) * 0.5f)] : [],
            .. Array.ConvertAll(c.Boxes, b => new ColliderBox(new Vector3(b.Offset, (b.Bottom + b.Top) * 0.5f, -b.Forward), new Vector3(b.Width * 0.5f, (b.Top - b.Bottom) * 0.5f, b.Length * 0.5f))),
        ];
        for (var a = 0; a < d.Axles.Length; a++)
        {
            // Between independent wheels the differential hangs from the frame: part of the body.
            var axle = d.Axles[a];
            if (!axle.Suspension.IsBeam && axle.Suspension.Kind != SuspensionKind.WheelBogie && d.HasDifferential(a))
            {
                boxes = [.. boxes, new(new Vector3(0f, axle.Wheel.Radius + UnderbodyPart.FrameDifferentialLift, -axle.Forward), new Vector3(UnderbodyPart.FrameDifferentialRadius))];
            }

            if (axle.Suspension.Spring == SpringKind.RubberTorsion)
            {
                boxes = [.. boxes, new(new Vector3(0f, axle.Wheel.Radius + UnderbodyPart.TorsionLift, -axle.Forward - UnderbodyPart.TorsionArm), new Vector3(UnderbodyPart.TorsionTubeHalfLength(axle), UnderbodyPart.TorsionTube, UnderbodyPart.TorsionTube))];
            }
        }

        boxes = [.. boxes, .. Array.ConvertAll(c.Undercarriage, BoxOf), .. BogieBoxes(d, hinged: false)];
        if (c.BareFrame > 0f)
        {
            var rear = body + ((c.Length - c.BareFrame) * 0.5f);
            boxes = [.. boxes, new(new Vector3(0f, (bottom + d.FrameTop) * 0.5f, rear), new Vector3(UnderbodyPart.FrameHalfWidth, (d.FrameTop - bottom) * 0.5f, c.BareFrame * 0.5f))];
        }

        if (d.Trailer is { } trailer && c.LadderFrame)
        {
            boxes = [.. boxes, .. TrailerFrame(d, trailer)];
        }

        foreach (var tank in d.Fuel.Tanks)
        {
            // Hanging below the body, or beside a bare frame: hits rocks and ledges like it.
            if (d.IsHingedAt(tank.Forward) || c.Undercarriage.Length > 0)
            {
                continue; // Within the boxes of its frame.
            }

            if (tank.Position.Y - tank.HalfExtents.Y < bottom - 0.01f || (c.BareFrame > 0f && tank.Forward - tank.HalfExtents.Z < c.LowerForward - (c.LowerLength * 0.5f)))
            {
                boxes = [.. boxes, new(tank.Position, tank.HalfExtents)];
            }
        }

        return new DynamicBodyDesc(
            Boxes: boxes,
            WheelBoxes: wheels,
            CenterOfMass: c.CenterOfMass,
            Mass: d.RunningMass,
            InertiaBoxSize: new Vector3(d.Trailer?.Deck is { OpenHalfWidth: > 0f } ? d.OverallWidth * RimWeighted : d.Tracks != null ? d.OverallWidth : c.Width, c.OverallHeight * 0.75f, c.Length),
            Friction: 0.6f);
    }
}
