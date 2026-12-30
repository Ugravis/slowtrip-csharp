using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Interiors;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Display;

/// <summary>What a blueprint shows or hides together.</summary>
public enum BlueprintLayer
{
    Body,
    Frame,
    Engine,
    Drivetrain,
    RunningGear,
    Storage,
    Equipment,
    Balance,

    /// <summary>What a vehicle is fitted out with to live in: last, as few have any.</summary>
    Furnishing,
}

public enum BlueprintPartKind
{
    Body,
    Cab,
    Frame,
    EngineBay,
    Engine,
    Radiator,
    Fan,
    Battery,
    Exhaust,
    Gearbox,
    TransferCase,
    InputShaft,
    Propshaft,
    HalfShaft,
    Differential,
    AxleBeam,
    Suspension,
    Wheel,
    Tire,
    FuelTank,
    FuelFiller,
    Cargo,
    Headlamps,
    TailLamps,
    Winch,
    TowPoint,
    Seat,
    SteeringWheel,
    CenterOfMass,
    Door,

    /// <summary>What a vehicle tows with.</summary>
    Hitch,

    /// <summary>What a trailer is towed by.</summary>
    Coupler,
    Drawbar,

    /// <summary>What a trailer stands on alone: the first one is what moves, the second what it slides in, the third the stands of a floor.</summary>
    LandingLegs,

    /// <summary>Floor of a trailer that carries vehicles.</summary>
    Deck,
    Ramp,

    /// <summary>Of a bicycle, like the next three: its fork...</summary>
    Fork,

    /// <summary>...with its stem...</summary>
    Handlebar,

    /// <summary>...with the chainring and the pedals...</summary>
    Cranks,

    /// <summary>...with the cassette.</summary>
    Chain,

    /// <summary>A belt and the frame of its rollers: 0 the left one, 1 the right one.</summary>
    Track,

    /// <summary>Of a vehicle on tracks, like the next five: its shafts, from the gearbox and to the sprockets...</summary>
    TrackShafts,

    /// <summary>...what turns it, between them...</summary>
    SteeringUnit,

    /// <summary>...the last reductions, in the sprockets...</summary>
    FinalDrives,

    /// <summary>...or the hydraulic motors...</summary>
    DriveMotors,

    /// <summary>...their hoses...</summary>
    Hoses,

    /// <summary>...and the tank of their oil.</summary>
    OilTank,

    /// <summary>What turns on its roof; a body on its undercarriage is no part of its own.</summary>
    Turret,

    /// <summary>A bed that tips...</summary>
    Tipper,

    /// <summary>...what raises it, or what folds an articulated vehicle: twice its place in the definition for a barrel, plus 1 for its rod...</summary>
    Ram,

    /// <summary>...and the gate at its rear end.</summary>
    Tailgate,

    /// <summary>A sprocket, an idler or a return roller: twice its place in <see cref="TrackPath.Circles"/>, plus 1 on the right.</summary>
    TrackWheel,

    /// <summary>The frame of an articulated vehicle that its cab is not on, with the hinge...</summary>
    HingedFrame,

    /// <summary>...and the bodywork on it.</summary>
    HingedBody,

    /// <summary>The first of what one lives in: nothing else after it.</summary>
    Bed,
    Kitchen,
    Shower,
    Table,
    Bench,
    Cabinet,
    Lamp,
}

/// <summary>One part of a blueprint, in vehicle space at ride height.</summary>
public readonly record struct BlueprintPart
{
    public required BlueprintPartKind Kind { get; init; }

    /// <summary>Which one of its kind: the axle of a propshaft, a differential, a beam or a suspension; the wheel of a half-shaft, a wheel or its tire; the leaf of a door (its door times <see cref="DoorShape.MaxLeaves"/>, plus the leaf); else its place in the definition.</summary>
    public int Index { get; init; }

    /// <summary>What it turns about, or its middle.</summary>
    public required Vector3 Center { get; init; }

    public required Vector3 HalfExtents { get; init; }

    /// <summary>Unit axis it turns about, zero for a part that does not.</summary>
    public Vector3 Axis { get; init; }

    /// <summary>Turns per turn of the wheels, as shown.</summary>
    public float Ratio { get; init; }

    /// <summary>How far it moves in the exploded view.</summary>
    public Vector3 Explode { get; init; }

    public BlueprintLayer Layer => LayerOf(Kind);

    public float Volume => 8f * HalfExtents.X * HalfExtents.Y * HalfExtents.Z;

    public static BlueprintLayer LayerOf(BlueprintPartKind kind) => kind switch
    {
        BlueprintPartKind.Body or BlueprintPartKind.Cab or BlueprintPartKind.Door or BlueprintPartKind.Tipper or BlueprintPartKind.Tailgate or BlueprintPartKind.HingedBody => BlueprintLayer.Body,
        BlueprintPartKind.Frame or BlueprintPartKind.Drawbar or BlueprintPartKind.HingedFrame => BlueprintLayer.Frame,
        BlueprintPartKind.EngineBay or BlueprintPartKind.Engine or BlueprintPartKind.Radiator or BlueprintPartKind.Fan or BlueprintPartKind.Battery or BlueprintPartKind.Exhaust => BlueprintLayer.Engine,
        BlueprintPartKind.Gearbox or BlueprintPartKind.TransferCase or BlueprintPartKind.InputShaft or BlueprintPartKind.Propshaft
            or BlueprintPartKind.HalfShaft or BlueprintPartKind.Differential or BlueprintPartKind.Cranks or BlueprintPartKind.Chain => BlueprintLayer.Drivetrain,
        >= BlueprintPartKind.TrackShafts and <= BlueprintPartKind.OilTank => BlueprintLayer.Drivetrain,
        BlueprintPartKind.AxleBeam or BlueprintPartKind.Suspension or BlueprintPartKind.Wheel or BlueprintPartKind.Tire or BlueprintPartKind.Fork or BlueprintPartKind.Track or BlueprintPartKind.TrackWheel => BlueprintLayer.RunningGear,
        BlueprintPartKind.FuelTank or BlueprintPartKind.FuelFiller or BlueprintPartKind.Cargo or BlueprintPartKind.Deck => BlueprintLayer.Storage,
        BlueprintPartKind.CenterOfMass => BlueprintLayer.Balance,
        >= BlueprintPartKind.Bed => BlueprintLayer.Furnishing,
        _ => BlueprintLayer.Equipment,
    };
}

/// <summary>
/// A vehicle model taken apart, for display: its parts, where each goes in an exploded view, its main dimensions.
/// Built once per model; everything but the constructor is allocation-free.
/// </summary>
public sealed partial class VehicleBlueprint
{
    public const int LayerCount = (int)BlueprintLayer.Furnishing + 1;
    public const int KindCount = (int)BlueprintPartKind.Lamp + 1;

    /// <summary>Of the ball that shows the centre of mass, m.</summary>
    public const float CenterOfMassRadius = 0.08f;

    /// <summary>Bit per <see cref="BlueprintPartKind"/>: all of them.</summary>
    public const ulong AllKinds = (1UL << KindCount) - 1;

    /// <summary>The engine turns the propshafts this many times faster at most as shown: faster, they would seem to turn backwards.</summary>
    private const float MaxShownRatio = 4f;

    private const float FanRatio = 3f; // Its six blades would seem to stop if much faster.

    private readonly BlueprintPart[] _parts;
    private readonly WheelPose[] _wheels;
    private readonly ShaftPose[] _shafts;
    private readonly int[] _counts = new int[KindCount];

    public VehicleBlueprint(VehicleDefinition definition)
    {
        Definition = definition;
        Layout = new DrivetrainLayout(definition);
        _wheels = new WheelPose[definition.WheelCount];
        for (var i = 0; i < _wheels.Length; i++)
        {
            _wheels[i].Center = TrackPath.RestCenter(definition, i);
        }

        _shafts = new ShaftPose[Layout.ShaftCount];
        Layout.Place(_wheels, _shafts);
        PlaceBeamShafts();
        _parts = definition.Cycle is { } bike ? BuildCycleParts(bike) : BuildParts();
        foreach (ref readonly var part in Parts)
        {
            _counts[(int)part.Kind]++;
            Kinds |= MaskOf(part.Kind);
        }

        var axles = definition.Axles;
        var width = definition.Chassis.Width;
        var clearance = definition.Tracks?.HullBottom ?? definition.Chassis.CollisionBottom;
        if (definition.Cycle?.Pedals is { } pedals)
        {
            clearance = MathF.Min(clearance, pedals.Crank.Height - pedals.Crank.RingRadius);
        }

        foreach (var box in (ReadOnlySpan<BodyBoxDefinition>)[.. definition.Chassis.Boxes, .. definition.Chassis.Undercarriage, .. definition.Articulation?.Boxes ?? []])
        {
            clearance = MathF.Min(clearance, box.Bottom);
        }

        var driven = 0;
        for (var a = 0; a < axles.Length; a++)
        {
            width = MathF.Max(width, axles[a].Track + (definition.Tracks?.BeltWidth ?? axles[a].Wheel.Width));
            var hasDifferential = definition.HasDifferential(a);
            driven += axles[a].Driven ? 2 : 0;
            var lowest = hasDifferential ? Layout.Differential(a, _wheels).Y - Layout.DifferentialRadius(a) : float.MaxValue;
            if (axles[a].Suspension.IsBeam)
            {
                lowest = MathF.Min(lowest, axles[a].Wheel.Radius - (UnderbodyPart.AxleRadius * UnderbodyPart.Scale(axles[a].Wheel)));
            }

            clearance = MathF.Min(clearance, lowest);
        }

        var height = definition.Chassis.OverallHeight;
        var cargo = definition.Cargo;
        Size = new Vector3(width, MathF.Max(MathF.Max(height, cargo.Top), MathF.Max(definition.Turret?.Top ?? 0f, definition.Tipper?.Bed.Top ?? 0f)), definition.OverallLength);
        Clearance = clearance;
        DrivenWheels = driven;
    }

    public VehicleDefinition Definition { get; }

    public DrivetrainLayout Layout { get; }

    public ReadOnlySpan<BlueprintPart> Parts => _parts;

    /// <summary>Bit per <see cref="BlueprintPartKind"/> it has.</summary>
    public ulong Kinds { get; }

    /// <summary>At ride height.</summary>
    public ReadOnlySpan<WheelPose> Wheels => _wheels;

    /// <summary>In <see cref="DrivetrainLayout"/>'s order, with those hidden in the beams.</summary>
    public ReadOnlySpan<ShaftPose> Shafts => _shafts;

    /// <summary>Overall width (over the tires if they stand out), height (goods included) and length (up to the coupler of a trailer).</summary>
    public Vector3 Size { get; }

    /// <summary>Middle of its length, on the ground.</summary>
    public Vector3 Middle => new(0f, 0f, -Definition.MiddleForward);

    /// <summary>Under the lowest of the body, the axles and the differentials.</summary>
    public float Clearance { get; }

    /// <summary>Wheels driven without four-wheel drive.</summary>
    public int DrivenWheels { get; }

    /// <summary>Wheels driven at most.</summary>
    public int MaxDrivenWheels => Definition.Driveline.FourWheelDrive ? Definition.WheelCount : DrivenWheels;

    public static ulong MaskOf(BlueprintPartKind kind) => 1UL << (int)kind;

    /// <summary>Bit per kind of part pointed at along with one of this kind: the bodywork is one piece, the rest is told apart.</summary>
    public static ulong PointedWith(BlueprintPartKind kind) =>
        BlueprintPart.LayerOf(kind) == BlueprintLayer.Body ? MaskOf(BlueprintLayer.Body) : MaskOf(kind);

    /// <summary>Bit per kind of part in a layer.</summary>
    public static ulong MaskOf(BlueprintLayer layer)
    {
        var mask = 0UL;
        for (var i = 0; i < KindCount; i++)
        {
            mask |= BlueprintPart.LayerOf((BlueprintPartKind)i) == layer ? 1UL << i : 0UL;
        }

        return mask;
    }

    /// <summary>How many parts of a kind it has.</summary>
    public int CountOf(BlueprintPartKind kind) => _counts[(int)kind];

    /// <summary>First axle of the bogie under an optional track: they come in pairs, left then right, front bogie first.</summary>
    public int BogieAxle(int track)
    {
        for (var (a, left) = (0, track / 2); a < Definition.Axles.Length; a++)
        {
            if (Definition.Axles[a].Suspension.Kind == SuspensionKind.WheelBogie && Definition.BogiePartner(a) > a && left-- == 0)
            {
                return a;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(track));
    }

    /// <summary>Round an optional track, in the middle of its thickness, m.</summary>
    public static float BogieTrackLength(VehicleDefinition d, int axle) =>
        (2f * d.BogieSpan(axle)) + (MathF.Tau * (d.Axles[axle].Wheel.Radius + (d.BogieTracks!.Thickness * 0.5f)));

    /// <summary>The engine's power goes through this part, <paramref name="fourWheel"/> drive engaged or not.</summary>
    public bool Carries(in BlueprintPart part, bool fourWheel) => part.Kind switch
    {
        BlueprintPartKind.Engine or BlueprintPartKind.Gearbox or BlueprintPartKind.TransferCase or BlueprintPartKind.InputShaft
            or BlueprintPartKind.Cranks or BlueprintPartKind.Chain or (>= BlueprintPartKind.Track and <= BlueprintPartKind.Hoses) or BlueprintPartKind.TrackWheel => true,
        BlueprintPartKind.Propshaft => Layout.TurnsWith(part.Index, fourWheel) >= 0,
        BlueprintPartKind.Differential => IsDriven(part.Index, fourWheel),
        BlueprintPartKind.HalfShaft or BlueprintPartKind.Wheel or BlueprintPartKind.Tire => IsDriven(part.Index / 2, fourWheel),
        _ => false,
    };

    /// <summary>
    /// The part a ray meets, -1 for none: the smallest of those it crosses, as parts lie inside one another;
    /// the nearest of two of the same size, such as the wheels of an axle.
    /// <paramref name="direction"/> need not be a unit vector.
    /// </summary>
    /// <param name="kinds">Bit per <see cref="BlueprintPartKind"/> shown.</param>
    /// <param name="explode">0 assembled, 1 fully exploded.</param>
    /// <param name="centerOfMass">Where it is now.</param>
    /// <param name="motion">What stands open, up or down.</param>
    public int Pick(Vector3 origin, Vector3 direction, ulong kinds, float explode, Vector3 centerOfMass, in BlueprintMotion motion = default)
    {
        const float Margin = 0.02f; // Thin parts are easier to point at.
        const float SameSize = 1.001f;
        var best = -1;
        var volume = float.MaxValue;
        var distance = float.MaxValue;
        for (var i = 0; i < _parts.Length; i++)
        {
            ref readonly var part = ref _parts[i];
            if ((kinds & MaskOf(part.Kind)) == 0 || part.Volume > volume * SameSize)
            {
                continue;
            }

            var center = part.Kind == BlueprintPartKind.CenterOfMass ? centerOfMass : part.Center;
            var (from, along) = (origin - (part.Explode * explode), direction);
            var move = Move(part, motion);
            if (!move.IsIdentity && Matrix4x4.Invert(move, out var back)) // The ray goes back to where the part was.
            {
                (from, along) = (Vector3.Transform(from, back), Vector3.TransformNormal(along, back));
            }

            if (Hits(from - center, along, part.HalfExtents + new Vector3(Margin), out var near)
                && (part.Volume * SameSize < volume || near < distance))
            {
                best = i;
                volume = part.Volume;
                distance = near;
            }
        }

        return best;
    }

    private static bool Hits(Vector3 from, Vector3 direction, Vector3 half, out float near)
    {
        near = 0f;
        var far = float.MaxValue;
        for (var i = 0; i < 3; i++)
        {
            if (MathF.Abs(direction[i]) < 1e-9f)
            {
                if (MathF.Abs(from[i]) > half[i])
                {
                    return false;
                }

                continue;
            }

            var a = (-half[i] - from[i]) / direction[i];
            var b = (half[i] - from[i]) / direction[i];
            near = MathF.Max(near, MathF.Min(a, b));
            far = MathF.Min(far, MathF.Max(a, b));
        }

        return near <= far;
    }

    private bool IsDriven(int axle, bool fourWheel) =>
        Definition.Axles[axle].Driven || (fourWheel && Definition.Driveline.FourWheelDrive);

    /// <summary>In a driven beam, a shaft from the differential to each hub, or in the case of a wheel bogie to the middle of each of its beams, on its first axle: the layout leaves them out, as nothing shows of them in game.</summary>
    private void PlaceBeamShafts()
    {
        for (var i = 0; i < _wheels.Length; i++)
        {
            var axle = Definition.Axles[i / 2];
            if (axle.Suspension.Kind == SuspensionKind.WheelBogie && Definition.HasDifferential(i / 2))
            {
                var pivot = BogieShape.Pivot(Definition, i / 2);
                var way = i % 2 == 0 ? -1f : 1f;
                _shafts[Layout.HalfShaft(i)] = new ShaftPose
                {
                    Start = pivot with { X = way * DrivetrainLayout.BogieDifferentialRadius * 0.9f },
                    End = pivot with { X = way * BogieShape.BeamOffset(axle) },
                    Radius = DrivetrainLayout.HalfShaftRadius * UnderbodyPart.Scale(axle.Wheel),
                };
                continue;
            }

            if (!axle.Suspension.IsBeam || !Definition.HasDifferential(i / 2))
            {
                continue;
            }

            var hub = _wheels[i].Center;
            var side = MathF.Sign(hub.X);
            _shafts[Layout.HalfShaft(i)] = new ShaftPose
            {
                Start = hub with { X = side * Layout.DifferentialRadius(i / 2) * 0.9f },
                End = hub with { X = hub.X - (side * axle.Wheel.Width * 0.5f) },
                Radius = DrivetrainLayout.HalfShaftRadius * UnderbodyPart.Scale(axle.Wheel),
            };
        }
    }

    private BlueprintPart[] BuildParts()
    {
        var parts = new List<BlueprintPart>();
        var d = Definition;
        var c = d.Chassis;
        var z = -c.BodyForward;
        var unit = c.OverallHeight; // Exploded distances follow the vehicle's size.

        // Bottom to top: wheels, drivetrain, frame, engine, tanks and goods, body.
        var up = Vector3.UnitY * unit;
        var bottom = d.BodyBottom;
        var bodyTop = c.BeltHeight;
        var boxesLow = new Vector3(-c.Width * 0.5f, bottom, -c.LowerForward - (c.LowerLength * 0.5f));
        var boxesHigh = new Vector3(c.Width * 0.5f, bodyTop, -c.LowerForward + (c.LowerLength * 0.5f));
        foreach (var box in c.Boxes)
        {
            boxesLow = Vector3.Min(boxesLow, new Vector3(box.Offset - (box.Width * 0.5f), box.Bottom, -box.Forward - (box.Length * 0.5f)));
            boxesHigh = Vector3.Max(boxesHigh, new Vector3(box.Offset + (box.Width * 0.5f), box.Top, -box.Forward + (box.Length * 0.5f)));
        }

        boxesHigh.Y = d.IsOneVolume ? c.Height : boxesHigh.Y; // Cab and all.
        boxesLow.Z = c.Neck != null ? z - (c.Length * 0.5f) : boxesLow.Z;
        if (d.Trailer?.Deck == null)
        {
            Add(BlueprintPartKind.Body, 0, boxesLow, boxesHigh, up * 1.35f);
        }

        var cabHalf = new Vector3((c.Width * 0.5f) - c.CabInset, (c.Height - bodyTop) * 0.5f, c.CabLength * 0.5f);
        if (!d.IsOneVolume && d.Trailer == null)
        {
            AddBox(BlueprintPartKind.Cab, 0, new Vector3(c.CabOffset, bodyTop + cabHalf.Y, z - c.CabForward), cabHalf, up * 1.6f);
        }

        if (d.Turret is { CarriesBody: false } turret)
        {
            AddTurret(turret);
        }

        if (d.Tipper is { } tipper)
        {
            AddTipper(tipper);
        }

        if (d.Articulation is { } hinge)
        {
            AddHinged(hinge);
        }

        var rail = UnderbodyPart.FrameHalfWidth;
        if (d.Hull is { } hull)
        {
            Add(BlueprintPartKind.Frame, 0, new Vector3(-hull.Width * 0.5f, hull.Bottom, -hull.Forward - (hull.Length * 0.5f)), new Vector3(hull.Width * 0.5f, hull.Top, -hull.Forward + (hull.Length * 0.5f)), up * 0.55f);
            AddTracks(d.Tracks!);
        }
        else
        {
            AddFrame();
        }

        void AddTurret(TurretDefinition on)
        {
            var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            foreach (var box in on.Boxes)
            {
                var middle = -on.Forward - box.Forward;
                low = Vector3.Min(low, new Vector3(box.Offset - (box.Width * 0.5f), box.Bottom, middle - (box.Length * 0.5f)));
                high = Vector3.Max(high, new Vector3(box.Offset + (box.Width * 0.5f), box.Top, middle + (box.Length * 0.5f)));
            }

            low.Z = on.Barrel is { } barrel ? MathF.Min(low.Z, -on.Forward - barrel.Forward - (barrel.Length * 0.5f)) : low.Z;
            Add(BlueprintPartKind.Turret, 0, low, high, up * 1.85f);
        }

        void AddTipper(TipperDefinition on)
        {
            var bed = on.Bed;
            var half = new Vector3(bed.Width, bed.Top - bed.Bottom, bed.Length) * 0.5f;
            var middle = new Vector3(bed.Offset, bed.Bottom + half.Y, -bed.Forward);
            Add(BlueprintPartKind.Tipper, 0, middle - half - new Vector3(0f, on.Beams?.Height ?? 0f, 0f), middle + half, up * 1.05f); // With its goods.
            for (var i = 0; i < on.Rams.Length; i++)
            {
                var pose = RamPose.Of(on.Rams[i], Matrix4x4.Identity);
                AddRod(i * 2, pose.Base, pose.Mouth, on.Rams[i].Radius);
                AddRod((i * 2) + 1, pose.Heel, pose.Tip, on.Rams[i].RodRadius);
            }

            if (on.Tailgate != null)
            {
                var (center, gate) = on.Gate;
                AddBox(BlueprintPartKind.Tailgate, 0, center, gate, (up * 1.05f) + new Vector3(0f, 0f, 0.4f * unit));
            }

        }

        void AddRod(int index, Vector3 from, Vector3 to, float radius) =>
            Add(BlueprintPartKind.Ram, index, Vector3.Min(from, to) - new Vector3(radius), Vector3.Max(from, to) + new Vector3(radius), up * 0.75f);

        void AddHinged(ArticulationDefinition on)
        {
            var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            foreach (var box in on.Boxes)
            {
                low = Vector3.Min(low, new Vector3(box.Offset - (box.Width * 0.5f), box.Bottom, -box.Forward - (box.Length * 0.5f)));
                high = Vector3.Max(high, new Vector3(box.Offset + (box.Width * 0.5f), box.Top, -box.Forward + (box.Length * 0.5f)));
            }

            var ahead = new Vector3(0f, 0f, on.HingedAhead ? -0.35f * unit : 0.35f * unit);
            Add(BlueprintPartKind.HingedBody, 0, low, high, (up * 1.35f) + ahead);
            var (front, rear) = on.Rails;
            Add(BlueprintPartKind.HingedFrame, 0, new Vector3(-UnderbodyPart.FrameHalfWidth, on.LowerPlate, -front), new Vector3(UnderbodyPart.FrameHalfWidth, on.UpperPlate, -rear), (up * 0.55f) + ahead);
            for (var i = 0; i < on.Rams.Length; i++)
            {
                var pose = RamPose.Of(on.Rams[i], Matrix4x4.Identity, on.ShutLength(on.Rams[i]));
                AddRod(i * 2, pose.Base, pose.Mouth, on.Rams[i].Radius);
                AddRod((i * 2) + 1, pose.Heel, pose.Tip, on.Rams[i].RodRadius);
            }

            for (var side = 0; side < 2 && d.Turret?.Leveling is { } leveling; side++)
            {
                var (foot, top) = leveling.Ram(side);
                AddRod((on.Rams.Length * 2) + side, foot, top, LevelingDefinition.RamRadius);
            }
        }

        void AddFrame()
        {
            var (front, rear) = d.RailEnds;
            var (low, high) = (new Vector3(-rail, d.RailsBottom, -front), new Vector3(rail, d.RailsTop, -rear));
            foreach (var box in c.Undercarriage)
            {
                low = Vector3.Min(low, new Vector3(-box.Width * 0.5f, box.Bottom, low.Z));
                high = Vector3.Max(high, new Vector3(box.Width * 0.5f, box.Top, high.Z));
            }

            Add(BlueprintPartKind.Frame, 0, low, high, up * 0.55f);
        }

        if (d.Trailer is { } trailer)
        {
            AddTrailer(parts, trailer, up);
        }
        else
        {
            AddMechanics();
        }

        AddBogieTracks();

        for (var a = 0; a < d.Axles.Length; a++)
        {
            var axle = d.Axles[a];
            var hub = _wheels[a * 2].Center;
            var reach = (axle.Track - axle.Wheel.Width) * 0.5f;
            var spring = axle.Suspension.Spring switch
            {
                SpringKind.Leaf => axle.Suspension.LeafLength * 0.5f,
                SpringKind.Air => UnderbodyPart.AirBagBehind + UnderbodyPart.AirBagRadius,
                _ => 0.2f,
            };
            if (axle.Suspension.IsBeam)
            {
                var tube = UnderbodyPart.AxleRadius * UnderbodyPart.Scale(axle.Wheel);
                AddBox(BlueprintPartKind.AxleBeam, a, hub with { X = 0f }, new Vector3(reach, tube, tube), Vector3.Zero);
            }

            if (axle.Suspension.Kind == SuspensionKind.WheelBogie)
            {
                if (d.BogiePartner(a) > a) // One for the pair.
                {
                    AddBox(BlueprintPartKind.Suspension, a, BogieShape.Pivot(d, a), BogieShape.BeamHalf(d, a) with { X = reach }, Vector3.Zero);
                }
            }
            else if (axle.Suspension.Kind is not (SuspensionKind.Rigid or SuspensionKind.FixedAxle)) // Nothing to show there.
            {
                AddSuspension();
            }

            void AddSuspension() => Add(BlueprintPartKind.Suspension, a, new Vector3(-reach, hub.Y - 0.15f, hub.Z - spring), new Vector3(reach, MathF.Max(d.SpringTop, d.RailsTop), hub.Z + spring), Vector3.Zero);
            for (var side = 0; side < 2; side++)
            {
                var wheel = (a * 2) + side;
                var outward = new Vector3((side == 0 ? -1f : 1f) * unit, 0f, 0f);
                if (d.Tracks != null)
                {
                    AddWheel(BlueprintPartKind.Wheel, wheel, axle.Wheel.Radius, axle.Wheel, outward * 0.3f);
                    continue; // The belt goes round it, no tire.
                }

                AddWheel(BlueprintPartKind.Wheel, wheel, axle.Wheel.RimFlangeRadius, axle.Wheel, outward * 0.3f);
                AddWheel(BlueprintPartKind.Tire, wheel, axle.Wheel.Radius, axle.Wheel, outward * 0.55f);
            }
        }

        for (var i = 0; i < d.Fuel.Tanks.Length; i++)
        {
            var tank = d.Fuel.Tanks[i];
            AddBox(BlueprintPartKind.FuelTank, i, tank.Position, tank.HalfExtents, (up * 0.55f) + new Vector3(MathF.CopySign(0.4f * unit, tank.Offset), 0f, 0f));
        }

        if (d.HasCargo)
        {
            AddBox(BlueprintPartKind.Cargo, 0, d.Cargo.Center, d.Cargo.HalfExtents, up * 1.05f);
        }

        AddLamps(BlueprintPartKind.TailLamps, d.Lights.Tail);
        for (var i = 0; i < d.Winches.Length; i++)
        {
            var winch = d.Winches[i];
            AddBox(BlueprintPartKind.Winch, i, winch.Position, new Vector3(WinchDefinition.DrumHalfWidth, WinchDefinition.DrumRadius, WinchDefinition.DrumRadius), (up * 0.55f) + (winch.Side.Outward() * 0.5f));
        }

        for (var i = 0; i < d.TowPoints.Length; i++)
        {
            var point = d.TowPoints[i];
            AddBox(BlueprintPartKind.TowPoint, i, point.Position + (point.Side.Outward() * point.Reach * 0.5f), new Vector3(0.07f), (up * 0.55f) + (point.Side.Outward() * 0.3f));
        }

        for (var i = 0; i < d.Hitches.Length; i++)
        {
            var (min, max) = HitchBox(d, d.Hitches[i]);
            Add(BlueprintPartKind.Hitch, i, min, max, (up * 0.7f) + new Vector3(0f, 0f, 0.3f * unit));
        }

        AddInterior();

        // Empty and as new; it does not move apart: nothing is there.
        AddBox(BlueprintPartKind.CenterOfMass, 0, c.CenterOfMass, new Vector3(CenterOfMassRadius), Vector3.Zero);
        return [.. parts];

        void AddMechanics()
        {
            var engine = d.Engine;
            var engineUp = up * 0.85f;
            AddBox(BlueprintPartKind.EngineBay, 0, engine.Bay.Position, engine.Bay.HalfExtents, engineUp);
            var low = Layout.Engine.Min;
            var high = Layout.Engine.Max;
            if (Layout.Sump is { } sump)
            {
                low = Vector3.Min(low, sump.Min);
                high = Vector3.Max(high, sump.Max);
            }

            Add(BlueprintPartKind.Engine, 0, low, high, engineUp);
            var ahead = new Vector3(0f, 0f, MathF.CopySign(0.7f, engine.Radiator.Position.Z - Layout.Engine.Center.Z));
            AddBox(BlueprintPartKind.Radiator, 0, engine.Radiator.Position, engine.Radiator.HalfExtents, engineUp + ahead);
            parts.Add(new BlueprintPart
            {
                Kind = BlueprintPartKind.Fan,
                Center = Layout.Fan.Center,
                HalfExtents = Layout.Fan.HalfExtents,
                Axis = Vector3.UnitZ,
                Ratio = FanRatio,
                Explode = engineUp + (ahead * 0.5f),
            });
            AddBox(BlueprintPartKind.Battery, 0, engine.Battery.Position, engine.Battery.HalfExtents, engineUp + new Vector3(MathF.CopySign(0.45f, engine.Battery.Position.X), 0f, 0f));
            AddExhaust(engine.Exhaust, up * 0.3f);

            AddDrivetrain(parts, up * 0.3f);

            var flap = d.Fuel.Filler;
            AddBox(BlueprintPartKind.FuelFiller, 0, flap.Position, flap.HalfExtents(c), (up * 0.55f) + new Vector3(MathF.CopySign(0.4f * unit, d.Fuel.NeckEnd.X), 0f, 0f)); // With its tank.
            AddLamps(BlueprintPartKind.Headlamps, d.Lights.Head);
            AddCockpit(d.Driver, up * 1.2f); // Between the engine and the body.
        }

        void AddBogieTracks() // The optional ones: shown fitted.
        {
            var index = 0;
            for (var a = 0; d.BogieTracks is { } t && a < d.Axles.Length; a++)
            {
                if (d.Axles[a].Suspension.Kind != SuspensionKind.WheelBogie || d.BogiePartner(a) < a)
                {
                    continue;
                }

                var reach = d.Axles[a].Wheel.Radius + t.Thickness;
                for (var side = 0; side < 2; side++, index++)
                {
                    var (front, rear) = (_wheels[(a * 2) + side].Center, _wheels[(d.BogiePartner(a) * 2) + side].Center);
                    var half = new Vector3(t.Width * 0.5f, reach, (MathF.Abs(front.Z - rear.Z) * 0.5f) + reach);
                    AddBox(BlueprintPartKind.Track, index, (front + rear) * 0.5f, half, new Vector3(MathF.Sign(front.X) * unit * 0.75f, 0f, 0f));
                }
            }
        }

        void AddTracks(TracksDefinition t)
        {
            Span<TrackCircle> room = stackalloc TrackCircle[TrackPath.MostCircles];
            for (var side = 0; side < 2; side++)
            {
                var x = (side == 0 ? -0.5f : 0.5f) * d.Axles[0].Track;
                var half = t.BeltWidth * 0.5f;
                Add(BlueprintPartKind.Track, side, new Vector3(x - half, 0f, -t.Front.Forward - t.Front.Radius - t.BeltThickness), new Vector3(x + half, t.Highest, -t.Rear.Forward + t.Rear.Radius + t.BeltThickness), new Vector3(MathF.Sign(x) * unit * 0.75f, 0f, 0f));
                var circles = room[..TrackPath.Circles(d, side, _wheels, 0f, room)];
                for (var i = 0; i < circles.Length; i = i == 0 ? d.Axles.Length + 1 : i + 1) // But for the road wheels.
                {
                    var radius = circles[i].Radius;
                    parts.Add(new BlueprintPart
                    {
                        Kind = BlueprintPartKind.TrackWheel,
                        Index = (i * 2) + side,
                        Center = new Vector3(x, circles[i].Center.Y, -circles[i].Center.X),
                        HalfExtents = new Vector3(t.BeltWidth * 0.3f, radius, radius),
                        Axis = -Vector3.UnitX,
                        Ratio = d.Axles[0].Wheel.Radius / radius, // As fast as the belt.
                        Explode = new Vector3(MathF.Sign(x) * unit * 0.75f, 0f, 0f),
                    });
                }
            }
        }

        void Add(BlueprintPartKind kind, int index, Vector3 min, Vector3 max, Vector3 explode) =>
            AddBox(kind, index, (min + max) * 0.5f, (max - min) * 0.5f, explode);

        void AddBox(BlueprintPartKind kind, int index, Vector3 center, Vector3 half, Vector3 explode) =>
            parts.Add(new BlueprintPart { Kind = kind, Index = index, Center = center, HalfExtents = half, Explode = explode });

        void AddWheel(BlueprintPartKind kind, int wheel, float radius, WheelDefinition size, Vector3 explode) => parts.Add(new BlueprintPart
        {
            Kind = kind,
            Index = wheel,
            Center = _wheels[wheel].Center,
            HalfExtents = new Vector3(size.Width * 0.5f, radius, radius),
            Axis = -Vector3.UnitX, // Forward is -Z.
            Ratio = 1f,
            Explode = explode,
        });

        void AddLamps(BlueprintPartKind kind, LampDefinition lamp) => AddBox(
            kind,
            0,
            new Vector3(0f, lamp.Height, -lamp.Forward),
            new Vector3(lamp.Offset + (lamp.Width * 0.5f), lamp.FaceHeight * 0.5f, lamp.Depth * 0.5f),
            up * 1.35f); // With the body.

        void AddCockpit(DriverDefinition driver, Vector3 explode)
        {
            var hip = driver.Hip;
            var half = SeatSize.HalfWidth + (driver.Seat == SeatShape.Bucket ? 2f * SeatSize.BolsterHalfWidth : 0f);
            var back = hip.Z + (driver.BackDirection.Z * SeatSize.BackTop) + SeatSize.BackReach;
            Add(
                BlueprintPartKind.Seat,
                0,
                new Vector3(hip.X - half, driver.SeatBase ?? driver.FloorHeight, hip.Z - SeatSize.CushionAhead),
                new Vector3(hip.X + half, hip.Y + (driver.BackDirection.Y * SeatSize.BackTop), back),
                explode);

            var wheel = driver.Wheel;
            var (sin, cos) = MathF.SinCos(wheel.Tilt * (MathF.PI / 180f));
            var rim = new Vector3(wheel.Radius, wheel.Radius * cos, wheel.Radius * sin) + new Vector3(wheel.Thickness * 0.5f);
            AddBox(BlueprintPartKind.SteeringWheel, 0, SteeringGrip.WheelToVehicle(driver).Translation, rim, explode + new Vector3(0f, 0f, -0.35f));
        }

        // The doors in the walls go out their way. The index of an inner one follows those of the furniture.
        void AddInterior()
        {
            if (d.Interior is not { } room)
            {
                return;
            }

            for (var i = 0; i < room.Doors.Length; i++)
            {
                var door = room.Doors[i];
                for (var leaf = 0; door.IsExterior && leaf < door.LeafCount; leaf++)
                {
                    var closed = DoorShape.Leaf(d, door, leaf, 0f);
                    AddBox(BlueprintPartKind.Door, (i * DoorShape.MaxLeaves) + leaf, closed.Center, closed.HalfExtents, (up * 1.35f) + (door.Side.Outward() * 0.35f * unit));
                }

                if (!door.IsExterior)
                {
                    var opening = DoorShape.Opening(d, door);
                    AddBox(BlueprintPartKind.Shower, room.Furniture.Length + i, opening.Center, opening.HalfExtents, up * 1.2f);
                }
            }

            for (var i = 0; i < room.Furniture.Length; i++)
            {
                var piece = room.Furniture[i];
                AddBox(KindOf(piece.Kind), i, piece.Center, piece.HalfExtents, up * 1.2f);
            }
        }

        static BlueprintPartKind KindOf(FurnitureKind kind) => kind switch
        {
            FurnitureKind.Bed => BlueprintPartKind.Bed,
            FurnitureKind.Counter or FurnitureKind.Sink or FurnitureKind.Hob => BlueprintPartKind.Kitchen,
            FurnitureKind.Shower or FurnitureKind.Partition or FurnitureKind.Toilet => BlueprintPartKind.Shower,
            FurnitureKind.Table => BlueprintPartKind.Table,
            FurnitureKind.Bench => BlueprintPartKind.Bench,
            FurnitureKind.Lamp => BlueprintPartKind.Lamp,
            _ => BlueprintPartKind.Cabinet,
        };

        void AddExhaust(ExhaustDefinition exhaust, Vector3 explode)
        {
            var min = new Vector3(float.MaxValue);
            var max = new Vector3(float.MinValue);
            foreach (var point in exhaust.Path)
            {
                min = Vector3.Min(min, point.Position);
                max = Vector3.Max(max, point.Position);
            }

            if (exhaust.Mirrored)
            {
                var side = MathF.Max(MathF.Abs(min.X), MathF.Abs(max.X));
                min.X = -side;
                max.X = side;
            }

            var pipe = new Vector3(exhaust.Radius);
            Add(BlueprintPartKind.Exhaust, 0, min - pipe, max + pipe, explode);
        }
    }

    /// <summary>Around a hitch as it is drawn, roughly.</summary>
    private static (Vector3 Min, Vector3 Max) HitchBox(VehicleDefinition d, HitchDefinition hitch)
    {
        var at = hitch.PositionFor(default) with { Y = hitch.Height };
        if (hitch.Kind.IsFifthWheel())
        {
            return (new Vector3(-0.46f, MathF.Min(d.FrameTop, hitch.Height - 0.12f), at.Z - 0.46f), new Vector3(0.46f, hitch.Height, at.Z + 0.46f));
        }

        if (hitch.Kind == HitchKind.Gooseneck)
        {
            return (new Vector3(-0.15f, d.Cargo.Bottom, at.Z - 0.15f), new Vector3(0.15f, hitch.Height + 0.04f, at.Z + 0.15f));
        }

        var rear = -d.Chassis.BodyForward + (d.Chassis.Length * 0.5f);
        return hitch.Kind == HitchKind.UnderslungHook
            ? (new Vector3(-0.46f, hitch.Height - 0.09f, at.Z - 0.3f), new Vector3(0.46f, d.FrameTop, at.Z + 0.05f))
            : (new Vector3(-0.07f, hitch.Height - 0.11f, MathF.Min(rear - 0.2f, at.Z - 0.1f)), new Vector3(0.07f, hitch.Height + 0.1f, at.Z + 0.05f));
    }

    private void AddDrivetrain(List<BlueprintPart> parts, Vector3 explode)
    {
        AddBox(BlueprintPartKind.Gearbox, 0, Layout.Gearbox.Center, Layout.Gearbox.HalfExtents);
        if (Layout.TransferCase is { } transfer)
        {
            AddBox(BlueprintPartKind.TransferCase, 0, transfer.Center, transfer.HalfExtents);
        }

        if (Definition.Powertrain.Hydrostatic is { } hydrostatic && Layout.Tracks == null)
        {
            AddBox(BlueprintPartKind.OilTank, 0, hydrostatic.OilTank.Position, hydrostatic.OilTank.HalfExtents);
        }

        if (Layout.Tracks is { } drive)
        {
            AddTrackDrivetrain(drive);
        }

        for (var a = 0; a < Definition.Axles.Length; a++)
        {
            if (Definition.HasDifferential(a))
            {
                AddBox(BlueprintPartKind.Differential, a, Layout.Differential(a, _wheels), new Vector3(Layout.DifferentialRadius(a)));
            }
        }

        for (var i = 0; i < _shafts.Length; i++)
        {
            ref readonly var shaft = ref _shafts[i];
            if (shaft.Radius <= 0f)
            {
                continue;
            }

            var half = i >= Definition.Axles.Length && i < Layout.InputShaft;
            var along = Vector3.Normalize(shaft.End - shaft.Start);
            parts.Add(new BlueprintPart
            {
                Kind = i == Layout.InputShaft ? BlueprintPartKind.InputShaft : half ? BlueprintPartKind.HalfShaft : BlueprintPartKind.Propshaft,
                Index = i == Layout.InputShaft ? 0 : half ? i - Definition.Axles.Length : i,
                Center = (shaft.Start + shaft.End) * 0.5f,
                HalfExtents = (Vector3.Abs(shaft.End - shaft.Start) * 0.5f) + new Vector3(shaft.Radius),
                Axis = half ? along * -MathF.Sign(along.X) : along, // Half-shafts turn as their wheels.
                Ratio = half ? 1f : MathF.Min(Definition.Powertrain.FinalDrive, MaxShownRatio),
                Explode = explode,
            });
        }

        void AddTrackDrivetrain(TrackDrivetrain tracks)
        {
            Around(BlueprintPartKind.FinalDrives, tracks.FinalDrives);
            if (tracks.SteeringUnit is { } unit)
            {
                AddBox(BlueprintPartKind.SteeringUnit, 0, unit.Center, unit.HalfExtents);
                Shaft(0, tracks.MainShaft, Vector3.UnitZ, MathF.Min(Definition.Powertrain.FinalDrive, MaxShownRatio));
                var geared = Definition.Axles[0].Wheel.Radius / Definition.Tracks!.Driving.Radius; // With the sprockets.
                Shaft(1, tracks.CrossShafts[0], -Vector3.UnitX, geared);
                Shaft(2, tracks.CrossShafts[1], -Vector3.UnitX, geared);
                return;
            }

            Around(BlueprintPartKind.DriveMotors, tracks.Motors);
            AddBox(BlueprintPartKind.OilTank, 0, tracks.OilTank!.Value.Center, tracks.OilTank.Value.HalfExtents);
            var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            foreach (var hose in tracks.Hoses)
            {
                foreach (var point in hose ?? [])
                {
                    (low, high) = (Vector3.Min(low, point), Vector3.Max(high, point));
                }
            }

            AddBox(BlueprintPartKind.Hoses, 0, (low + high) * 0.5f, (high - low) * 0.5f);
        }

        void Shaft(int index, in ShaftPose shaft, Vector3 axis, float ratio) => parts.Add(new BlueprintPart
        {
            Kind = BlueprintPartKind.TrackShafts,
            Index = index,
            Center = (shaft.Start + shaft.End) * 0.5f,
            HalfExtents = (Vector3.Abs(shaft.End - shaft.Start) * 0.5f) + new Vector3(shaft.Radius),
            Axis = axis,
            Ratio = ratio,
            Explode = explode,
        });

        // One part for all of them: they are the same on both sides.
        void Around(BlueprintPartKind kind, ReadOnlySpan<ShaftPose> shafts)
        {
            var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            foreach (ref readonly var shaft in shafts)
            {
                var room = MathF.Abs(shaft.End.X - shaft.Start.X) > 0.01f ? new Vector3(0f, shaft.Radius, shaft.Radius) : new Vector3(shaft.Radius, shaft.Radius, 0f);
                low = Vector3.Min(low, Vector3.Min(shaft.Start, shaft.End) - room);
                high = Vector3.Max(high, Vector3.Max(shaft.Start, shaft.End) + room);
            }

            AddBox(kind, 0, (low + high) * 0.5f, (high - low) * 0.5f);
        }

        void AddBox(BlueprintPartKind kind, int index, Vector3 center, Vector3 half) =>
            parts.Add(new BlueprintPart { Kind = kind, Index = index, Center = center, HalfExtents = half, Explode = explode });
    }
}
