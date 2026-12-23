using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Display;

/// <summary>
/// A blueprint driven round a <see cref="RideTrack"/>, for show: the body on its springs, the wheels following the ground,
/// the axles and shafts following the wheels, the driver's hand on the steering, smoke behind it. It stays where it is and the ground passes under it. Also puts it together
/// from its parts on the move, and winches it up the hill of its track. Same motion every time, whatever the frame rate, and
/// it can go to any moment of it at once; allocates only when created.
/// </summary>
public sealed class BlueprintRide
{
    private const float CruiseSpeed = 7.5f; // Units of the track per second.
    private const float WinchingSpeed = 1.15f; // The same, up the hill.
    private const float CableOut = 103.4f; // Where the cable leaves for its anchor, units...
    private const float CableIn = 119.2f; // ...and is let go.
    private const float AnchorPlace = 124f;
    private const float DrumShown = 0.25f; // Radius the drum seems to turn at, m: at its own, it would be a blur.
    private const float Step = 1f / 240f; // s, as shown: shorter for the vehicle in slow motion.
    private const int StepsPerMoment = 120;
    private const float Gravity = 9.81f;
    private const float SagShare = 0.4f; // Of the travel, standing still.
    private const float DampingRatio = 0.38f;
    private const float PitchInertia = 1.6f; // Over that of a mass at the wheels: it dives less off the ramp.
    private const float StopStiffness = 8f; // Past the end of the travel, times the spring's.
    private const float SlowMotion = 0.2f;
    private const float FollowRate = 40f; // Per second: how fast a wheel comes down to the ground.
    private const float Rad = MathF.PI / 180f;
    private const float Stagger = 0.62f; // Share of the gathering between the first part and the last.
    private const float EngineStart = 2.6f; // s: it catches once it is whole, before the body...
    private const float EngineStop = 112f; // ...and stops as it is blown away, on the last lap, units.
    private const float SteerPerTilt = 1.6f; // Turn of the steering wheel per rad the ground tilts under the front axle: no faster than arms go.
    private const float SteerDrift = 0.14f; // rad, of the same: a driver always corrects a little.

    private readonly VehicleBlueprint _blueprint;
    private readonly float[] _springs; // Per wheel: acceleration of the body per metre, 1/s².
    private readonly float[] _sags;
    private readonly float[] _wheels; // Up from where they stand at rest, m.
    private readonly float[] _contacts; // Same, last step, not smoothed.
    private readonly Matrix4x4[] _parts;
    private readonly Matrix4x4[] _axles;
    private readonly Vector3 _pivot;
    private readonly float _pitchArm; // m²: how the mass is spread along...
    private readonly float _rollArm; // ...and across.

    private readonly int _winch; // The one ahead, -1 for none.
    private readonly RideSmoke _smoke;
    private readonly RidePuff[] _puffs = new RidePuff[RideSmoke.MaxPuffs];
    private readonly Vector3 _steeringAxis; // Of the steering wheel, towards the driver.
    private int _puffCount;
    private float _clock; // s, slowed with the vehicle.
    private float _speed; // m/s.
    private float _winching; // 0 driving, 1 pulled by the cable.
    private float _height; // Of the body over its rest, m.
    private float _climb;
    private float _pitch; // Nose up, rad.
    private float _pitchRate;
    private float _roll; // Right side up, rad.
    private float _rollRate;
    private float _leftover; // Time not simulated yet, s.
    private int _steps; // Since the start.
    private readonly Moment[] _moments; // One every StepsPerMoment, to go back to...
    private readonly float[] _momentWheels; // ...and what they keep of each wheel, moment after moment.
    private readonly float[] _landed = [float.MaxValue, float.MaxValue]; // When, in each lap, s.

    private readonly record struct Moment(float Distance, float Height, float Climb, float Pitch, float PitchRate, float Roll, float RollRate, bool Airborne, float Clock);

    public BlueprintRide(VehicleBlueprint blueprint)
    {
        _blueprint = blueprint;
        Track = new RideTrack(blueprint.Definition);
        var wheels = blueprint.Wheels;
        _springs = new float[wheels.Length];
        _sags = new float[wheels.Length];
        _wheels = new float[wheels.Length];
        _contacts = new float[wheels.Length];
        _parts = new Matrix4x4[blueprint.Parts.Length];
        _axles = new Matrix4x4[wheels.Length / 2];
        foreach (var wheel in wheels)
        {
            _pivot += wheel.Center / wheels.Length;
        }

        _pivot.Y = blueprint.Definition.Chassis.CenterOfMassHeight;
        for (var i = 0; i < wheels.Length; i++)
        {
            _sags[i] = blueprint.Definition.Axles[i / 2].Suspension.Travel * SagShare;
            _springs[i] = Gravity / _sags[i];
            var arm = wheels[i].Center - _pivot;
            _pitchArm += arm.Z * arm.Z * PitchInertia / wheels.Length;
            _rollArm += arm.X * arm.X / wheels.Length;
        }

        _winch = Track.HasHill ? Array.FindIndex(blueprint.Definition.Winches, w => w.Side == VehicleSide.Front) : -1;
        _steeringAxis = Vector3.TransformNormal(Vector3.UnitZ, SteeringGrip.WheelToVehicle(blueprint.Definition.Driver));
        _smoke = new RideSmoke(blueprint.Definition.Engine.Exhaust);
        (TakeOff, Landing) = FindJump();
        (_moments, _momentWheels) = Record();
        Duration = _steps * Step;
        Restart();
    }

    public RideTrack Track { get; }

    /// <summary>Since the start, s, slow motion included.</summary>
    public float Time => (_steps * Step) + _leftover;

    /// <summary>Of both laps, s.</summary>
    public float Duration { get; }

    /// <summary>Since the last time it came down from the jump, s; <see cref="float.MaxValue"/> before the first.</summary>
    public float SinceLanding => Time >= _landed[1] ? Time - _landed[1] : Time >= _landed[0] ? Time - _landed[0] : float.MaxValue;

    /// <summary>Driven since the start, m.</summary>
    public float Distance { get; private set; }

    /// <summary>In the current lap, units of the track.</summary>
    public float Place => (Distance / Track.Scale) - (Laps switch { 0 => 0f, 1 => Track.FirstLap, _ => Track.Round });

    /// <summary>Done: 0, 1, then 2 at the end of the round.</summary>
    public int Laps => Distance < Track.FirstLap * Track.Scale ? 0 : Distance < Track.Length ? 1 : 2;

    /// <summary>Where its front wheels leave the ground for the jump, in a lap, units of the track...</summary>
    public float TakeOff { get; } = float.MaxValue;

    /// <summary>...and where the first wheel is back on it, after all were off.</summary>
    public float Landing { get; } = float.MaxValue;

    /// <summary>0 on take-off, 1 on landing, clamped.</summary>
    public float Flight => Math.Clamp((Place - TakeOff) / (Landing - TakeOff), 0f, 1f);

    /// <summary>Every wheel is off the ground.</summary>
    public bool Airborne { get; private set; }

    /// <summary>Of the body over its rest, m.</summary>
    public float Height => _height;

    /// <summary>How far the cable is on its way to the anchor: 0 wound up, 1 hooked.</summary>
    public float CableReach { get; private set; }

    /// <summary>End of the cable, on top of the drum.</summary>
    public Vector3 CableStart { get; private set; }

    /// <summary>Where it hooks to a rock beside the way, <see cref="AnchorHeight"/> over the ground.</summary>
    public Vector3 Anchor { get; private set; }

    public float AnchorHeight => 0.5f * Track.Scale;

    /// <summary>Its hook, wherever it is.</summary>
    public Vector3 CableEnd => Vector3.Lerp(CableStart, Anchor, CableReach);

    /// <summary>Turned by the wheels, rad.</summary>
    public float WheelAngle => Distance / _blueprint.Wheels[0].Center.Y;

    /// <summary>Steering, -1 full left to 1 full right: the driver holds it straight over what tilts the front axle.</summary>
    public float Steering { get; private set; }

    /// <summary>Smoke of the exhausts, from <see cref="PlaceSmoke"/>.</summary>
    public ReadOnlySpan<RidePuff> Smoke => _puffs.AsSpan(0, _puffCount);

    /// <summary>Body: rest to now.</summary>
    public Matrix4x4 Body { get; private set; } = Matrix4x4.Identity;

    /// <summary>What each part undergoes on top of its own turning, in the order of the blueprint's.</summary>
    public ReadOnlySpan<Matrix4x4> Parts => _parts;

    /// <summary>Goes back to the start. Call <see cref="Arrange"/> next.</summary>
    public void Restart()
    {
        Distance = _leftover = _clock = _speed = _winching = 0f;
        _steps = 0;
        _climb = _pitch = _pitchRate = _roll = _rollRate = 0f;
        _height = Track.Height(0f, 0f);
        Array.Clear(_wheels);
        Array.Clear(_contacts);
        Airborne = false;
    }

    /// <summary>One frame on. Call <see cref="Arrange"/> next.</summary>
    public void Advance(float dt)
    {
        _leftover += dt;
        for (; _leftover >= Step; _leftover -= Step)
        {
            Simulate();
        }
    }

    /// <summary>Goes to a moment, forwards or backwards. Call <see cref="Arrange"/> next.</summary>
    /// <param name="time">See <see cref="Time"/>; clamped to the ride.</param>
    public void Seek(float time)
    {
        time = Math.Clamp(time, 0f, Duration);
        var index = Math.Min((int)(time / (Step * StepsPerMoment)), _moments.Length - 1);
        ref readonly var m = ref _moments[index];
        (Distance, _height, _climb, _pitch, _pitchRate, _roll, _rollRate, Airborne, _clock) = m;
        var wheels = _momentWheels.AsSpan(index * _wheels.Length * 2);
        wheels[.._wheels.Length].CopyTo(_wheels);
        wheels.Slice(_wheels.Length, _wheels.Length).CopyTo(_contacts);
        _steps = index * StepsPerMoment;
        _leftover = 0f;
        Advance(time - Time);
    }

    /// <summary>Height of the ground under a point beside the vehicle, m.</summary>
    public float GroundAt(float x, float z) => Track.Height(x, Distance - z);

    /// <summary>The whole ride, to go back to any moment of it.</summary>
    private (Moment[] Moments, float[] Wheels) Record()
    {
        Restart();
        var moments = new List<Moment>();
        var wheels = new List<float>();
        while (Laps < 2)
        {
            if (_steps % StepsPerMoment == 0)
            {
                moments.Add(new Moment(Distance, _height, _climb, _pitch, _pitchRate, _roll, _rollRate, Airborne, _clock));
                wheels.AddRange(_wheels);
                wheels.AddRange(_contacts);
            }

            Simulate();
            var running = Time >= EngineStart && (Laps == 0 || Place < EngineStop);
            var pushing = RideTrack.Smooth((Place - 60f) / 4f) * (1f - RideTrack.Smooth((Place - TakeOff) / 2f)); // Up the ramp.
            _smoke.Record(_clock, BodyNow(), Distance, _speed, running, MathF.Max(0.3f, MathF.Max(pushing, _winching)));
            if (Laps < 2 && _landed[Laps] == float.MaxValue && Place >= Landing)
            {
                _landed[Laps] = Time;
            }
        }

        return ([.. moments], [.. wheels]);
    }

    /// <summary>The start of a lap, to know where it flies.</summary>
    private (float TakeOff, float Landing) FindJump()
    {
        var jump = (0f, 0f);
        Restart();
        var nose = 0f; // Where the front wheels left the ground.
        var from = 0f;
        var longest = 0f;
        var (rising, flying) = (false, false);
        while (Laps == 0 && Place < RideTrack.Lip + 25f)
        {
            Simulate();
            var up = _contacts[0] <= -_sags[0] && _contacts[1] <= -_sags[1];
            nose = up && !rising ? Place : nose;
            rising = up;
            if (Airborne != flying)
            {
                flying = Airborne;
                if (flying)
                {
                    from = Place;
                }
                else if (Place - from > longest)
                {
                    longest = Place - from;
                    jump = (nose, Place);
                }
            }
        }

        return jump;
    }

    private void Simulate()
    {
        // In the air, time slows down.
        var slow = RideTrack.Smooth((Place - TakeOff + 1f) / 1.5f) * (1f - RideTrack.Smooth((Place - Landing + 0.6f) / 0.6f));
        var step = Step * float.Lerp(1f, SlowMotion, slow);
        _steps++;
        _winching = _winch >= 0 && Laps == 0 ? RideTrack.Smooth((Place - 98f) / 6.5f) * (1f - RideTrack.Smooth((Place - CableIn) / 7f)) : 0f;
        _speed = float.Lerp(CruiseSpeed, WinchingSpeed, _winching) * Track.Scale;
        Distance += _speed * step;
        _clock += step;
        var wheels = _blueprint.Wheels;
        var (lift, pitching, rolling) = (-Gravity, 0f, 0f);
        Airborne = true;
        var (sin, cos) = MathF.SinCos(_pitch);
        for (var i = 0; i < wheels.Length; i++)
        {
            var center = wheels[i].Center;
            var arm = center - _pivot;
            var hull = _height - (arm.Z * sin) + (arm.X * MathF.Sin(_roll)) + (arm.Y * (cos - 1f));
            var up = (Ground(center.X, _pivot.Z + (arm.Z * cos) + (arm.Y * sin), center.Y) - hull) * cos;
            var push = 0f;
            if (up > -_sags[i])
            {
                Airborne = false;
                var stop = _blueprint.Definition.Axles[i / 2].Suspension.Travel - _sags[i];
                var damping = 2f * DampingRatio * MathF.Sqrt(_springs[i]);
                push = (_springs[i] * (up + _sags[i] + (MathF.Max(up - stop, 0f) * StopStiffness))) + (damping * (up - _contacts[i]) / step);
                push = MathF.Max(push, 0f); // The ground only pushes.
            }

            _contacts[i] = up = MathF.Max(up, -_sags[i]);
            _wheels[i] = MathF.Max(up, _wheels[i] + ((up - _wheels[i]) * FollowRate * step));
            push /= wheels.Length;
            lift += push;
            pitching -= push * arm.Z / _pitchArm;
            rolling += push * arm.X / _rollArm;
        }

        _climb += lift * step;
        _pitchRate += (pitching - (_pitchRate * 0.4f)) * step;
        _rollRate += (rolling - (_rollRate * 0.4f)) * step;
        _height += _climb * step;
        _pitch += _pitchRate * step;
        _roll += _rollRate * step;
    }

    /// <summary>How high the ground holds a wheel, touching it anywhere on its lower half.</summary>
    private float Ground(float x, float along, float radius)
    {
        var highest = float.MinValue;
        for (var k = -3; k <= 3; k++)
        {
            var z = radius * k * 0.3f;
            highest = MathF.Max(highest, GroundAt(x, along + z) + MathF.Sqrt((radius * radius) - (z * z)) - radius);
        }

        return highest;
    }

    /// <summary>Places the body and every part for this moment.</summary>
    /// <param name="gathered">0 its parts are scattered, 1 it is whole.</param>
    public void Arrange(float gathered)
    {
        Body = BodyNow();
        PlaceCable();
        Steer();
        var d = _blueprint.Definition;
        for (var a = 0; a < _axles.Length; a++)
        {
            var share = d.Axles[a].Suspension.IsBeam ? 1f : 0.5f; // Arms: half way between the body and the wheels.
            var hub = _blueprint.Wheels[a * 2].Center with { X = 0f };
            var tilt = MathF.Atan2(_wheels[(a * 2) + 1] - _wheels[a * 2], d.Axles[a].Track);
            _axles[a] = Matrix4x4.CreateTranslation(-hub) * Matrix4x4.CreateRotationZ(tilt * share) * Matrix4x4.CreateTranslation(hub + new Vector3(0f, Middle(a) * share, 0f));
        }

        for (var i = 0; i < _parts.Length; i++)
        {
            ref readonly var part = ref _blueprint.Parts[i];
            _parts[i] = Scatter(part, i, gathered) * Articulate(part) * Body;
        }
    }

    /// <summary>Places the smoke for this moment, after <see cref="Arrange"/>.</summary>
    /// <param name="explode">0 assembled, 1 fully exploded.</param>
    public void PlaceSmoke(float explode)
    {
        var offset = Vector3.Zero;
        foreach (ref readonly var part in _blueprint.Parts)
        {
            offset = part.Kind == BlueprintPartKind.Exhaust ? Vector3.TransformNormal(part.Explode * explode, Body) : offset;
        }

        _puffCount = _smoke.Place(_clock, Distance, offset, _puffs);
    }

    private Matrix4x4 BodyNow() =>
        Matrix4x4.CreateTranslation(-_pivot) * Matrix4x4.CreateRotationX(_pitch) * Matrix4x4.CreateRotationZ(_roll)
            * Matrix4x4.CreateTranslation(_pivot + new Vector3(0f, _height, 0f));

    private void Steer()
    {
        var hub = _blueprint.Wheels[1].Center;
        var tilt = MathF.Atan2(GroundAt(hub.X, hub.Z) - GroundAt(-hub.X, hub.Z), 2f * hub.X);
        var along = Distance / Track.Scale;
        var turn = (tilt * SteerPerTilt) + (SteerDrift * (MathF.Sin(along * 0.55f) + (0.6f * MathF.Sin(along * 1.3f))));
        Steering = Math.Clamp(turn / (_blueprint.Definition.Driver.Wheel.LockAngle * Rad), -1f, 1f);
    }

    private void PlaceCable()
    {
        if (_winch < 0)
        {
            return;
        }

        CableReach = Laps == 0 ? RideTrack.Smooth((Place - CableOut) / 1.4f) * (1f - RideTrack.Smooth((Place - CableIn) / 1.5f)) : 0f;
        CableStart = Vector3.Transform(_blueprint.Definition.Winches[_winch].Position + new Vector3(0f, WinchDefinition.DrumRadius, 0f), Body);
        var x = -((_blueprint.Size.X * 0.5f) + (1.5f * Track.Scale));
        var z = Distance - (AnchorPlace * Track.Scale);
        Anchor = new Vector3(x, GroundAt(x, z) + AnchorHeight, z);
    }

    private float Middle(int axle) => (_wheels[axle * 2] + _wheels[(axle * 2) + 1]) * 0.5f;

    /// <summary>Where the suspension takes a part, seen from the body.</summary>
    private Matrix4x4 Articulate(in BlueprintPart part)
    {
        var d = _blueprint.Definition;
        switch (part.Kind)
        {
            case BlueprintPartKind.Wheel or BlueprintPartKind.Tire:
                var axle = d.Axles[part.Index / 2];
                var follow = axle.Suspension.IsBeam ? _axles[part.Index / 2] : Matrix4x4.CreateTranslation(0f, _wheels[part.Index], 0f);
                return axle.FrontSteered ? Matrix4x4.CreateRotationY(-Steering * axle.MaxSteer * Rad, part.Center) * follow : follow;
            case BlueprintPartKind.SteeringWheel:
                return Matrix4x4.CreateTranslation(-part.Center) * Matrix4x4.CreateFromAxisAngle(_steeringAxis, -Steering * d.Driver.Wheel.LockAngle * Rad)
                    * Matrix4x4.CreateTranslation(part.Center);
            case BlueprintPartKind.HalfShaft:
                if (d.Axles[part.Index / 2].Suspension.IsBeam)
                {
                    return _axles[part.Index / 2];
                }

                var shaft = _blueprint.Shafts[_blueprint.Layout.HalfShaft(part.Index)];
                var (inner, outer) = MathF.Abs(shaft.Start.X) < MathF.Abs(shaft.End.X) ? (shaft.Start, shaft.End) : (shaft.End, shaft.Start);
                return Matrix4x4.CreateRotationZ(MathF.Atan(_wheels[part.Index] / (outer.X - inner.X)), inner);
            case BlueprintPartKind.AxleBeam or BlueprintPartKind.Suspension:
                return _axles[part.Index];
            case BlueprintPartKind.Differential:
                return d.Axles[part.Index].Suspension.IsBeam ? _axles[part.Index] : Matrix4x4.Identity;
            case BlueprintPartKind.Winch when part.Index == _winch:
                return Matrix4x4.CreateRotationX(Vector3.Distance(CableStart, CableEnd) / DrumShown, part.Center);
            case BlueprintPartKind.Propshaft:
                return Follow(_blueprint.Shafts[part.Index], part.Index);
            default:
                return Matrix4x4.Identity;
        }
    }

    /// <summary>A propshaft between what drives it and its axle, each at its height.</summary>
    private Matrix4x4 Follow(in ShaftPose shaft, int axle)
    {
        var source = _blueprint.Layout.SourceOf(axle);
        var near = source >= 0 ? BeamHeight(source) : 0f;
        var far = BeamHeight(axle);
        var target = _blueprint.Layout.Differential(axle, _blueprint.Wheels);
        var (from, to) = Vector3.DistanceSquared(shaft.End, target) < Vector3.DistanceSquared(shaft.Start, target) ? (shaft.Start, shaft.End) : (shaft.End, shaft.Start);
        return Matrix4x4.CreateRotationX(MathF.Atan(-(far - near) / (to.Z - from.Z)), from) * Matrix4x4.CreateTranslation(0f, near, 0f);
    }

    private float BeamHeight(int axle) => _blueprint.Definition.Axles[axle].Suspension.IsBeam ? Middle(axle) : 0f;

    /// <summary>On its way from far off, tumbling; the wheels come first, the body last.</summary>
    private Matrix4x4 Scatter(in BlueprintPart part, int index, float gathered)
    {
        var turn = part.Layer switch
        {
            BlueprintLayer.RunningGear => 0f,
            BlueprintLayer.Frame => 0.2f,
            BlueprintLayer.Drivetrain => 0.35f,
            BlueprintLayer.Engine => 0.5f,
            BlueprintLayer.Storage => 0.7f,
            BlueprintLayer.Equipment => 0.8f,
            _ => 1f,
        };
        var share = Math.Clamp((gathered - (turn * Stagger)) / (1f - Stagger), 0f, 1f);
        if (share >= 1f)
        {
            return Matrix4x4.Identity;
        }

        var away = MathF.Pow(1f - share, 3f);
        var angle = index * 2.4f; // Golden angle: every part comes from its own side.
        var size = _blueprint.Size.Z;
        var from = new Vector3(MathF.Cos(angle) * size * 1.6f, size * (0.5f + (0.4f * MathF.Sin(index * 1.7f))), size * (1.6f + MathF.Sin(angle)));
        var axis = Vector3.Normalize(new Vector3(MathF.Sin(index), 1f, MathF.Cos(index * 1.3f)));
        return Matrix4x4.CreateTranslation(-part.Center) * Matrix4x4.CreateFromAxisAngle(axis, away * 5f) * Matrix4x4.CreateTranslation(part.Center + (from * away));
    }
}
