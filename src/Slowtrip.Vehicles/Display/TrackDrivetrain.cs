using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Display;

/// <summary>
/// What drives the belts, from the gearbox or the pump on: looks only, worked out from the engine and the sprockets. Built once per vehicle model.
/// <list type="bullet">
/// <item>Mechanical: a shaft to the steering unit (double differential, or clutches and brakes) between the sprockets, a cross shaft to each.
/// With the sprockets at the front, it passes under the engine.</item>
/// <item>Hydrostatic: a motor in each sprocket, a hose from the pump to each (there and back drawn as one), a tank. Under a body on a turntable, the hoses go down its middle.</item>
/// </list>
/// </summary>
public sealed class TrackDrivetrain
{
    public const float ShaftRadius = 0.045f;
    public const float HoseRadius = 0.022f;

    /// <summary>Radius of a final drive, as a share of its sprocket's.</summary>
    public const float HousingShare = 0.62f;

    /// <summary>Of the swivel, m.</summary>
    public const float SwivelRadius = 0.07f;

    /// <summary>The hoses up to this one are on the hull; the rest turns with a body on a turntable.</summary>
    public const int FirstTurning = 2;

    private const float HoseGap = 0.07f; // Along the hull, each way from the pump: one crosses under it to its side.
    private const float Inside = 0.05f; // Of a part, from its edges: where a hose comes in.
    private const float OffTheFloor = 0.13f; // Hoses, above the bottom of the hull.
    private const float UnderEngine = 0.09f;

    public TrackDrivetrain(VehicleDefinition d, DrivetrainLayout layout)
    {
        var t = d.Tracks!;
        var hull = d.Hull!;
        var sprocket = new Vector3(0f, t.Driving.Height, -t.Driving.Forward);
        var inner = (d.Axles[0].Track - t.BeltWidth) * 0.5f; // Inner side of a belt.
        var side = t.Top != null ? MathF.Min(d.Chassis.Width, hull.Width) * 0.5f : hull.Width * 0.5f; // Of the body there: what a high sprocket goes through is its hood.
        var housing = t.Driving.Radius * HousingShare;
        for (var i = 0; i < 2; i++)
        {
            var way = i == 0 ? -1f : 1f;
            FinalDrives[i] = new ShaftPose { Start = sprocket with { X = way * (side - 0.06f) }, End = sprocket with { X = way * (inner + (t.BeltWidth * 0.3f)) }, Radius = housing };
        }

        var gearbox = layout.Gearbox;
        if (d.Powertrain.Hydrostatic is { } hydrostatic)
        {
            OilTank = new PartBox(hydrostatic.OilTank.Position, hydrostatic.OilTank.HalfExtents);
            for (var i = 0; i < 2; i++)
            {
                var way = i == 0 ? -1f : 1f;
                var motor = FinalDrives[i].Start;
                Motors[i] = new ShaftPose { Start = motor, End = motor - new Vector3(way * 0.24f, 0f, 0f), Radius = housing * 0.75f };
                Hoses[i] = ToMotor(way, Motors[i]);
            }

            Hoses[2] = ToTank(OilTank.Value);
            if (Turns())
            {
                // One hose along the body, under the engine, into the swivel.
                var along = MathF.Max(hull.Top + TracksDefinition.TurntableHeight + Inside, gearbox.Min.Y - 0.15f);
                Swivel = new ShaftPose { Start = new Vector3(0f, along + SwivelRadius, 0f), End = new Vector3(0f, Level(Motors[0]) - SwivelRadius, 0f), Radius = SwivelRadius };
                Hoses[3] = [gearbox.Center with { Y = gearbox.Min.Y }, new(gearbox.Center.X, along, gearbox.Center.Z), new(0f, along, 0f)];
            }

            return;
        }

        var half = new Vector3(MathF.Min(0.24f, side - 0.1f), 0.15f, MathF.Min(0.17f, (hull.Length * 0.5f) - MathF.Abs(sprocket.Z + hull.Forward))); // In the hull.
        var unit = new PartBox(sprocket, half);
        SteeringUnit = unit;
        for (var i = 0; i < 2; i++)
        {
            var way = i == 0 ? -1f : 1f;
            CrossShafts[i] = new ShaftPose { Start = sprocket with { X = way * half.X }, End = FinalDrives[i].Start, Radius = ShaftRadius };
        }

        if (sprocket.Z > gearbox.Max.Z)
        {
            MainShaft = new ShaftPose { Start = gearbox.Center with { Z = gearbox.Max.Z }, End = new Vector3(0f, sprocket.Y, unit.Min.Z), Radius = ShaftRadius };
            return;
        }

        var low = MathF.Max((layout.Sump?.Min.Y ?? layout.Engine.Min.Y) - UnderEngine, t.HullBottom + ShaftRadius + 0.02f);
        var drop = new Vector3(gearbox.HalfExtents.X * 0.7f, (gearbox.Center.Y - low + 0.08f) * 0.5f, 0.08f);
        Drop = new PartBox(new Vector3(0f, low - 0.08f + drop.Y, gearbox.Max.Z + drop.Z), drop);
        MainShaft = new ShaftPose { Start = new Vector3(0f, low, gearbox.Max.Z), End = new Vector3(0f, MathF.Max(low, unit.Min.Y + 0.05f), unit.Max.Z), Radius = ShaftRadius };

        bool Turns() => t.TurntableRadius > 0f;

        // As high as the motors, off the floor of the hull.
        float Level(in ShaftPose motor) => MathF.Max(motor.Start.Y, hull.Bottom + OffTheFloor);

        // Down from the pump, or out of the swivel, across to the motor's side of the hull, then straight into it.
        Vector3[] ToMotor(float way, in ShaftPose motor)
        {
            var (inner, outer) = (MathF.Abs(motor.End.X) + Inside, MathF.Abs(motor.Start.X) - Inside);
            var level = Level(motor);
            var start = new Vector3(0f, level, 0f);
            if (!Turns())
            {
                start = gearbox.Center with { Z = gearbox.Center.Z + (way * HoseGap), Y = gearbox.Min.Y };
                start.X = Math.Clamp(way * (inner + outer) * 0.5f, gearbox.Min.X + HoseRadius, gearbox.Max.X - HoseRadius);
            }

            var x = way * start.X >= inner && way * start.X <= outer ? start.X : way * (inner + outer) * 0.5f;
            var end = new Vector3(x, level, motor.Start.Z); // Its middle: however it is off its axis, no gap.
            var across = end with { Z = start.Z };
            return Turns() || x == start.X ? [start, across, end] : [start, start with { Y = level }, across, end];
        }

        // Across, along, then down or up: never aslant. No farther in than its wall.
        Vector3[] ToTank(in PartBox tank)
        {
            var (low, high) = (gearbox.Min + new Vector3(Inside), gearbox.Max - new Vector3(Inside));
            var start = Vector3.Clamp(tank.Center, low, high);
            var end = Vector3.Clamp(start, tank.Min + new Vector3(Inside), tank.Max - new Vector3(Inside));
            start.X = end.X < gearbox.Min.X ? gearbox.Min.X : end.X > gearbox.Max.X ? gearbox.Max.X : end.X;
            var (across, along) = (start with { X = end.X }, new Vector3(end.X, start.Y, end.Z));
            if (end.Y != start.Y)
            {
                return [start, across, along, end with { Y = end.Y < start.Y ? tank.Max.Y : tank.Min.Y }];
            }

            along.Z = end.Z < start.Z ? tank.Max.Z : tank.Min.Z;
            return [start, across, along];
        }
    }

    /// <summary>From the gearbox to the steering unit; radius 0 for none.</summary>
    public ShaftPose MainShaft { get; }

    /// <summary>From the steering unit to each side, left then right; radius 0 for none.</summary>
    public ShaftPose[] CrossShafts { get; } = new ShaftPose[2];

    /// <summary>Between the sprockets; null for a hydrostatic transmission.</summary>
    public PartBox? SteeringUnit { get; }

    /// <summary>Gears that bring the drive down under the engine, for sprockets ahead of it.</summary>
    public PartBox? Drop { get; }

    /// <summary>The last reduction, from the side of the hull into each sprocket: cylinders.</summary>
    public ShaftPose[] FinalDrives { get; } = new ShaftPose[2];

    /// <summary>Hydraulic motors, inside of the final drives; radius 0 for none.</summary>
    public ShaftPose[] Motors { get; } = new ShaftPose[2];

    public PartBox? OilTank { get; }

    /// <summary>To the left motor, to the right one, from the pump to the tank, then to the swivel; null for none. Every bend is square.</summary>
    public Vector3[]?[] Hoses { get; } = new Vector3[]?[4];

    /// <summary>The upright tube on the axis of a turntable that the oil goes through: hoses there would twist. Top first; radius 0 for none.</summary>
    public ShaftPose Swivel { get; }
}
