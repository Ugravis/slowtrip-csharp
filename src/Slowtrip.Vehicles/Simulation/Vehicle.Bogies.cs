using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// Wheel bogies (<see cref="SuspensionKind.WheelBogie"/>) and the tracks that go over them (<see cref="Simulation.BogieTracks"/>). The wheels keep meeting the
/// ground one by one, tracks on or not: these change what the tires grip with, what they weigh and how high they stand. Between the two wheels, what stands out of the
/// ground bears on the track: one cast more for each, tracks on only.
/// </summary>
public sealed partial class Vehicle
{
    private const float FitBelow = 0.1f; // m/s: it has to stand to lay its tracks.

    // Share of BogieTracksDefinition.Rolling on each ground: the softer, the more the tracks save of what bare tires would sink.
    private const float SoilTrackRolling = 0.7f;
    private const float RockTrackRolling = 0.9f;
    private const float SandTrackRolling = 0.4f;

    private const float ScrubGrip = 0.55f; // Friction left sideways to the wheels of a bogie in a tight turn, as a share: neither points where it goes, both slide.

    private readonly TireGrip[] _trackGrip = new TireGrip[Enum.GetValues<SurfaceKind>().Length]; // As _grip, tracks on.

    /// <summary>Null for a vehicle that takes none.</summary>
    public BogieTracks? BogieTracks { get; private set; }

    /// <summary>It wears them in its initial state (<see cref="ResetState"/>).</summary>
    public bool TracksAtFirst { get; set; }

    /// <summary>It stands: its tracks may be laid, or taken off.</summary>
    public bool CanFitTracks => BogieTracks != null && StrappedTo == null && MathF.Abs(ForwardSpeed) < FitBelow;

    /// <summary>Lays the tracks or takes them off, or changes its mind meanwhile; does nothing when not fitted, or while it rolls.</summary>
    /// <returns>Whether it does.</returns>
    public bool ToggleBogieTracks()
    {
        if (!CanFitTracks)
        {
            return false;
        }

        BogieTracks!.Toggle();
        Body.Wake();
        return true;
    }

    /// <summary>The same at once.</summary>
    public void FitTracks(bool on)
    {
        if (BogieTracks != null)
        {
            BogieTracks.Set(on);
            _loadsChanged = true;
            Body.Wake();
        }
    }

    /// <summary>Weight of the tracks it wears, kg.</summary>
    private float TracksMass => BogieTracks is { On: true } tracks ? tracks.Definition.PairMass * BogieCount : 0f;

    /// <summary>Pairs of axles.</summary>
    private int BogieCount { get; set; }

    /// <summary>How much higher its tracks hold a wheel, m.</summary>
    private float TrackLift(int axle) => BogieTracks is { } tracks && _suspensions[axle].Kind == SuspensionKind.WheelBogie ? tracks.Lifted(tracks.Laid) * tracks.Definition.Thickness : 0f;

    /// <summary>Whole straight ahead.</summary>
    private float BogieSideGrip(int axle) =>
        _suspensions[axle].Kind == SuspensionKind.WheelBogie ? float.Lerp(1f, ScrubGrip, MathF.Min(MathF.Abs(_steering) * 2f, 1f)) : 1f;

    private bool RollsOnTracks(int axle) => BogieTracks is { On: true } && _suspensions[axle].Kind == SuspensionKind.WheelBogie;

    private const float SpanRadius = 1.5f; // m. Of the track between two wheels, as cast: so flat that it takes what is anywhere under it.
    private const float SpanReach = 0.35f; // m above it from where it is swept down.
    private const float SpanSlack = 0.06f; // m it bends over what it meets before it carries.
    private const float SpanDamping = 0.4f; // Of critical damping.
    private const float MostSpanLoad = 4f; // Times what the beam carries at rest: no blow throws it up.
    private const float SpanHold = 0.25f; // Share of the slip it stops in a step, up to its grip.

    private WheelShape? _spanShape;
    private float[] _spanLoads = []; // Per wheel, the front one of a beam: what its track bears on between them, N.

    /// <summary>What the track over that beam bears on between its wheels, N; 0 without one.</summary>
    /// <param name="wheel">The front one.</param>
    public float SpanLoad(int wheel) => _spanLoads.Length > 0 ? _spanLoads[wheel] : 0f;

    private void SetUpBogies(PhysicsWorld world)
    {
        if (Definition.BogieTracks is { } worn)
        {
            _spanShape = world.CreateWheelShape(SpanRadius, worn.Width * 0.5f);
            _spanLoads = new float[_layout.Length];
        }

        for (var a = 0; a < Definition.Axles.Length; a++)
        {
            BogieCount += IsFirstOfBogie(Definition, a) ? 1 : 0;
        }

        BogieTracks = Definition.BogieTracks != null ? new BogieTracks(Definition.BogieTracks) : null;
    }

    private void StepBogieTracks(float dt)
    {
        if (BogieTracks is not { Moving: true } tracks)
        {
            return;
        }

        _loadsChanged |= tracks.Step(dt);
        Body.Wake();
        Body.ResetSleepTimer();
    }

    private void UpdateTrackGrip()
    {
        if (Definition.BogieTracks is not { } tracks)
        {
            return;
        }

        for (var kind = 0; kind < _trackGrip.Length; kind++)
        {
            var (grip, rolling) = (SurfaceKind)kind switch
            {
                SurfaceKind.Hard => (tracks.HardGrip, 1f),
                SurfaceKind.Soil => (tracks.SoilGrip, SoilTrackRolling),
                SurfaceKind.Rock => (tracks.RockGrip, RockTrackRolling),
                _ => (tracks.SandGrip, SandTrackRolling),
            };
            var bare = _grip[kind];
            _trackGrip[kind] = bare with { Friction = bare.Friction * grip, RollingResistance = bare.RollingResistance + (tracks.Rolling * rolling) };
        }
    }

    private static bool IsFirstOfBogie(VehicleDefinition d, int axle) => d.Axles[axle].Suspension.Kind == SuspensionKind.WheelBogie && d.BogiePartner(axle) > axle;

    /// <summary>What stays put of the bogies of a frame: the case across it, and the two beams as they stand level. They rock too little to matter to what they meet.</summary>
    private static ColliderBox[] BogieBoxes(VehicleDefinition d, bool hinged)
    {
        var boxes = new List<ColliderBox>();
        for (var a = 0; a < d.Axles.Length; a++)
        {
            if (!IsFirstOfBogie(d, a) || d.IsHinged(a) != hinged)
            {
                continue;
            }

            var middle = BogieShape.Pivot(d, a);
            boxes.Add(new ColliderBox(middle, new Vector3(BogieShape.BeamOffset(d.Axles[a]), BogieShape.CaseRadius, BogieShape.CaseRadius)));
            for (var side = -1f; side <= 1f; side += 2f)
            {
                boxes.Add(new ColliderBox(middle with { X = side * BogieShape.BeamOffset(d.Axles[a]) }, BogieShape.BeamHalf(d, a)));
            }
        }

        return [.. boxes];
    }

    /// <summary>Tracks worn by one frame, as a box for their inertia: their weight, middle and size.</summary>
    private (float Mass, Vector3 Center, Vector3 Size) TracksOn(bool hinged)
    {
        var (mass, moment, low, high) = (0f, Vector3.Zero, float.MaxValue, float.MinValue);
        for (var a = 0; BogieTracks is { On: true } tracks && a < Definition.Axles.Length; a++)
        {
            if (IsFirstOfBogie(Definition, a) && Definition.IsHinged(a) == hinged)
            {
                var middle = BogieShape.Pivot(Definition, a);
                var half = (Definition.BogieSpan(a) * 0.5f) + Definition.Axles[a].Wheel.Radius;
                mass += tracks.Definition.PairMass;
                moment += middle * tracks.Definition.PairMass;
                (low, high) = (MathF.Min(low, middle.Z - half), MathF.Max(high, middle.Z + half));
            }
        }

        return mass > 0f ? (mass, moment / mass, new Vector3(Definition.OverallWidth, 2f * Definition.Axles[0].Wheel.Radius, high - low)) : default;
    }

    /// <summary>Resolves the four wheels of a bogie from its first axle: each beam rocks about its middle, which the frame rests on, and shares its load evenly until it is on a stop.</summary>
    /// <returns>Wheels in contact.</returns>
    private int SolveWheelBogie(PhysicsWorld world, int first, Vector3 position, Quaternion rotation, Vector3 up, float dt)
    {
        var s = _suspensions[first];
        var span = Definition.BogieSpan(first);
        var touching = 0;
        for (var i = first * 2; i < (first * 2) + 2; i++)
        {
            ref var front = ref _wheels[i];
            ref var rear = ref _wheels[i + 2];
            HangSwing(s, span, ref front, ref rear, dt, out var hangFront, out var hangRear);
            var ahead = front.InContact ? front.Compression : hangFront;
            var behind = rear.InContact ? rear.Compression : hangRear;
            front.Compression = Math.Clamp(ahead, _layout[i].MinCompression, s.Travel);
            rear.Compression = Math.Clamp(behind, _layout[i].MinCompression, s.Travel);
            var middle = (ahead + behind) * 0.5f;
            var forceFront = SpringStep(ref front, s, middle, middle, dt);
            var forceRear = SpringStep(ref rear, s, middle, middle, dt);
            var total = forceFront + forceRear;
            if (front.InContact || rear.InContact)
            {
                var stop = Suspension.SwingStop(_swingStopped[i], _swingHold[i], 1f, front.InContact, rear.InContact);
                stop = Suspension.BeamAntiRoll(stop, total, forceFront - forceRear, 1f);
                forceFront += stop;
                forceRear -= stop;
            }

            var body = BodyOf(first);
            var height = _layout[i].Mount.Y - s.Travel + middle;
            ApplyUp(body, position, rotation, up, _layout[i].Mount with { Y = height }, forceFront);
            ApplyUp(body, position, rotation, up, _layout[i + 2].Mount with { Y = height }, forceRear);
            front.Load = front.InContact ? rear.InContact ? Math.Clamp(forceFront, 0f, total) : total : 0f;
            rear.Load = rear.InContact ? total - front.Load : 0f;
            front.Relief = rear.Relief = 0f;
            front.Camber = rear.Camber = 0f;
            SettleHub(ref front, s, dt);
            SettleHub(ref rear, s, dt);
            touching += (front.InContact ? 1 : 0) + (rear.InContact ? 1 : 0);
            if (RollsOnTracks(first))
            {
                CarrySpan(world, i, height, position, rotation, up, dt);
            }
            else if (_spanLoads.Length > 0)
            {
                _spanLoads[i] = 0f;
            }
        }

        return touching;
    }

    /// <summary>
    /// What stands between the two wheels of a beam bears on its track, stretched from the bottom of one to that of the other. It gives as a tire does, holds the beam up by
    /// its middle, and rubs what it lies on: driven, it pulls the vehicle over.
    /// </summary>
    /// <param name="i">The front wheel.</param>
    /// <param name="height">Of the middle of the beam, in the space of its frame.</param>
    private void CarrySpan(PhysicsWorld world, int i, float height, Vector3 position, Quaternion rotation, Vector3 up, float dt)
    {
        ref var front = ref _wheels[i];
        ref var rear = ref _wheels[i + 2];
        ref readonly var layout = ref _layout[i];
        _spanLoads[i] = 0f;
        var wheel = _axles[layout.Axle].Wheel;
        var middle = position + Vector3.Transform(new Vector3(layout.Mount.X, height, -Definition.SupportForward(layout.Axle)), rotation);
        var below = wheel.Radius + TrackLift(layout.Axle) - ((front.TireDeflection + rear.TireDeflection) * 0.5f); // From there to the track.
        var from = middle + (up * (SpanRadius - below + SpanReach));
        world.CastWheel(Scope, _spanShape!, from, rotation, -up * SpanReach, up, MinContactUp, float.MaxValue, out var hits);
        if (hits.Support is not { } met)
        {
            return;
        }

        var body = BodyOf(layout.Axle);
        var stands = (SpanReach * (1f - met.Fraction)) + (met.Penetration / MathF.Max(Vector3.Dot(met.Normal, up), MinContactUp)) - SpanSlack;
        if (stands <= 0f)
        {
            return;
        }

        var velocity = VelocityOver(body, met.Platform, met.Point);
        var share = 2f * MathF.Max(layout.StaticLoad, 1f) / Gravity; // The mass on the beam, about.
        var damping = 2f * SpanDamping * MathF.Sqrt(layout.TireRate * share);
        var load = Math.Clamp((layout.TireRate * stands) - (damping * Vector3.Dot(velocity, up)), 0f, MostSpanLoad * share * Gravity);
        if (load <= 0f)
        {
            return;
        }

        _spanLoads[i] = load;
        var heading = Vector3.Transform(-Vector3.UnitZ, rotation);
        var along = Vector3.Normalize(heading - (met.Normal * Vector3.Dot(heading, met.Normal)));
        var across = Vector3.Cross(along, met.Normal);
        var run = (front.AngularVelocity + rear.AngularVelocity) * 0.5f * wheel.Radius;
        var grip = _trackGrip[(int)met.Surface].Friction * load;
        var hold = SpanHold * share / dt;
        var pull = new Vector2((run - Vector3.Dot(velocity, along)) * hold, -Vector3.Dot(velocity, across) * hold);
        pull *= MathF.Min(grip / MathF.Max(pull.Length(), 1e-3f), 1f);
        var force = (up * load) + (along * pull.X) + (across * pull.Y);
        body.AddForce(force, met.Point);
        PushPlatform(met.Platform, -force, met.Point);
        var slowed = pull.X * wheel.Radius * dt / (2f * (wheel.Inertia + (Definition.BogieTracks!.PairMass * 0.25f * wheel.Radius * wheel.Radius)));
        front.AngularVelocity -= slowed; // The transmission makes up for it at once.
        rear.AngularVelocity -= slowed;
    }
}
