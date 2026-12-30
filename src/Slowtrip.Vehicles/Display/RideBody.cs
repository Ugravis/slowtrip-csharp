using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Display;

/// <summary>One of those on a <see cref="BlueprintRide"/> or a <see cref="CycleRide"/>, for show: its parts where its body and its wheels take them. Allocates only when created.</summary>
public sealed class RideBody
{
    private const float Rad = MathF.PI / 180f;
    private const float Stagger = 0.62f; // Share of the gathering between the first part and the last.

    private readonly Matrix4x4[] _parts;
    private readonly Matrix4x4[] _axles;
    private readonly Vector3 _steeringAxis; // Of the steering wheel, towards the driver.

    internal RideBody(VehicleBlueprint blueprint)
    {
        Blueprint = blueprint;
        Lifts = new float[blueprint.Wheels.Length];
        _parts = new Matrix4x4[blueprint.Parts.Length];
        _axles = new Matrix4x4[Lifts.Length / 2];
        _steeringAxis = Vector3.TransformNormal(Vector3.UnitZ, SteeringGrip.WheelToVehicle(blueprint.Definition.Driver));
    }

    public VehicleBlueprint Blueprint { get; }

    /// <summary>Rest to now, in the space of the vehicle driven.</summary>
    public Matrix4x4 Body { get; private set; } = Matrix4x4.Identity;

    /// <summary>What each part undergoes on top of its own turning and of <see cref="Motion"/>, in the order of the blueprint's.</summary>
    public ReadOnlySpan<Matrix4x4> Parts => _parts;

    /// <summary>What stands open, up or down.</summary>
    public BlueprintMotion Motion { get; internal set; }

    /// <summary>Turned by the wheels, rad.</summary>
    public float WheelAngle { get; internal set; }

    /// <summary>Per wheel: up from where it stands at rest under the body, m.</summary>
    internal float[] Lifts { get; }

    /// <summary>Places the body and every part.</summary>
    /// <param name="gathered">0 its parts are scattered, 1 it is whole.</param>
    /// <param name="steering">-1 full left to 1 full right.</param>
    /// <param name="drum">Turned by the drum of its front winch, rad.</param>
    internal void Arrange(in Matrix4x4 body, float gathered, float steering = 0f, float drum = 0f)
    {
        Body = body;
        var d = Blueprint.Definition;
        for (var a = 0; a < _axles.Length; a++)
        {
            var share = d.Axles[a].Suspension.IsBeam ? 1f : 0.5f; // Arms: half way between the body and the wheels.
            var hub = Blueprint.Wheels[a * 2].Center with { X = 0f };
            var tilt = MathF.Atan2(Lifts[(a * 2) + 1] - Lifts[a * 2], d.Axles[a].Track);
            _axles[a] = Matrix4x4.CreateTranslation(-hub) * Matrix4x4.CreateRotationZ(tilt * share) * Matrix4x4.CreateTranslation(hub + new Vector3(0f, Middle(a) * share, 0f));
        }

        for (var i = 0; i < _parts.Length; i++)
        {
            ref readonly var part = ref Blueprint.Parts[i];
            var folded = d.Articulation is { } hinge ? Blueprint.Folded(part, steering * hinge.Most) : Matrix4x4.Identity;
            _parts[i] = Scatter(part, i, gathered) * Articulate(part, steering, drum) * folded * Body;
        }
    }

    /// <summary>For a ride that places its parts itself, one by one.</summary>
    internal void Set(in Matrix4x4 body) => Body = body;

    internal void Place(int part, in Matrix4x4 world) => _parts[part] = world;

    private float Middle(int axle) => (Lifts[axle * 2] + Lifts[(axle * 2) + 1]) * 0.5f;

    /// <summary>Where the suspension takes a part, seen from the body.</summary>
    private Matrix4x4 Articulate(in BlueprintPart part, float steering, float drum)
    {
        var d = Blueprint.Definition;
        switch (part.Kind)
        {
            case BlueprintPartKind.Track when d.BogieTracks != null:
                var first = Blueprint.BogieAxle(part.Index);
                var side = part.Index % 2;
                return Matrix4x4.CreateTranslation(0f, (Lifts[(first * 2) + side] + Lifts[(d.BogiePartner(first) * 2) + side]) * 0.5f, 0f);
            case BlueprintPartKind.Track:
                return Belt(part.Index);
            case BlueprintPartKind.Wheel or BlueprintPartKind.TrackWheel when d.Tracks != null:
                return Belt(part.Index % 2);
            case BlueprintPartKind.Suspension when d.Tracks != null:
                return Matrix4x4.CreateTranslation(0f, Middle(part.Index) * 0.5f, 0f);
            case BlueprintPartKind.Wheel or BlueprintPartKind.Tire:
                var axle = d.Axles[part.Index / 2];
                var follow = axle.Suspension.IsBeam ? _axles[part.Index / 2] : Matrix4x4.CreateTranslation(0f, Lifts[part.Index], 0f);
                var turn = axle.RearSteer ? -steering : steering; // Against the front ones, to turn short.
                return axle.MaxSteer > 0f ? Matrix4x4.CreateRotationY(-turn * axle.MaxSteer * Rad, part.Center) * follow : follow;
            case BlueprintPartKind.SteeringWheel:
                return Matrix4x4.CreateTranslation(-part.Center) * Matrix4x4.CreateFromAxisAngle(_steeringAxis, -steering * d.Driver.Wheel.LockAngle * Rad)
                    * Matrix4x4.CreateTranslation(part.Center);
            case BlueprintPartKind.HalfShaft when d.Axles[part.Index / 2].Suspension.Kind == SuspensionKind.WheelBogie: // In a case bolted to the frame.
                return Matrix4x4.Identity;
            case BlueprintPartKind.HalfShaft:
                if (d.Axles[part.Index / 2].Suspension.IsBeam)
                {
                    return _axles[part.Index / 2];
                }

                var shaft = Blueprint.Shafts[Blueprint.Layout.HalfShaft(part.Index)];
                var (inner, outer) = MathF.Abs(shaft.Start.X) < MathF.Abs(shaft.End.X) ? (shaft.Start, shaft.End) : (shaft.End, shaft.Start);
                return Matrix4x4.CreateRotationZ(MathF.Atan(Lifts[part.Index] / (outer.X - inner.X)), inner);
            case BlueprintPartKind.Suspension when d.Axles[part.Index].Suspension.Kind == SuspensionKind.WheelBogie: // Both beams are one part: they rock by the mean of theirs.
                var beam = d.BogiePartner(part.Index);
                return Matrix4x4.CreateRotationX(MathF.Atan2(Middle(part.Index) - Middle(beam), d.BogieSpan(part.Index)), part.Center);
            case BlueprintPartKind.AxleBeam or BlueprintPartKind.Suspension:
                return _axles[part.Index];
            case BlueprintPartKind.Differential:
                return d.Axles[part.Index].Suspension.IsBeam ? _axles[part.Index] : Matrix4x4.Identity;
            case BlueprintPartKind.Winch when d.Winches[part.Index].Side == VehicleSide.Front:
                return Matrix4x4.CreateRotationX(drum, part.Center);
            case BlueprintPartKind.Propshaft when part.Index < d.Axles.Length:
                return Follow(Blueprint.Shafts[part.Index], part.Index);
            default:
                return Matrix4x4.Identity;
        }
    }

    /// <summary>A belt is drawn in one piece: it and its road wheels follow the ground together, from the first of them to the last.</summary>
    private Matrix4x4 Belt(int side)
    {
        var wheels = Blueprint.Wheels;
        var (front, rear) = (wheels[side].Center, wheels[^(2 - side)].Center);
        var (up, down) = (Lifts[side], Lifts[^(2 - side)]);
        return Matrix4x4.CreateRotationX(MathF.Atan2(up - down, rear.Z - front.Z), (front + rear) * 0.5f) * Matrix4x4.CreateTranslation(0f, (up + down) * 0.5f, 0f);
    }

    /// <summary>A propshaft between what drives it and its axle, each at its height.</summary>
    private Matrix4x4 Follow(in ShaftPose shaft, int axle)
    {
        var source = Blueprint.Layout.SourceOf(axle);
        var near = source >= 0 ? BeamHeight(source) : 0f;
        var far = BeamHeight(axle);
        var target = Blueprint.Layout.Differential(axle, Blueprint.Wheels);
        var (from, to) = Vector3.DistanceSquared(shaft.End, target) < Vector3.DistanceSquared(shaft.Start, target) ? (shaft.Start, shaft.End) : (shaft.End, shaft.Start);
        return Matrix4x4.CreateRotationX(MathF.Atan(-(far - near) / (to.Z - from.Z)), from) * Matrix4x4.CreateTranslation(0f, near, 0f);
    }

    private float BeamHeight(int axle) => Blueprint.Definition.Axles[axle].Suspension.IsBeam ? Middle(axle) : 0f;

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
        var share = (gathered - (turn * Stagger)) / (1f - Stagger);
        if (share >= 1f)
        {
            return Matrix4x4.Identity;
        }

        var away = share >= 0f ? MathF.Pow(1f - share, 3f) : 1f - (3f * share); // Before its turn it is already on its way, as fast: nothing hangs in the air.
        var angle = index * 2.4f; // Golden angle: every part comes from its own side.
        var size = Blueprint.Size.Z;
        var from = new Vector3(MathF.Cos(angle) * size * 1.6f, size * (0.5f + (0.4f * MathF.Sin(index * 1.7f))), size * (1.6f + MathF.Sin(angle)));
        var axis = Vector3.Normalize(new Vector3(MathF.Sin(index), 1f, MathF.Cos(index * 1.3f)));
        return Matrix4x4.CreateTranslation(-part.Center) * Matrix4x4.CreateFromAxisAngle(axis, away * 5f) * Matrix4x4.CreateTranslation(part.Center + (from * away));
    }
}
