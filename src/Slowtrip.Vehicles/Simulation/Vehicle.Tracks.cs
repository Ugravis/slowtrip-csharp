using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// Vehicles on tracks. No link is simulated: each belt is one speed, shared by the road wheels it runs under, which meet the ground and
/// carry the vehicle as wheels do (<see cref="ProbeTire"/>, <see cref="SolveAxle"/>). The wheels at the two ends of the belts, clear of level
/// ground, take part too: they climb what stands ahead. Turning drags the belts sideways, contact by contact, so what resists it
/// comes from the length on the ground and the load on each wheel.
/// </summary>
public sealed partial class Vehicle
{
    private const float FrictionShare = 5f; // A fifth of the pedal puts all of the belts' friction on the engine.
    private const float SteerDead = 0.02f; // Of the steering: less is straight ahead.
    private const float PivotBelow = 1.5f; // m/s. Slower, off the pedals, steering turns the vehicle on the spot.
    private const float PivotThrottle = 0.6f;
    private const float FreeGrip = 0.3f; // Sideways, towed with its belts free.
    private const float ClutchShare = 0.4f; // Of the steering: the clutch has let the inner belt go there, then its brake comes in.
    private const float TurnWayRate = 4f; // 1/s, for the steering to change sides when it backs up.
    private const float LockedMass = 1e7f; // kg: what a belt held by the gearbox seems to weigh.
    private const float ContactRadius = 1.5f; // Of the belt under a road wheel, over the distance to the next: so flat that an edge slides from one to the next.
    private const float LongestSpan = 0.5f; // m of belt between two contacts, at its ends.
    private const float EndTravel = 0.05f; // m the wheels at the ends give...
    private const float EndSag = 0.02f; // ...and how much of it under the load of a road wheel...
    private const float EndDamping = 0.35f; // ...of critical damping.
    private const float SwingGain = 0.3f; // Share of what would balance the track frames, taken at each step...
    private const float SwingRate = 1f; // ...rad/s at most.
    private const float NoseBack = 0.5f; // Of the radius: an end wheel is swept from that far inside the vehicle...
    private const float NoseMargin = 0.01f; // ...to this far ahead of it, m, past what it covers in a step.
    private const float NoseRecovery = 0.3f; // m/s at which one found too deep is pushed out, at most.
    private const float FaceFriction = 0.3f; // Of a belt against an upright face: cleats find little to bite there, else it would climb any post.
    private const float ClimbSlip = 0.3f; // m/s of the belt against a face from which it grips it whole.
    private const float TrackLoop = 512f; // Links after which the way of a belt starts again.

    private readonly AxleDefinition[] _axles; // Those of the definition, then the ends of the belts.
    private readonly float[] _belts = new float[2]; // Speed of each belt, left then right, m/s.
    private readonly float[] _beltLoads = new float[2]; // N on each, this step.
    private readonly float[] _beltBrakes = new float[2]; // N, this step.
    private readonly float[] _beltWays = new float[2]; // m run by each, for display.
    private readonly float[] _beltPoses = new float[4]; // At the last step, then the one before.
    private readonly Nose[] _noses = new Nose[4]; // Front left and right, then rear.
    private float _brakeForce; // Of one belt's brake at full pedal, N...
    private int _frontEnd; // Of _axles: the wheel at the front of the belts. The one at the rear is the last.
    private float _parkForce; // ...and of its parking brake.
    private float _stroke; // Of the hydrostatic pump, -1..1, on wheels too.
    private bool _backing; // It backs up, or did before it stopped.
    private float _turnWay = 1f; // -1: backing up, the steering turns the other way, as a car's.
    private float _frameSwing; // Track frames, rad: the left one nose up, the right one nose down.
    private float _frameSwingPose;
    private float _previousFrameSwingPose;
    private bool _pivoting; // Turning on the spot, the engine out of gear.

    public bool IsTracked => Definition.Tracks != null;

    /// <summary>Speed of a belt over its wheels, m/s, positive forwards.</summary>
    /// <param name="side">0 left, 1 right.</param>
    public float BeltSpeed(int side) => _belts[side];

    /// <summary>How far a belt has run between the last two steps, m; starts again every so many links.</summary>
    public float InterpolateBelt(int side, float alpha) => float.Lerp(_beltPoses[2 + side], _beltPoses[side], alpha);

    /// <summary>Pitch of the left track frame between the last two steps, rad, positive nose up; the right one's is the opposite.</summary>
    public float InterpolateFrames(float alpha) => float.Lerp(_previousFrameSwingPose, _frameSwingPose, alpha);

    /// <summary>
    /// What rolls: the axles of the definition. On tracks, their contact is that of the belt: as wide, and far flatter than the wheel, since the
    /// belt is tight from one to the next. Then the ends of the belts, front and rear.
    /// </summary>
    private static AxleDefinition[] RollingAxles(VehicleDefinition d)
    {
        if (d.Tracks is not { } tracks)
        {
            return d.Axles;
        }

        var rolling = new List<AxleDefinition>();
        for (var a = 0; a < d.Axles.Length; a++)
        {
            var axle = d.Axles[a];
            var spacing = float.MaxValue;
            spacing = a > 0 ? MathF.Min(spacing, d.Axles[a - 1].Forward - axle.Forward) : spacing;
            spacing = a < d.Axles.Length - 1 ? MathF.Min(spacing, axle.Forward - d.Axles[a + 1].Forward) : spacing;
            rolling.Add(axle with { Wheel = Contact(MathF.Max(axle.Wheel.Radius + tracks.BeltThickness, spacing * ContactRadius)) });
        }

        var share = d.Mass / d.WheelCount;
        var stiffness = share * Gravity / EndSag;
        var suspension = new SuspensionDefinition
        {
            Kind = SuspensionKind.Rigid,
            Spring = SpringKind.Coil,
            Stiffness = stiffness,
            Damping = 2f * EndDamping * MathF.Sqrt(stiffness * share),
            Travel = EndTravel,
        };
        AddEnd(tracks.Front, d.Axles[0]);
        AddEnd(tracks.Rear, d.Axles[^1]);
        return rolling.ToArray();

        // The wheel at the end, and the belt on its way down to the first road wheel: enough places on it for a step to go from one to the next.
        void AddEnd(TrackWheelDefinition end, AxleDefinition road)
        {
            var spans = (int)MathF.Ceiling(MathF.Abs(end.Forward - road.Forward) / LongestSpan);
            for (var i = 1; i <= spans; i++)
            {
                var share = i / (float)spans;
                rolling.Add(End(float.Lerp(road.Forward, end.Forward, share), float.Lerp(road.Wheel.Radius, end.Radius, share)));
            }
        }

        WheelDefinition Contact(float radius) => new() { Radius = radius, Width = tracks.BeltWidth, RimRadius = radius - tracks.BeltThickness };

        AxleDefinition End(float forward, float radius) => new()
        {
            Forward = forward,
            Track = d.Axles[0].Track,
            Suspension = suspension,
            Wheel = Contact(radius + tracks.BeltThickness),
            RatedLoad = 2f * share,
            BrakeTorque = 0f,
        };
    }

    /// <summary>How far above the ground an axle's contact is on level ground: only the ends of the belts are.</summary>
    private static float Raised(VehicleDefinition d, int axle, float forward)
    {
        if (axle < d.Axles.Length)
        {
            return 0f;
        }

        var (end, road) = forward > 0f ? (d.Tracks!.Front, d.Axles[0].Forward) : (d.Tracks!.Rear, d.Axles[^1].Forward);
        return (end.Height - end.Radius - d.Tracks.BeltThickness) * (forward - road) / (end.Forward - road);
    }

    private void SetUpTracks()
    {
        _frontEnd = Array.FindLastIndex(_axles, a => a.Forward > 0f);
        foreach (var axle in Definition.Axles)
        {
            _brakeForce += axle.BrakeTorque / axle.Wheel.Radius;
            _parkForce += axle.HandbrakeTorque / axle.Wheel.Radius;
        }
    }

    /// <summary>
    /// Two boxes per belt, for loose props and other vehicles: what lies on the ground, as high as the road wheels, and the whole length above.
    /// </summary>
    /// <summary>What people on foot run into: the body, and the belts up to their top.</summary>
    private ColliderBox[] BodyAndBelts()
    {
        var t = Definition.Tracks!;
        ColliderBox[] boxes = [.. _colliders, .. _wheelColliders];
        if (t.Top is not { } top)
        {
            return boxes;
        }

        var (low, high) = (_wheelColliders[^1].Center.Y + _wheelColliders[^1].HalfExtents.Y, t.Highest);
        var half = new Vector3(t.BeltWidth, high - low, 2f * (top.Radius + t.BeltThickness)) * 0.5f;
        var at = new Vector3(Definition.Axles[0].Track * 0.5f, low + half.Y, -top.Forward);
        return [.. boxes, new ColliderBox(at with { X = -at.X }, half), new ColliderBox(at, half)];
    }

    private static ColliderBox[] BeltBoxes(VehicleDefinition d, TracksDefinition t)
    {
        var x = d.Axles[0].Track * 0.5f;
        var low = MathF.Min(t.Front.Height, t.Rear.Height);
        var front = t.Front.Forward + t.Front.Radius + t.BeltThickness;
        var rear = t.Rear.Forward - t.Rear.Radius - t.BeltThickness;
        var top = t.Top == null ? t.Highest : MathF.Max(t.Front.Height + t.Front.Radius, t.Rear.Height + t.Rear.Radius);
        return [Box(-x, 0f, low, d.Axles[0].Forward, d.Axles[^1].Forward), Box(x, 0f, low, d.Axles[0].Forward, d.Axles[^1].Forward), Box(-x, low, top, front, rear), Box(x, low, top, front, rear)];

        ColliderBox Box(float at, float bottom, float height, float ahead, float behind) =>
            new(new Vector3(at, (bottom + height) * 0.5f, -(ahead + behind) * 0.5f), new Vector3(t.BeltWidth, height - bottom, ahead - behind) * 0.5f);
    }

    /// <summary>How much higher the frame of wheel <paramref name="i"/> holds it.</summary>
    private float SwingOf(int i) => Definition.Tracks?.Frames is { } frames ? -_layout[i].Side * _frameSwing * (-_layout[i].Mount.Z - frames.PivotForward) : 0f;

    /// <summary>The frames weigh nothing: they pitch, one against the other, to where the ground pushes them no more.</summary>
    private bool SwingFrames(float dt)
    {
        if (Definition.Tracks?.Frames is not { } frames)
        {
            return false;
        }

        var moment = 0f;
        var stiffness = 0f;
        for (var i = 0; i < _wheels.Length; i++)
        {
            ref readonly var l = ref _layout[i];
            if (_wheels[i].InContact)
            {
                var arm = -l.Side * (-l.Mount.Z - frames.PivotForward);
                var s = _suspensions[l.Axle];
                var spring = s.Stiffness + (s.Damping / dt); // What pushes back within a step: the dampers first.
                var tread = l.TireRate * (1f + (Definition.Tire.DampingTime / dt));
                moment += arm * _wheels[i].Load;
                stiffness += arm * arm * spring * tread / (spring + tread);
            }
        }

        if (stiffness <= 0f)
        {
            return false;
        }

        var most = frames.MaxAngle * (MathF.PI / 180f);
        var turn = Math.Clamp(SwingGain * moment / stiffness, -SwingRate * dt, SwingRate * dt);
        var before = _frameSwing;
        _frameSwing = Math.Clamp(_frameSwing + turn, -most, most);
        return MathF.Abs(_frameSwing - before) > 1e-3f * dt;
    }

    /// <summary>Pedals: off them, steering a tracked vehicle that stands still turns it, engine at work and brakes off.</summary>
    private void AskPivot(float drive, ref float throttle, ref float brake)
    {
        _pivoting = false;
        if (drive != 0f || MathF.Abs(_steer) < SteerDead || !EngineRunning || HandbrakeEngaged || WinchPulling || Assist.Active || MathF.Abs(ForwardSpeed) > PivotBelow)
        {
            return;
        }

        ResetCoast();
        brake = 0f;
        switch (Definition.Tracks!.Steering)
        {
            case TrackSteering.Differential:
                _pivoting = true;
                _powertrain.Gear = PowertrainState.Neutral;
                throttle = PivotThrottle * MathF.Abs(_steer);
                break;
            case TrackSteering.ClutchBrake:
                _powertrain.Gear = _backing ? PowertrainState.Reverse : Math.Max(_powertrain.Gear, 1); // The same way round as before.
                throttle = PivotThrottle * MathF.Abs(_steer) * TurnLeft();
                break;
            default:
                _pivoting = true; // The motors turn one against the other: no stroke in common.
                break;
        }
    }

    /// <summary>1 while it turns slower than <see cref="TracksDefinition.PivotRate"/>, down to 0 as it gets there.</summary>
    private float TurnLeft()
    {
        var most = Definition.Tracks!.PivotRate * (MathF.PI / 180f);
        var rate = MathF.Abs(Vector3.Dot(Body.AngularVelocity, Vector3.Transform(Vector3.UnitY, Body.Rotation)));
        return Math.Clamp(3f * (1f - (rate / most)), 0f, 1f);
    }

    /// <summary>How much faster the left belt is asked to run, m/s: as tight as its speed allows, short of sliding or tipping over.</summary>
    private float BeltDifference(float dt)
    {
        // Backing up, the other way, as a car's. Stopped, it stays as it last went, until it goes forward or the engine stops.
        if (!EngineRunning)
        {
            _backing = false;
        }
        else if (Controls.Drive != 0f)
        {
            _backing = ForwardSpeed < -0.1f || (_backing && Controls.Drive < 0f);
        }
        else if (MathF.Abs(_steer) < SteerDead && MathF.Abs(ForwardSpeed) > 0.3f)
        {
            _backing = ForwardSpeed < 0f;
        }

        _turnWay = Approach(_turnWay, _backing ? -1f : 1f, TurnWayRate * dt);
        if (MathF.Abs(_steer) < SteerDead || !EngineRunning || HandbrakeEngaged)
        {
            return 0f;
        }

        var t = Definition.Tracks!;
        var lateral = MathF.Min(Definition.Tire.Friction * t.TurnGrip, Definition.Handling.SteerTipShare * _tipThreshold) * Gravity;
        var rate = MathF.Min(t.PivotRate * (MathF.PI / 180f), lateral / MathF.Max(MathF.Abs(ForwardSpeed), 0.1f));
        return _steer * _turnWay * rate * Definition.Axles[0].Track;
    }

    /// <summary>Engine, transmission, steering and brakes, then the speed of the belts and what they push the ground with.</summary>
    private void DriveTracks(Vector3 forward, Vector3 right, int contacts, float dt)
    {
        var t = Definition.Tracks!;
        var d = Definition.Powertrain;
        var difference = BeltDifference(dt);
        var demand = t.Steering == TrackSteering.CounterRotation ? HydrostaticDemand(d, difference, dt) : MechanicalDemand(t, d, difference, dt);

        var pedal = (MathF.Max(Brake, _emergencyBlend * EmergencyBrake) * _brakeForce) + (HandbrakeEngaged ? _parkForce : 0f);
        var inner = _steer > 0f ? 1 : 0;
        var turning = t.Steering == TrackSteering.ClutchBrake ? Math.Clamp((MathF.Abs(_steer) - ClutchShare) / (1f - ClutchShare), 0f, 1f) * TurnLeft() : 0f;
        _beltBrakes[inner] = pedal + (turning * _brakeForce);
        _beltBrakes[1 - inner] = pedal;
        _beltLoads[0] = _beltLoads[1] = 0f;
        for (var i = 0; i < _wheels.Length; i++)
        {
            _beltLoads[i & 1] += _wheels[i].InContact ? MathF.Max(_wheels[i].Load, 0f) : 0f;
        }

        for (var i = 0; i < _wheels.Length; i++)
        {
            PrepareTire(i, forward, right, contacts, dt);
        }

        TrackDrive.Solve(_spins, t.Steering, demand, dt, out _belts[0], out _belts[1], out var left, out var rightForce);
        for (var i = 0; i < _wheels.Length; i++)
        {
            _spinOmega[i] = _belts[i & 1];
            _spinTorque[i] = ((i & 1) == 0 ? left : rightForce) * 2f / _wheels.Length;
        }

        var power = MathF.Max(left * _belts[0], 0f) + MathF.Max(rightForce * _belts[1], 0f);
        if (d.Hydrostatic != null)
        {
            HydrostaticDrive.Measure(ref _powertrain, d, power, WorkLoad);
        }
        else if (_pivoting)
        {
            HydrostaticDrive.Measure(ref _powertrain, d, power); // The steering takes its power from the engine too.
        }
        else if (t.Steering == TrackSteering.Differential && EngineRunning)
        {
            var steered = MathF.Max((left - rightForce) * 0.5f * (_belts[0] - _belts[1]), 0f); // On top of what drives it.
            _powertrain.Load = MathF.Min(_powertrain.Load + HydrostaticDrive.LoadOf(_powertrain, d, steered), 1f);
        }

        var work = MathF.Min(FrictionShare * MathF.Max(Throttle, MathF.Abs(_steer)), 1f); // Off the pedals, their inertia turns them.
        if (EngineRunning && work > 0f)
        {
            var speed = (MathF.Abs(_belts[0]) + MathF.Abs(_belts[1])) * 0.5f;
            _powertrain.Load = MathF.Min(_powertrain.Load + HydrostaticDrive.LoadOf(_powertrain, d, work * t.Friction * Mass * Gravity * speed), 1f);
        }

        for (var side = 0; side < 2; side++)
        {
            var loop = TrackLoop * t.LinkPitch;
            _beltWays[side] += _belts[side] * dt;
            if (MathF.Abs(_beltWays[side]) > loop)
            {
                var back = MathF.CopySign(loop, _beltWays[side]);
                _beltWays[side] -= back;
                _beltPoses[side] -= back; // The next previous one.
            }
        }
    }

    private TrackDemand MechanicalDemand(TracksDefinition t, PowertrainDefinition d, float difference, float dt)
    {
        var mean = (_belts[0] + _belts[1]) * 0.5f;
        var grip = Mass * Gravity;
        var driven = t.Steering == TrackSteering.ClutchBrake && MathF.Abs(_steer) > ClutchShare ? _belts[_steer > 0f ? 0 : 1] : mean; // The belt the engine still turns.
        var torque = Powertrain.Step(ref _powertrain, d, Throttle, driven / _driveRadius, ForwardSpeed / _driveRadius, TotalMass * _driveRadius * _driveRadius, TransferRatio, TopGear, HandbrakeEngaged, dt, out var reflected);
        var open = Math.Clamp(1f - (MathF.Abs(_steer) / ClutchShare), 0f, 1f) * 2f * grip;
        return new TrackDemand
        {
            Drive = _pivoting ? 0f : torque / _driveRadius,
            RootMass = _pivoting ? LockedMass : reflected / (_driveRadius * _driveRadius),
            RootSpeed = _pivoting ? 0f : driven,
            Difference = t.Steering == TrackSteering.Differential ? difference : 0f,
            SteerForce = grip,
            LeftClutch = _steer < 0f ? open : 2f * grip,
            RightClutch = _steer > 0f ? open : 2f * grip,
        };
    }

    private TrackDemand HydrostaticDemand(PowertrainDefinition d, float difference, float dt)
    {
        var asked = HandbrakeEngaged ? 0f : _powertrain.Gear < 0 ? -Throttle : _powertrain.Gear > 0 ? Throttle : 0f;
        HydrostaticDrive.Step(ref _powertrain, ref _stroke, d, asked, MathF.Max(MathF.Max(Throttle, WorkLoad > 0f ? 1f : 0f), HandbrakeEngaged ? 0f : MathF.Abs(_steer)), dt);
        if (!EngineRunning || (WinchPulling && Controls.Drive == 0f))
        {
            return default; // The oil goes round freely.
        }

        var top = HydrostaticDrive.TopSpeed(d, TransferRatio, _driveRadius);
        var half = Math.Clamp(difference * 0.5f, -top, top);
        var mean = Math.Clamp(_stroke * top, MathF.Abs(half) - top, top - MathF.Abs(half)); // Neither motor goes past its own top speed.
        var power = HydrostaticDrive.Power(_powertrain, d);
        var total = MathF.Abs(_belts[0]) + MathF.Abs(_belts[1]);
        var mostRange = MathF.Max(Definition.Driveline.LowRangeRatio, 1f);
        return new TrackDemand
        {
            LeftSpeed = mean + half,
            RightSpeed = mean - half,
            LeftMost = HydrostaticDrive.MostPush(d, TransferRatio, mostRange, power, _belts[0], mean + half, total),
            RightMost = HydrostaticDrive.MostPush(d, TransferRatio, mostRange, power, _belts[1], mean - half, total),
        };
    }

    /// <summary>What holds the belt back at contact <paramref name="i"/>, N: its share of the brake by its load, and what holds or drags the vehicle there.</summary>
    private float BeltResistance(int i, float load)
    {
        var side = i & 1;
        var share = _beltLoads[side] > 0f ? load / _beltLoads[side] : 2f / _wheels.Length;
        return MathF.Max(_beltBrakes[side] * share, _parkHold * load) + (Assist.Active ? Definition.TowDrag * load : 0f);
    }

    /// <summary>Friction left sideways, as a share: whole straight ahead.</summary>
    private float BeltSideGrip => Assist.Active ? FreeGrip : float.Lerp(1f, Definition.Tracks!.TurnGrip, MathF.Min(MathF.Abs(_steer) * 2f, 1f));

    /// <summary>What an end of a belt runs into, this step.</summary>
    private struct Nose
    {
        public Vector3 Point;
        public Vector3 Normal; // Towards the vehicle; zero for nothing.
        public Platform? Platform;
        public float Gap; // m left before it, negative when it is already in it.
    }

    /// <summary>
    /// The wheels at the ends of the belts against faces too steep to ride on: swept along the vehicle, for a sweep downwards does not see a
    /// post for sure. They stop it, rigid, whatever the belts push with; and the belt, going down in front, rubs its way up what it can.
    /// </summary>
    private void StopNoses(PhysicsWorld world, Vector3 position, Quaternion rotation, Vector3 up, float dt)
    {
        var touching = 0;
        for (var n = 0; n < _noses.Length; n++)
        {
            ref var nose = ref _noses[n];
            nose = default;
            var end = n < 2 ? Definition.Tracks!.Front : Definition.Tracks!.Rear;
            var axle = n < 2 ? _frontEnd : _axles.Length - 1;
            var wheel = (axle * 2) + (n & 1);
            var radius = _axles[axle].Wheel.Radius;
            var ahead = Vector3.Transform(n < 2 ? -Vector3.UnitZ : Vector3.UnitZ, rotation);
            var hub = position + Vector3.Transform(WheelCenter(wheel, _wheels[wheel].Compression), rotation);
            var velocity = Body.PointVelocity(hub);
            velocity -= up * Vector3.Dot(velocity, up);
            var back = NoseBack * radius;
            var sweep = (ahead * (back + NoseMargin)) + (velocity * dt);
            world.CastWheel(Scope, _wheelShapes[axle], hub - (ahead * back), rotation, sweep, up, MinContactUp, radius, out var hits);
            if (hits.Wall is not { } wall || Vector3.Dot(wall.FaceNormal, up) >= MinContactUp)
            {
                continue;
            }

            var normal = Vector3.Normalize(wall.Normal - (up * Vector3.Dot(wall.Normal, up)));
            nose.Gap = (MathF.Max(-Vector3.Dot(sweep, normal), 0f) * wall.Fraction) - wall.Penetration - (back * MathF.Max(-Vector3.Dot(ahead, normal), 0f));
            nose.Normal = normal;
            nose.Point = wall.Point;
            nose.Platform = wall.Platform;
            touching++;
        }

        for (var n = 0; n < _noses.Length && touching > 0; n++)
        {
            ref readonly var nose = ref _noses[n];
            if (nose.Normal == Vector3.Zero)
            {
                continue;
            }

            // The speed it may keep: up to the face, or out of it; and nothing of what the belts add in the step.
            var target = nose.Gap > 0f ? -nose.Gap / dt : MathF.Min(-nose.Gap * WallRecovery / dt, NoseRecovery);
            var mass = MassAgainst(nose.Platform, nose.Point, nose.Normal);
            var closing = target - Vector3.Dot(VelocityOver(nose.Platform, nose.Point), nose.Normal);
            var stop = MathF.Max((closing * mass / dt) + BeltPush(nose.Normal), 0f) / touching;
            if (stop <= 0f)
            {
                continue;
            }

            _rigidStop += MathF.Max(closing, 0f) * mass / (touching * Mass);
            var side = n & 1;
            var way = n < 2 ? 1f : -1f;
            var slip = (way * _belts[side]) - Vector3.Dot(VelocityOver(nose.Platform, nose.Point), up);
            var climb = FaceFriction * stop * Math.Clamp(slip / ClimbSlip, 0f, 1f);
            var force = (nose.Normal * stop) + (up * climb);
            Body.AddForce(force, nose.Point);
            PushPlatform(nose.Platform, -force, nose.Point);
            _belts[side] -= way * MathF.Min(climb * dt / Definition.Tracks!.BeltMass, MathF.Max(way * _belts[side], 0f)); // Felt by the engine at the next step.
        }
    }

    /// <summary>What all the contacts of the belts push the vehicle with towards a face, N: one end of a belt against it has to hold them all.</summary>
    /// <param name="wall">Unit normal of the face, towards the vehicle.</param>
    private float BeltPush(Vector3 wall)
    {
        var push = 0f;
        foreach (var force in _tireForce)
        {
            push -= Vector3.Dot(force, wall);
        }

        return MathF.Max(push, 0f);
    }

    /// <summary>What the belt of one side bears on, for display: from the front to the rear, X ahead of the origin and Y up, in the vehicle space of a pose between the last two steps.</summary>
    /// <returns>How many, at most the length of <paramref name="points"/>.</returns>
    public int BeltContacts(int side, float alpha, Span<Vector2> points)
    {
        InterpolateBody(alpha, out var position, out var rotation);
        var back = Quaternion.Conjugate(rotation);
        var count = 0;
        for (var i = side; i < _wheels.Length && count < points.Length; i += 2)
        {
            if (!_wheels[i].InContact)
            {
                continue;
            }

            var at = Vector3.Transform(_met[i] - position, back);
            var place = count++;
            for (; place > 0 && points[place - 1].X < -at.Z; place--) // A handful: an insertion sort.
            {
                points[place] = points[place - 1];
            }

            points[place] = new Vector2(-at.Z, at.Y);
        }

        return count;
    }

    private void ResetTracks()
    {
        Array.Clear(_belts);
        Array.Clear(_beltWays);
        Array.Clear(_beltPoses);
        _stroke = 0f;
        _turnWay = 1f;
        _backing = false;
        _frameSwing = _frameSwingPose = _previousFrameSwingPose = 0f;
        _pivoting = false;
    }

    private void SnapshotTracks()
    {
        (_beltPoses[2], _beltPoses[3]) = (_beltPoses[0], _beltPoses[1]);
        (_beltPoses[0], _beltPoses[1]) = (_beltWays[0], _beltWays[1]);
        _previousFrameSwingPose = _frameSwingPose;
        _frameSwingPose = _frameSwing;
    }
}
