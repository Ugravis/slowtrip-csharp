using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Display;

/// <summary>
/// A blueprint driven round a <see cref="RideTrack"/>, for show: the body on its springs, the wheels following the ground,
/// the axles and shafts following the wheels, the driver's hand on the steering, smoke behind it. It stays where it is and the ground passes under it. Also puts it together
/// from its parts on the move, and winches it up the hill of its track. With a trailer, it first backs up to it and takes it, and waits
/// for the vehicle that drives up onto it, if any. Same motion every time, whatever the frame rate, and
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
    private const float ShortestJump = 2.2f; // Units, with a trailer.
    private const int StepsPerMoment = 120;
    private const float Gravity = 9.81f;
    private const float SagShare = 0.4f; // Of the travel, standing still.
    private const float DampingRatio = 0.38f;
    private const float PitchInertia = 1.6f; // Over that of a mass at the wheels: it dives less off the ramp.
    private const float StopStiffness = 8f; // Past the end of the travel, times the spring's.
    private const float SlowMotion = 0.2f;
    private const float TowedJumpTime = 3.6f; // s in the air, as shown: a trailer hardly flies, or bounces along.
    private const int RiseSteps = 4;
    private const int RiseBlur = 12; // Samples on each side, three times over: a good half second.
    private const float FollowRate = 40f; // Per second: how fast a wheel comes down to the ground.
    private const float Rad = MathF.PI / 180f;
    private const float EngineStart = 2.6f; // s: it catches once it is whole, before the body...
    private const float EngineStop = 112f; // ...and stops as it is blown away, on the last lap, units.
    private const float SteerPerTilt = 1.6f; // Turn of the steering wheel per rad the ground tilts under the front axle: no faster than arms go.
    private const float DoorsOpen = 5f; // On the last lap, units: open by then...
    private const float DoorsFrom = 24f; // ...and shut again from there...
    private const float DoorsShut = 30f; // ...to there.
    private const float SlalomTurn = 0.32f; // Share of the lock, to show rear axles that steer...
    private const float SlalomRate = 0.28f; // rad per unit.
    private const float SlalomTo = 98f; // ...from the landing of the last lap to there, units.

    // With a trailer, s from the start: once both are whole, one backs up to the other.
    private const float BackFrom = 3.6f;
    private const float BackTo = 7f;
    private const float BackWay = 5f; // m.
    private const float CoupledAt = 7.8f;
    private const float LegsFrom = 7.6f;
    private const float LegsTo = 9f;
    private const float RampsDownFrom = 9.2f; // Only for a load.
    private const float RampsDownTo = 11f;
    private const float LoadTo = 15f;
    private const float StrapsTo = 16f;
    private const float RampsUpTo = 17.6f;
    private const float PullAway = 1.6f; // s to reach its speed.

    private const float SteerDrift = 0.14f; // rad, of the same: a driver always corrects a little.

    private readonly VehicleBlueprint _blueprint;
    private readonly float[] _springs; // Per wheel: acceleration of the body per metre, 1/s².
    private readonly float[] _sags;
    private readonly RideBody _shape;
    private readonly float[] _wheels; // Its lifts.
    private readonly float[] _contacts; // Same, last step, not smoothed.
    private readonly Vector3 _pivot;
    private readonly float _pitchArm; // m²: how the mass is spread along...
    private readonly float _rollArm; // ...and across.

    private readonly int _winch; // The one ahead, -1 for none.
    private readonly RideSmoke _smoke;
    private readonly RidePuff[] _puffs = new RidePuff[RideSmoke.MaxPuffs];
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
    private readonly bool _trailerStars;
    private readonly float _slowMotion = SlowMotion;
    private readonly float[] _rises; // Of the body, smoothed: one every RiseSteps...
    private readonly float[] _towedRises; // ...and of the trailer's.
    private readonly RideTrailer? _trailer;
    private readonly RideLoad? _load;
    private readonly RideTrailer.State[] _trailerMoments = []; // As the moments.
    private readonly float[] _trailerWheels = [];
    private readonly float[] _landed = [float.MaxValue, float.MaxValue]; // When, in each lap, s.

    private readonly record struct Moment(float Distance, float Height, float Climb, float Pitch, float PitchRate, float Roll, float RollRate, bool Airborne, float Clock);

    public BlueprintRide(VehicleBlueprint blueprint)
        : this(blueprint, null)
    {
    }

    /// <param name="load">Driven up onto the trailer; null for none.</param>
    /// <param name="trailerStars">The jump shown, in slow motion, is that of the trailer: it comes to the ramp later.</param>
    public BlueprintRide(BlueprintRig rig, VehicleBlueprint? load = null, bool trailerStars = false)
        : this(rig.Tow, rig, load, trailerStars)
    {
    }

    private BlueprintRide(VehicleBlueprint blueprint, BlueprintRig? rig, VehicleBlueprint? load = null, bool trailerStars = false)
    {
        _trailerStars = trailerStars;
        _blueprint = blueprint;
        Rig = rig;
        Track = new RideTrack(blueprint.Definition, towing: rig != null);
        _shape = new RideBody(blueprint);
        _trailer = rig != null ? new RideTrailer(rig) : null;
        _load = rig != null && load != null ? new RideLoad(rig.Trailer, load) : null;
        Departure = rig == null ? 0f : _load != null ? RampsUpTo : LegsTo;
        var wheels = blueprint.Wheels;
        _springs = new float[wheels.Length];
        _sags = new float[wheels.Length];
        _wheels = _shape.Lifts;
        _contacts = new float[wheels.Length];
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
        _smoke = new RideSmoke(blueprint.Definition.Engine.Exhaust);
        (TakeOff, Landing) = FindJump();
        _slowMotion = rig == null ? SlowMotion : Math.Clamp((Landing - TakeOff) / (CruiseSpeed * TowedJumpTime), 0.08f, 0.35f);
        (_moments, _momentWheels, _trailerMoments, _trailerWheels, _rises, _towedRises) = Record();
        Duration = _steps * Step;
        Restart();
    }

    public RideTrack Track { get; }

    /// <summary>With the trailer, null when driven alone.</summary>
    public BlueprintRig? Rig { get; }

    /// <summary>The vehicle driven...</summary>
    public RideBody Driven => _shape;

    /// <summary>...its trailer, null for none...</summary>
    public RideBody? Towed => _trailer?.Shape;

    /// <summary>...and what is on that one, null for none.</summary>
    public RideBody? Loaded => _load?.Shape;

    /// <summary>When it drives off with its trailer, s; 0 without one.</summary>
    public float Departure { get; }

    /// <summary>When its trailer is on its hitch, s from the start...</summary>
    public static float Coupling => BackTo;

    /// <summary>...and when something starts to be loaded on it.</summary>
    public static float Loading => LegsTo;

    /// <summary>When it is in its place on it.</summary>
    public static float InPlace => LoadTo;

    /// <summary>The straps over its load, from it down to the floor. Empty until it is strapped.</summary>
    public ReadOnlySpan<(Vector3 Load, Vector3 Floor)> Straps => _load != null && Time >= LoadTo ? _load.Straps : default;

    /// <summary>How far they are pulled, 0 to 1.</summary>
    public float Strapped => Math.Clamp((Time - LoadTo) / (StrapsTo - LoadTo), 0f, 1f);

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

    /// <summary>The same for the middle of the vehicle, without the bumps: for a camera that goes along...</summary>
    public float Rise => At(_rises);

    /// <summary>...and for the middle of its trailer.</summary>
    public float TowedRise => At(_towedRises);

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
    public Matrix4x4 Body => _shape.Body;

    /// <summary>What each part undergoes on top of its own turning, in the order of the blueprint's.</summary>
    public ReadOnlySpan<Matrix4x4> Parts => _shape.Parts;

    /// <summary>Goes back to the start. Call <see cref="Arrange"/> next.</summary>
    public void Restart()
    {
        Distance = Rig != null ? BackWay : 0f;
        _leftover = _clock = _speed = _winching = 0f;
        _steps = 0;
        _climb = _pitch = _pitchRate = _roll = _rollRate = 0f;
        _height = Track.Height(0f, 0f);
        Array.Clear(_wheels);
        Array.Clear(_contacts);
        Airborne = false;
        _trailer?.Restart();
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
        _trailer?.Restore(_trailerMoments[index], _trailerWheels.AsSpan(index * _trailer.Shape.Lifts.Length * 2));
        _steps = index * StepsPerMoment;
        _leftover = 0f;
        Advance(time - Time);
    }

    /// <summary>Height of the ground under a point beside the vehicle, m.</summary>
    public float GroundAt(float x, float z) => Track.Height(x, Distance - z);

    /// <summary>The whole ride, to go back to any moment of it.</summary>
    private (Moment[] Moments, float[] Wheels, RideTrailer.State[] Trailer, float[] TrailerWheels, float[] Rises, float[] TowedRises) Record()
    {
        Restart();
        var moments = new List<Moment>();
        var wheels = new List<float>();
        var trailer = new List<RideTrailer.State>();
        var trailerWheels = new List<float>();
        var rises = new List<float>();
        var towedRises = new List<float>();
        while (Laps < 2)
        {
            if (_steps % StepsPerMoment == 0)
            {
                moments.Add(new Moment(Distance, _height, _climb, _pitch, _pitchRate, _roll, _rollRate, Airborne, _clock));
                wheels.AddRange(_wheels);
                wheels.AddRange(_contacts);
                if (_trailer != null)
                {
                    trailer.Add(_trailer.Now);
                    trailerWheels.AddRange(_trailer.Shape.Lifts);
                    trailerWheels.AddRange(_trailer.Contacts);
                }
            }

            if (_steps % RiseSteps == 0)
            {
                rises.Add(Vector3.Transform(_blueprint.Middle, BodyNow()).Y);
                towedRises.Add(_trailer?.Height ?? 0f);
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

        return ([.. moments], [.. wheels], [.. trailer], [.. trailerWheels], Smoothed(rises), Smoothed(towedRises));
    }

    /// <summary>Without its bumps: a mean over the moments around each, three times over.</summary>
    private static float[] Smoothed(List<float> heights)
    {
        var from = heights.ToArray();
        var to = new float[from.Length];
        for (var pass = 0; pass < 3; pass++)
        {
            for (var i = 0; i < from.Length; i++)
            {
                var sum = 0f;
                for (var k = -RiseBlur; k <= RiseBlur; k++)
                {
                    sum += from[Math.Clamp(i + k, 0, from.Length - 1)];
                }

                to[i] = sum / ((2 * RiseBlur) + 1);
            }

            (from, to) = (to, from);
        }

        return from;
    }

    private float At(float[] rises)
    {
        var at = Math.Clamp(Time / (Step * RiseSteps), 0f, rises.Length - 1);
        var i = Math.Min((int)at, rises.Length - 2);
        return float.Lerp(rises[i], rises[i + 1], at - i);
    }

    /// <summary>The start of a lap, to know where it flies.</summary>
    private (float TakeOff, float Landing) FindJump()
    {
        var behind = _trailerStars ? Rig!.AxlesBehind + Rig.HitchPoint.Z : _pivot.Z;
        var lip = RideTrack.Lip + (behind / Track.Scale);
        var jump = (lip, lip + ShortestJump); // Unless it flies.
        Restart();
        var nose = 0f; // Where the front wheels left the ground.
        var from = 0f;
        var longest = 0f;
        var (rising, flying) = (false, false);
        while (Laps == 0 && Place < RideTrack.Lip + 35f)
        {
            Simulate();
            var up = _trailerStars ? _trailer!.NoseUp : _contacts[0] <= -_sags[0] && _contacts[1] <= -_sags[1];
            var off = _trailerStars ? _trailer!.Airborne : Airborne;
            nose = up && !rising ? Place : nose;
            rising = up;
            if (off != flying)
            {
                flying = off;
                if (flying)
                {
                    from = Place;
                }
                else if (Place - from > longest && Place > lip - 3f)
                {
                    longest = Place - from;
                    jump = (nose, Place);
                }
            }
        }

        return Rig == null ? jump : (jump.Item1, MathF.Max(jump.Item2, jump.Item1 + ShortestJump));
    }

    private void Simulate()
    {
        // In the air, time slows down.
        var slow = RideTrack.Smooth((Place - TakeOff + 1f) / 1.5f) * (1f - RideTrack.Smooth((Place - Landing + 0.6f) / (Rig == null ? 0.6f : 1.6f)));
        var step = Step * float.Lerp(1f, _slowMotion, slow);
        var time = _steps * Step;
        _steps++;
        _winching = _winch >= 0 && Laps == 0 ? RideTrack.Smooth((Place - 98f) / 6.5f) * (1f - RideTrack.Smooth((Place - CableIn) / 7f)) : 0f;
        _speed = float.Lerp(CruiseSpeed, WinchingSpeed, _winching) * Track.Scale;
        if (time < Departure)
        {
            var before = Distance;
            Distance = BackWay * (1f - RideTrack.Smooth((time + Step - BackFrom) / (BackTo - BackFrom)));
            _speed = (Distance - before) / step;
        }
        else
        {
            _speed *= Rig != null ? RideTrack.Smooth((time + Step - Departure) / PullAway) : 1f;
            Distance += _speed * step;
        }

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
        if (_trailer != null)
        {
            var coupled = RideTrack.Smooth((time + Step - BackTo) / (CoupledAt - BackTo));
            _trailer.Step(this, Vector3.Transform(Rig!.HitchPoint, BodyNow()), _pitch, _roll, coupled, step);
        }
    }

    /// <summary>How high the ground holds a wheel, touching it anywhere on its lower half.</summary>
    internal float Ground(float x, float along, float radius)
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
        var time = Time;
        PlaceCable(BodyNow());
        Steer();
        var doors = Laps == 1 ? RideTrack.Smooth(Place / DoorsOpen) * (1f - RideTrack.Smooth((Place - DoorsFrom) / (DoorsShut - DoorsFrom))) : 0f;
        _shape.Motion = (Rig?.TowMotion ?? default) with { Doors = doors, InnerDoors = doors };
        if (Rig != null)
        {
            _shape.Motion = _shape.Motion with { HitchLift = Rig.TowMotion.HitchLift * RideTrack.Smooth((time - BackTo) / (CoupledAt - BackTo)) };
        }

        _shape.WheelAngle = WheelAngle;
        _shape.Arrange(BodyNow(), gathered, Steering, Vector3.Distance(CableStart, CableEnd) / DrumShown);
        if (_trailer == null)
        {
            return;
        }

        var ramps = _load != null ? RideTrack.Smooth((time - RampsDownFrom) / (RampsDownTo - RampsDownFrom)) * (1f - RideTrack.Smooth((time - StrapsTo) / (RampsUpTo - StrapsTo))) : 0f;
        var rest = Rig!.TrailerMotion;
        _trailer.Shape.Motion = new BlueprintMotion
        {
            Doors = doors,
            InnerDoors = doors,
            Ramps = ramps,
            Stands = ramps,
            LegsUp = RideTrack.Smooth((time - LegsFrom) / (LegsTo - LegsFrom)),
            PostDown = RideTrack.Smooth((time - BackTo) / (CoupledAt - BackTo)),
            DrawbarShift = rest.DrawbarShift * RideTrack.Smooth((time - BackTo + 1f) / 1f),
        };
        _trailer.Arrange(BodyNow(), Distance, time < Departure, gathered);
        _load?.Arrange(_trailer.Shape.Body, Math.Clamp((time - RampsDownTo) / (LoadTo - RampsDownTo), 0f, 1f), gathered);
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
        var slalom = _blueprint.Definition.Driveline.RearSteer != null && Laps == 1
            ? RideTrack.Smooth((Place - Landing - 2f) / 6f) * (1f - RideTrack.Smooth((Place - SlalomTo) / 10f))
            : 0f;
        turn = float.Lerp(turn / (_blueprint.Definition.Driver.Wheel.LockAngle * Rad), SlalomTurn * MathF.Sin((Place - Landing) * SlalomRate), slalom);
        Steering = Math.Clamp(turn, -1f, 1f);
    }

    private void PlaceCable(in Matrix4x4 body)
    {
        if (_winch < 0)
        {
            return;
        }

        CableReach = Laps == 0 ? RideTrack.Smooth((Place - CableOut) / 1.4f) * (1f - RideTrack.Smooth((Place - CableIn) / 1.5f)) : 0f;
        CableStart = Vector3.Transform(_blueprint.Definition.Winches[_winch].Position + new Vector3(0f, WinchDefinition.DrumRadius, 0f), body);
        var x = -((_blueprint.Size.X * 0.5f) + (1.5f * Track.Scale));
        var z = Distance - (AnchorPlace * Track.Scale);
        Anchor = new Vector3(x, GroundAt(x, z) + AnchorHeight, z);
    }
}
