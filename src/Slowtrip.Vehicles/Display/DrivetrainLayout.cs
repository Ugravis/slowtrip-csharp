using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Display;

/// <summary>An upright box fixed to the body, in vehicle space.</summary>
public readonly record struct PartBox(Vector3 Center, Vector3 HalfExtents)
{
    public Vector3 Min => Center - HalfExtents;

    public Vector3 Max => Center + HalfExtents;
}

/// <summary>One turning shaft, in vehicle space, between its two joints. <see cref="Radius"/> 0: the vehicle has none in this place.</summary>
public struct ShaftPose
{
    public Vector3 Start;
    public Vector3 End;
    public float Radius;

    /// <summary>It comes out of a differential at that end: a pinion housing reaches it there.</summary>
    public bool PinionAtStart;
    public bool PinionAtEnd;
}

/// <summary>
/// Where the parts between the engine and the wheels are: looks only. Worked out from the engine and the axles:
/// <list type="bullet">
/// <item>Longitudinal: gearbox bolted behind the engine, on the crankshaft's line. If an axle ahead of it can be
/// driven, a transfer case behind brings the drive down and sends it both ways. A propshaft goes to the nearest
/// axle on each side, and from each axle to the next: tandems are driven through their first axle.</item>
/// <item>Rear: the same the other way round, the gearbox ahead of the engine, always with a transfer case.</item>
/// <item>Hydrostatic, on wheels: the same with the pump and the motor for a gearbox, always with a transfer case.</item>
/// <item>Transverse: gearbox at the engine's left end, on the axle; no propshaft.</item>
/// <item>Mid: gearbox behind the axle, a clutch shaft from the engine passing under the differential.</item>
/// </list>
/// Shafts are numbered: the propshaft of each axle, then the half-shaft of each wheel (independent axles only, a
/// beam hides its own, and so does the case of a wheel bogie), then the shaft into the transfer case or the transaxle, then, on an articulated vehicle, the one to the double joint on
/// the axis of its hinge, from which the propshaft of the first axle on the other side goes on. Each shaft is in the space of the frame it is on (<see cref="IsHinged"/>). Built once per vehicle model.
/// </summary>
public sealed class DrivetrainLayout
{
    /// <summary>Height of the crankshaft in the engine, as a share of its height.</summary>
    private const float CrankHeight = 0.3f;

    // Stepped sump: shallow over the front axle, deep behind it.
    private const float ShallowLength = 0.6f; // Share of the engine's length, from its front.
    private const float SumpStep = 0.15f; // Share of its height.
    private const float SumpWidth = 0.7f;

    private const float InputShaftLength = 0.15f; // Gearbox to transfer case.
    private const float PropshaftRadius = 0.035f; // For a wheel of a car or a pickup, as are the ones below.
    internal const float HalfShaftRadius = 0.025f;
    private const float PinionLength = 0.07f; // Off the differential's ball.

    /// <summary>The shaft between the axles of a bogie runs this far below them: clear of the tube its springs pivot on.</summary>
    private const float ThroughShaftDrop = 0.1f;

    private const float FanGap = 0.05f; // From the radiator to the middle of the fan.
    private const float FanHalfDepth = 0.03f;

    private const float Gap = 0.015f; // Between parts that only just miss each other.
    private const int NoSource = -2;
    private const int FromGearbox = -1; // Or from the transfer case.

    private readonly VehicleDefinition _definition;
    private readonly int[] _sources; // Per axle: the axle its propshaft comes from, or one of the two above.
    private readonly Vector3 _frontOutput;
    private readonly Vector3 _rearOutput;
    private readonly ShaftPose _input;

    public DrivetrainLayout(VehicleDefinition definition)
    {
        _definition = definition;
        _sources = new int[definition.Axles.Length];
        Array.Fill(_sources, NoSource);
        var block = definition.Engine.Block;
        Engine = new PartBox(block.Position, block.HalfExtents);
        var radiator = definition.Engine.Radiator;
        var fan = MathF.Min(radiator.HalfExtents.X, radiator.HalfExtents.Y) * 0.9f;
        var towardsEngine = definition.Engine.Layout == EngineLayout.Rear ? -1f : 1f;
        Fan = new PartBox(radiator.Position + new Vector3(0f, 0f, towardsEngine * (radiator.HalfExtents.Z + FanGap)), new Vector3(fan, fan, FanHalfDepth));
        var crank = Engine.Min.Y + (block.Thickness * CrankHeight);
        switch (definition.Engine.Layout)
        {
            case EngineLayout.Transverse:
                Gearbox = TransverseGearbox();
                break;
            case EngineLayout.Mid:
                Gearbox = MidGearbox(crank, out _input);
                break;
            case EngineLayout.Rear:
                Gearbox = new PartBox(
                    new Vector3(block.Offset, crank, Engine.Min.Z - (block.Length * 0.3f)),
                    new Vector3(block.Width * 0.25f, block.Thickness * 0.25f, block.Length * 0.3f));
                TransferCase = Transfer(crank, Gearbox.Min.Z, -1f, out _input, out _frontOutput, out _rearOutput);
                Chain();
                Sump = StepSump(block);
                break;
            default:
                Gearbox = new PartBox(
                    new Vector3(block.Offset, crank, Engine.Max.Z + (block.Length * 0.3f)),
                    new Vector3(block.Width * 0.25f, block.Thickness * 0.25f, block.Length * 0.3f));
                _frontOutput = _rearOutput = new Vector3(0f, crank, Gearbox.Max.Z);
                if (DrivenAhead(Gearbox.Max.Z) || (definition.Powertrain.Hydrostatic != null && definition.Tracks == null))
                {
                    TransferCase = Transfer(crank, Gearbox.Max.Z, 1f, out _input, out _frontOutput, out _rearOutput);
                }

                Chain();
                Sump = definition.Tracks == null ? StepSump(block) : null; // No axle to go over.
                break;
        }

        Tracks = definition.Tracks != null ? new TrackDrivetrain(definition, this) : null;
    }

    /// <summary>What drives the belts, on tracks; null for a vehicle on wheels, whose shafts are below.</summary>
    public TrackDrivetrain? Tracks { get; }

    /// <summary>The engine down to its shallow sump.</summary>
    public PartBox Engine { get; private set; }

    /// <summary>The deep part of the sump, under the engine's rear; longitudinal engines only.</summary>
    public PartBox? Sump { get; }

    /// <summary>Behind the radiator, drawing the air through it; turns about its length.</summary>
    public PartBox Fan { get; }

    public PartBox Gearbox { get; }

    public PartBox? TransferCase { get; }

    public int ShaftCount => InputShaft + (_definition.Articulation != null ? 2 : 1);

    /// <summary>Index of the shaft into the transfer case, or into the transaxle.</summary>
    public int InputShaft => _definition.Axles.Length * 3;

    /// <summary>Index of the shaft to the joint on the hinge of an articulated vehicle; -1 for others.</summary>
    public int HingeShaft => _definition.Articulation != null ? InputShaft + 1 : -1;

    /// <summary>Most a vehicle has.</summary>
    public static int ShaftCountFor(int axles) => (axles * 3) + 2;

    /// <summary>Index of a wheel's half-shaft.</summary>
    public int HalfShaft(int wheel) => _definition.Axles.Length + wheel;

    /// <summary>Axle a shaft goes to, -1 for the input shaft.</summary>
    public int AxleOf(int shaft)
    {
        var axles = _definition.Axles.Length;
        return shaft < axles ? shaft : shaft == InputShaft ? -1 : shaft == HingeShaft ? HingeAxle() : (shaft - axles) / 2;
    }

    /// <summary>Axle whose differential feeds the propshaft of <paramref name="axle"/>; negative: none, it comes from the gearbox or the transfer case.</summary>
    public int SourceOf(int axle) => _sources[axle];

    /// <summary>Axle whose wheels a shaft turns with: its own when driven, else the first driven one it feeds further along; -1 when it carries no power. Not for the input shaft.</summary>
    public int TurnsWith(int shaft, bool fourWheel)
    {
        var own = AxleOf(shaft);
        if (own < 0 || Drives(own))
        {
            return own;
        }

        for (var a = 0; a < _sources.Length && (shaft < _sources.Length || shaft == HingeShaft); a++)
        {
            for (var from = a; Drives(a) && from >= 0; from = _sources[from])
            {
                if (from == own)
                {
                    return a;
                }
            }
        }

        return -1;

        bool Drives(int axle) => _definition.Axles[axle].Driven || (fourWheel && _definition.Driveline.FourWheelDrive);
    }

    /// <summary>The shaft is on the hinged frame of an articulated vehicle, engine or not.</summary>
    public bool IsHinged(int shaft) => _definition.Articulation != null && (shaft == InputShaft ? _definition.EngineHinged
        : shaft == HingeShaft ? HingeAxle() is >= 0 and var axle && !_definition.IsHinged(axle)
        : _definition.IsHinged(AxleOf(shaft)));

    /// <summary>Radius of the differential of a wheel bogie.</summary>
    public const float BogieDifferentialRadius = 0.2f;

    /// <summary>Radius of an axle's differential.</summary>
    public float DifferentialRadius(int axle) => IsBogie(axle) ? BogieDifferentialRadius : _definition.Axles[axle].Suspension.IsBeam
        ? UnderbodyPart.DifferentialRadius * Scale(axle)
        : UnderbodyPart.FrameDifferentialRadius;

    private bool IsBogie(int axle) => _definition.Axles[axle].Suspension.Kind == SuspensionKind.WheelBogie;

    /// <summary>Centre of an axle's differential with its wheels at <paramref name="wheels"/>: on the beam, or hung from the frame.</summary>
    public Vector3 Differential(int axle, ReadOnlySpan<WheelPose> wheels)
    {
        if (IsBogie(axle))
        {
            return BogieShape.Pivot(_definition, axle);
        }

        ref readonly var left = ref wheels[axle * 2];
        return _definition.Axles[axle].Suspension.IsBeam
            ? (left.Center + wheels[(axle * 2) + 1].Center) * 0.5f
            : FrameDifferential(axle);
    }

    /// <summary>Every shaft with the wheels at <paramref name="wheels"/>; <paramref name="shafts"/> holds <see cref="ShaftCount"/>.</summary>
    public void Place(ReadOnlySpan<WheelPose> wheels, Span<ShaftPose> shafts)
    {
        shafts[..ShaftCount].Clear();
        var axles = _definition.Axles;
        for (var a = 0; a < axles.Length; a++)
        {
            if (!_definition.HasDifferential(a))
            {
                continue;
            }

            var center = Differential(a, wheels);
            if (_sources[a] != NoSource)
            {
                shafts[a] = Propshaft(a, center, wheels);
            }

            if (axles[a].Suspension.IsBeam || IsBogie(a))
            {
                continue;
            }

            for (var side = 0; side < 2; side++)
            {
                var wheel = (a * 2) + side;
                var hub = wheels[wheel].Center;
                hub.X -= MathF.CopySign(axles[a].Wheel.Width * 0.5f, hub.X); // Inner face of the wheel.
                shafts[HalfShaft(wheel)] = new ShaftPose
                {
                    Start = center + (Vector3.Normalize(hub - center) * DifferentialRadius(a) * 0.9f),
                    End = hub,
                    Radius = HalfShaftRadius,
                };
            }
        }

        shafts[InputShaft] = _input;
        if (HingeShaft >= 0 && HingeAxle() is >= 0 and var hinged)
        {
            var center = Differential(hinged, wheels);
            var source = _sources[hinged];
            var start = source == FromGearbox ? Output(center) : Differential(source, wheels);
            var end = HingeJoint(center);
            start += source == FromGearbox ? Vector3.Zero : Vector3.Normalize(end - start) * Reach(source);
            shafts[HingeShaft] = new ShaftPose { Start = start, End = end, Radius = PropshaftRadius * Scale(hinged), PinionAtStart = source != FromGearbox };
        }
    }

    /// <summary>The axle fed through the hinge, -1 for none.</summary>
    private int HingeAxle()
    {
        for (var a = 0; a < _sources.Length; a++)
        {
            if (CrossesHinge(a))
            {
                return a;
            }
        }

        return -1;
    }

    /// <summary>What feeds the axle is on the other frame.</summary>
    private bool CrossesHinge(int axle) => _definition.Articulation != null && _sources[axle] != NoSource
        && (_sources[axle] == FromGearbox ? _definition.EngineHinged : _definition.IsHinged(_sources[axle])) != _definition.IsHinged(axle);

    private Vector3 Output(Vector3 towards) => towards.Z < _frontOutput.Z ? _frontOutput : _rearOutput;

    /// <summary>On the axis of the hinge: the drive goes through whatever the angle.</summary>
    private Vector3 HingeJoint(Vector3 towards) => _definition.Articulation is { MaxRoll: > 0f } rolls ? rolls.RollPivot // Where it stays put however the frames roll.
        : _definition.Articulation!.Pivot with { Y = Output(towards).Y };

    /// <summary>A transfer case past the gearbox, and the shaft into it.</summary>
    /// <param name="from">Z of the end of the gearbox.</param>
    /// <param name="way">1 behind it, -1 ahead.</param>
    private PartBox Transfer(float crank, float from, float way, out ShaftPose input, out Vector3 front, out Vector3 rear)
    {
        var scale = _definition.Engine.Block.Width / 0.6f;
        var drop = _definition.Engine.TransferDrop;
        var half = new Vector3(0.16f * scale, (drop * 0.5f) + (0.1f * scale), 0.13f * scale);
        var center = new Vector3(0f, crank - (drop * 0.5f), from + (way * (InputShaftLength + half.Z)));
        input = new ShaftPose
        {
            Start = new Vector3(0f, crank, from),
            End = new Vector3(0f, crank, center.Z - (way * half.Z)),
            Radius = PropshaftRadius * 1.3f * Scale(0),
        };
        front = new Vector3(0f, crank - drop, center.Z - half.Z);
        rear = front with { Z = center.Z + half.Z };
        return new PartBox(center, half);
    }

    private ShaftPose Propshaft(int axle, Vector3 center, ReadOnlySpan<WheelPose> wheels)
    {
        var source = _sources[axle];
        var end = center;
        Vector3 start;
        var crosses = CrossesHinge(axle);
        if (crosses)
        {
            start = HingeJoint(center);
        }
        else if (source == FromGearbox)
        {
            start = center.Z < _frontOutput.Z ? _frontOutput : _rearOutput;
        }
        else
        {
            start = Differential(source, wheels);
            if (_definition.BogiePartner(axle) == source)
            {
                start.Y -= ThroughShaftDrop;
                end.Y -= ThroughShaftDrop;
            }
        }

        var direction = Vector3.Normalize(end - start);
        end -= direction * Reach(axle);
        if (source != FromGearbox && !crosses)
        {
            start += direction * Reach(source);
        }

        return new ShaftPose
        {
            Start = start,
            End = end,
            Radius = PropshaftRadius * Scale(axle),
            PinionAtStart = source != FromGearbox && !crosses,
            PinionAtEnd = true,
        };
    }

    /// <summary>From the centre of an axle's differential to the joint of its propshaft.</summary>
    private float Reach(int axle) => DifferentialRadius(axle) + (PinionLength * Scale(axle));

    private float Scale(int axle) => UnderbodyPart.Scale(_definition.Axles[axle].Wheel);

    private Vector3 FrameDifferential(int axle) =>
        new(0f, _definition.Axles[axle].Wheel.Radius + UnderbodyPart.FrameDifferentialLift, -_definition.Axles[axle].Forward);

    private bool DrivenAhead(float z)
    {
        for (var a = 0; a < _definition.Axles.Length; a++)
        {
            if (_definition.HasDifferential(a) && -_definition.SupportForward(a) < z)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Feeds the nearest driven axle on each side from the gearbox, the next ones through the one before.</summary>
    private void Chain()
    {
        var axles = _definition.Axles; // Front to rear.
        var previous = FromGearbox;
        for (var a = 0; a < axles.Length; a++)
        {
            if (_definition.HasDifferential(a) && -_definition.SupportForward(a) > _rearOutput.Z) // Where the differential is: on a bogie, between its axles.
            {
                _sources[a] = previous;
                previous = a;
            }
        }

        previous = FromGearbox;
        for (var a = axles.Length - 1; a >= 0; a--)
        {
            if (_definition.HasDifferential(a) && -_definition.SupportForward(a) <= _rearOutput.Z)
            {
                _sources[a] = previous;
                previous = a;
            }
        }
    }

    private int FirstDriven() => Math.Max(0, Array.FindIndex(_definition.Axles, a => a.Driven));

    private PartBox TransverseGearbox()
    {
        var half = new Vector3(0.125f, 0.15f, 0.2f);
        var differential = FrameDifferential(FirstDriven());
        return new PartBox(new Vector3(Engine.Min.X - half.X, differential.Y + 0.05f, differential.Z - 0.125f), half);
    }

    private PartBox MidGearbox(float crank, out ShaftPose clutchShaft)
    {
        var axle = FirstDriven();
        var differential = FrameDifferential(axle);
        var radius = DifferentialRadius(axle);
        var half = new Vector3(0.15f, 0.15f, 0.2f);
        var center = new Vector3(0f, differential.Y - 0.045f, differential.Z + radius + Gap + half.Z);
        var y = MathF.Min(crank, differential.Y - radius - PropshaftRadius - Gap);
        clutchShaft = new ShaftPose
        {
            Start = new Vector3(0f, y, Engine.Max.Z),
            End = new Vector3(0f, y, center.Z - half.Z),
            Radius = PropshaftRadius,
        };
        return new PartBox(center, half);
    }

    /// <summary>Takes the step out of the engine's box, and returns the deep part.</summary>
    private PartBox StepSump(PartBoxDefinition block)
    {
        var step = block.Thickness * SumpStep;
        var whole = Engine;
        Engine = new PartBox(whole.Center + new Vector3(0f, step * 0.5f, 0f), whole.HalfExtents - new Vector3(0f, step * 0.5f, 0f));
        var length = block.Length * (1f - ShallowLength);
        return new PartBox(
            new Vector3(whole.Center.X, whole.Min.Y + (step * 0.5f), whole.Max.Z - (length * 0.5f)),
            new Vector3(whole.HalfExtents.X * SumpWidth, step * 0.5f, length * 0.5f));
    }
}
