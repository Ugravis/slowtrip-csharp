using System.Numerics;
using Slowtrip.Vehicles.Definitions;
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
}

public enum BlueprintPartKind
{
    Body,
    Cab,
    Frame,
    EngineBay,
    Engine,
    Radiator,
    Battery,
    Exhaust,
    Gearbox,
    TransferCase,
    InputShaft,
    Propshaft,
    HalfShaft,
    Differential,
    Suspension,
    Wheel,
    FuelTank,
    Cargo,
    Headlamps,
    TailLamps,
    Winch,
    TowPoint,
}

/// <summary>One part of a blueprint, in vehicle space at ride height.</summary>
public readonly record struct BlueprintPart
{
    public required BlueprintPartKind Kind { get; init; }

    /// <summary>Which one of its kind: the axle of a propshaft, a differential or a suspension; the wheel of a half-shaft or a wheel; else its place in the definition.</summary>
    public int Index { get; init; }

    /// <summary>What it turns about, or its middle.</summary>
    public required Vector3 Center { get; init; }

    public required Vector3 HalfExtents { get; init; }

    /// <summary>Unit axis it turns about, zero for a part that does not.</summary>
    public Vector3 Axis { get; init; }

    /// <summary>Turns per turn of the wheels.</summary>
    public float Ratio { get; init; }

    /// <summary>How far it moves in the exploded view.</summary>
    public Vector3 Explode { get; init; }

    public BlueprintLayer Layer => LayerOf(Kind);

    public float Volume => 8f * HalfExtents.X * HalfExtents.Y * HalfExtents.Z;

    public static BlueprintLayer LayerOf(BlueprintPartKind kind) => kind switch
    {
        BlueprintPartKind.Body or BlueprintPartKind.Cab => BlueprintLayer.Body,
        BlueprintPartKind.Frame => BlueprintLayer.Frame,
        BlueprintPartKind.EngineBay or BlueprintPartKind.Engine or BlueprintPartKind.Radiator or BlueprintPartKind.Battery or BlueprintPartKind.Exhaust => BlueprintLayer.Engine,
        BlueprintPartKind.Gearbox or BlueprintPartKind.TransferCase or BlueprintPartKind.InputShaft or BlueprintPartKind.Propshaft
            or BlueprintPartKind.HalfShaft or BlueprintPartKind.Differential => BlueprintLayer.Drivetrain,
        BlueprintPartKind.Suspension or BlueprintPartKind.Wheel => BlueprintLayer.RunningGear,
        BlueprintPartKind.FuelTank or BlueprintPartKind.Cargo => BlueprintLayer.Storage,
        _ => BlueprintLayer.Equipment,
    };
}

/// <summary>
/// A vehicle model taken apart, for display: its parts, where each goes in an exploded view, its main dimensions.
/// Built once per model; everything but the constructor is allocation-free.
/// </summary>
public sealed class VehicleBlueprint
{
    public const int LayerCount = (int)BlueprintLayer.Equipment + 1;

    /// <summary>The engine turns the propshafts this many times faster at most as shown: faster, they would seem to turn backwards.</summary>
    private const float MaxShownRatio = 4f;

    private readonly BlueprintPart[] _parts;
    private readonly WheelPose[] _wheels;
    private readonly ShaftPose[] _shafts;

    public VehicleBlueprint(VehicleDefinition definition)
    {
        Definition = definition;
        Layout = new DrivetrainLayout(definition);
        _wheels = new WheelPose[definition.WheelCount];
        for (var i = 0; i < _wheels.Length; i++)
        {
            var axle = definition.Axles[i / 2];
            _wheels[i].Center = new Vector3((i % 2 == 0 ? -0.5f : 0.5f) * axle.Track, axle.Wheel.Radius, -axle.Forward);
        }

        _shafts = new ShaftPose[Layout.ShaftCount];
        Layout.Place(_wheels, _shafts);
        _parts = BuildParts();

        var axles = definition.Axles;
        var width = definition.Chassis.Width;
        var clearance = definition.Chassis.CollisionBottom;
        var driven = 0;
        for (var a = 0; a < axles.Length; a++)
        {
            width = MathF.Max(width, axles[a].Track + axles[a].Wheel.Width);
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
        Size = new Vector3(width, MathF.Max(height, cargo.Top), definition.Chassis.Length);
        Clearance = clearance;
        DrivenWheels = driven;
    }

    public VehicleDefinition Definition { get; }

    public DrivetrainLayout Layout { get; }

    public ReadOnlySpan<BlueprintPart> Parts => _parts;

    /// <summary>At ride height.</summary>
    public ReadOnlySpan<WheelPose> Wheels => _wheels;

    /// <summary>In <see cref="DrivetrainLayout"/>'s order.</summary>
    public ReadOnlySpan<ShaftPose> Shafts => _shafts;

    /// <summary>Overall width (over the tires if they stand out), height (goods included) and length.</summary>
    public Vector3 Size { get; }

    /// <summary>Middle of its length, on the ground.</summary>
    public Vector3 Middle => new(0f, 0f, -Definition.Chassis.BodyForward);

    /// <summary>Under the lowest of the body, the axles and the differentials.</summary>
    public float Clearance { get; }

    /// <summary>Wheels driven without four-wheel drive.</summary>
    public int DrivenWheels { get; }

    /// <summary>Wheels driven at most.</summary>
    public int MaxDrivenWheels => Definition.Driveline.FourWheelDrive ? Definition.WheelCount : DrivenWheels;

    /// <summary>The engine's power goes through this part, <paramref name="fourWheel"/> drive engaged or not.</summary>
    public bool Carries(in BlueprintPart part, bool fourWheel) => part.Kind switch
    {
        BlueprintPartKind.Engine or BlueprintPartKind.Gearbox or BlueprintPartKind.TransferCase or BlueprintPartKind.InputShaft => true,
        BlueprintPartKind.Propshaft or BlueprintPartKind.Differential => IsDriven(part.Index, fourWheel),
        BlueprintPartKind.HalfShaft or BlueprintPartKind.Wheel => IsDriven(part.Index / 2, fourWheel),
        _ => false,
    };

    /// <summary>
    /// The part a ray meets, -1 for none: the smallest of those it crosses, as parts lie inside one another.
    /// <paramref name="direction"/> need not be a unit vector.
    /// </summary>
    /// <param name="layers">Bit per <see cref="BlueprintLayer"/> shown.</param>
    /// <param name="explode">0 assembled, 1 fully exploded.</param>
    public int Pick(Vector3 origin, Vector3 direction, uint layers, float explode)
    {
        const float Margin = 0.02f; // Thin parts are easier to point at.
        var best = -1;
        var volume = float.MaxValue;
        for (var i = 0; i < _parts.Length; i++)
        {
            ref readonly var part = ref _parts[i];
            if ((layers & (1u << (int)part.Layer)) == 0 || part.Volume >= volume)
            {
                continue;
            }

            if (Hits(origin - part.Center - (part.Explode * explode), direction, part.HalfExtents + new Vector3(Margin)))
            {
                best = i;
                volume = part.Volume;
            }
        }

        return best;
    }

    private static bool Hits(Vector3 from, Vector3 direction, Vector3 half)
    {
        var near = 0f;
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
        var boxesLow = new Vector3(-c.Width * 0.5f, bottom, z - (c.Length * 0.5f));
        var boxesHigh = new Vector3(c.Width * 0.5f, bodyTop, z + (c.Length * 0.5f));
        foreach (var box in c.Boxes)
        {
            boxesLow = Vector3.Min(boxesLow, new Vector3(-box.Width * 0.5f, box.Bottom, -box.Forward - (box.Length * 0.5f)));
            boxesHigh = Vector3.Max(boxesHigh, new Vector3(box.Width * 0.5f, box.Top, -box.Forward + (box.Length * 0.5f)));
        }

        Add(BlueprintPartKind.Body, 0, boxesLow, boxesHigh, up * 1.35f);
        var cabHalf = new Vector3((c.Width * 0.5f) - c.CabInset, (c.Height - bodyTop) * 0.5f, c.CabLength * 0.5f);
        AddBox(BlueprintPartKind.Cab, 0, new Vector3(0f, bodyTop + cabHalf.Y, z - c.CabForward), cabHalf, up * 1.6f);
        if (c.LadderFrame)
        {
            var half = UnderbodyPart.FrameHalfWidth;
            Add(BlueprintPartKind.Frame, 0, new Vector3(-half, d.FrameTop - 0.11f, boxesLow.Z), new Vector3(half, d.FrameTop, boxesHigh.Z), up * 0.55f);
        }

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
        AddBox(BlueprintPartKind.Radiator, 0, engine.Radiator.Position, engine.Radiator.HalfExtents, engineUp + new Vector3(0f, 0f, MathF.CopySign(0.35f, engine.Radiator.Position.Z - Layout.Engine.Center.Z)));
        AddBox(BlueprintPartKind.Battery, 0, engine.Battery.Position, engine.Battery.HalfExtents, engineUp + new Vector3(MathF.CopySign(0.45f, engine.Battery.Position.X), 0f, 0f));
        AddExhaust(engine.Exhaust, up * 0.3f);

        AddDrivetrain(parts, up * 0.3f);

        for (var a = 0; a < d.Axles.Length; a++)
        {
            var axle = d.Axles[a];
            var hub = _wheels[a * 2].Center;
            var reach = (axle.Track - axle.Wheel.Width) * 0.5f;
            var spring = axle.Suspension.Spring == SpringKind.Leaf ? axle.Suspension.LeafLength * 0.5f : 0.2f;
            Add(BlueprintPartKind.Suspension, a, new Vector3(-reach, hub.Y - 0.15f, hub.Z - spring), new Vector3(reach, d.FrameTop + 0.12f, hub.Z + spring), Vector3.Zero);
            for (var side = 0; side < 2; side++)
            {
                var wheel = (a * 2) + side;
                parts.Add(new BlueprintPart
                {
                    Kind = BlueprintPartKind.Wheel,
                    Index = wheel,
                    Center = _wheels[wheel].Center,
                    HalfExtents = new Vector3(axle.Wheel.Width * 0.5f, axle.Wheel.Radius, axle.Wheel.Radius),
                    Axis = -Vector3.UnitX, // Forward is -Z.
                    Ratio = 1f,
                    Explode = new Vector3((side == 0 ? -0.35f : 0.35f) * unit, 0f, 0f),
                });
            }
        }

        for (var i = 0; i < d.Fuel.Tanks.Length; i++)
        {
            var tank = d.Fuel.Tanks[i];
            AddBox(BlueprintPartKind.FuelTank, i, tank.Position, tank.HalfExtents, (up * 0.55f) + new Vector3(MathF.CopySign(0.4f * unit, tank.Offset), 0f, 0f));
        }

        AddBox(BlueprintPartKind.Cargo, 0, d.Cargo.Center, d.Cargo.HalfExtents, up * 1.05f);
        AddLamps(BlueprintPartKind.Headlamps, d.Lights.Head);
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

        return [.. parts];

        void Add(BlueprintPartKind kind, int index, Vector3 min, Vector3 max, Vector3 explode) =>
            AddBox(kind, index, (min + max) * 0.5f, (max - min) * 0.5f, explode);

        void AddBox(BlueprintPartKind kind, int index, Vector3 center, Vector3 half, Vector3 explode) =>
            parts.Add(new BlueprintPart { Kind = kind, Index = index, Center = center, HalfExtents = half, Explode = explode });

        void AddLamps(BlueprintPartKind kind, LampDefinition lamp) => AddBox(
            kind,
            0,
            new Vector3(0f, lamp.Height, -lamp.Forward),
            new Vector3(lamp.Offset + (lamp.Width * 0.5f), lamp.FaceHeight * 0.5f, lamp.Depth * 0.5f),
            up * 1.35f); // With the body.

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

    private void AddDrivetrain(List<BlueprintPart> parts, Vector3 explode)
    {
        AddBox(BlueprintPartKind.Gearbox, 0, Layout.Gearbox.Center, Layout.Gearbox.HalfExtents);
        if (Layout.TransferCase is { } transfer)
        {
            AddBox(BlueprintPartKind.TransferCase, 0, transfer.Center, transfer.HalfExtents);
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

            var half = i >= Definition.Axles.Length && i != Layout.InputShaft;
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

        void AddBox(BlueprintPartKind kind, int index, Vector3 center, Vector3 half) =>
            parts.Add(new BlueprintPart { Kind = kind, Index = index, Center = center, HalfExtents = half, Explode = explode });
    }
}
