using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.Render.Vehicles;

/// <summary>
/// Dev look of what drives the belts (<see cref="TrackDrivetrain"/>), but for the shafts, which have their own renderer. Allocation-free.
/// </summary>
internal static class TrackDrivetrainMesh
{
    private const int Sides = 12;
    private const int HoseSides = 8;

    private static readonly Vector3 Blue = new(0.165f, 0.435f, 0.86f);
    private static readonly Vector3 HousingColor = new(0.40f, 0.42f, 0.46f);
    private static readonly Vector3 MotorColor = new(0.12f, 0.50f, 0.56f);
    private static readonly Vector3 HoseColor = new(0.16f, 0.42f, 0.90f);
    private static readonly Vector3 TankColor = new(0.55f, 0.42f, 0.16f);

    public static void AddSteeringUnit(ref PropMeshBuilder solid, TrackDrivetrain drive, in Matrix4x4 world)
    {
        if (drive.SteeringUnit is not { } unit)
        {
            return;
        }

        Box(ref solid, unit, Blue, world);
        if (drive.Drop is { } drop)
        {
            Box(ref solid, drop, Blue, world);
        }
    }

    public static void AddFinalDrives(ref PropMeshBuilder solid, TrackDrivetrain drive, in Matrix4x4 world)
    {
        foreach (ref readonly var housing in drive.FinalDrives.AsSpan())
        {
            Cylinder(ref solid, housing.Start, housing.End, housing.Radius, HousingColor, world);
        }
    }

    public static void AddMotors(ref PropMeshBuilder solid, TrackDrivetrain drive, in Matrix4x4 world)
    {
        foreach (ref readonly var motor in drive.Motors.AsSpan())
        {
            if (motor.Radius > 0f)
            {
                Cylinder(ref solid, motor.Start, motor.End, motor.Radius, MotorColor, world);
            }
        }
    }

    public static void AddOilTank(ref PropMeshBuilder mesh, TrackDrivetrain drive, in Matrix4x4 world)
    {
        if (drive.OilTank is { } tank)
        {
            Box(ref mesh, tank, TankColor, world);
        }
    }

    public static void AddOilTank(ref PropMeshBuilder mesh, in PartBox tank, in Matrix4x4 world) => Box(ref mesh, tank, TankColor, world);

    /// <param name="bodywork">Of the pump and the tank: other than <paramref name="world"/> on a turntable.</param>
    public static void AddHoses(ref PropMeshBuilder solid, TrackDrivetrain drive, in Matrix4x4 bodywork, in Matrix4x4 world)
    {
        for (var i = 0; i < drive.Hoses.Length; i++)
        {
            if (drive.Hoses[i] is { } hose)
            {
                AddHose(ref solid, hose, i < TrackDrivetrain.FirstTurning ? world : bodywork);
            }
        }

        if (drive.Swivel.Radius > 0f)
        {
            solid.AddRod(Vector3.Transform(drive.Swivel.Start, world), Vector3.Transform(drive.Swivel.End, world), drive.Swivel.Radius, Sides, Blue);
        }
    }

    /// <summary>Straight runs cut at half the angle where they meet: as thick in its bends as elsewhere.</summary>
    private static void AddHose(ref PropMeshBuilder solid, ReadOnlySpan<Vector3> path, in Matrix4x4 world)
    {
        Span<Vector3> ring = stackalloc Vector3[HoseSides]; // From the path.
        var way = Vector3.Normalize(path[1] - path[0]);
        var u = Vector3.Normalize(Vector3.Cross(way, MathF.Abs(way.Y) > 0.5f ? Vector3.UnitX : Vector3.UnitY));
        var v = Vector3.Cross(way, u);
        for (var s = 0; s < HoseSides; s++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * s / HoseSides);
            ring[s] = ((u * cos) + (v * sin)) * TrackDrivetrain.HoseRadius;
        }

        for (var i = 0; i + 1 < path.Length; i++)
        {
            way = Vector3.Normalize(path[i + 1] - path[i]);
            var cut = i + 2 < path.Length ? way + Vector3.Normalize(path[i + 2] - path[i + 1]) : way;
            var inside = Vector3.Transform((path[i] + path[i + 1]) * 0.5f, world);
            var (from, to) = (ring[^1], Slide(ring[^1], way, cut));
            for (var s = 0; s < HoseSides; s++)
            {
                var (nextFrom, nextTo) = (ring[s], Slide(ring[s], way, cut));
                solid.AddQuad(At(path[i], from, world), At(path[i + 1], to, world), At(path[i + 1], nextTo, world), At(path[i], nextFrom, world), inside, HoseColor);
                (from, to) = (nextFrom, nextTo);
                ring[s] = nextTo;
            }
        }

        // Along the run, to the plane square to the cut.
        static Vector3 Slide(Vector3 offset, Vector3 way, Vector3 cut) => offset - (way * (Vector3.Dot(offset, cut) / Vector3.Dot(way, cut)));

        static Vector3 At(Vector3 point, Vector3 offset, in Matrix4x4 world) => Vector3.Transform(point + offset, world);
    }

    /// <summary>The ring under the boxes of a turret.</summary>
    /// <param name="turned">Vehicle space to the world, the turret's turn first.</param>
    public static void AddRing(ref PropMeshBuilder solid, TurretDefinition turret, in Matrix4x4 turned)
    {
        if (turret.Boxes.Length > 0)
        {
            const float Gap = 0.005f; // As below.
            var box = turret.Boxes[0];
            var place = Matrix4x4.CreateRotationZ(MathF.PI * 0.5f) * Matrix4x4.CreateTranslation(0f, box.Bottom - (TurretDefinition.RingHeight * 0.5f), -turret.Forward) * turned;
            solid.AddCylinder(place, MathF.Min(box.Length, box.Width) * 0.45f, (TurretDefinition.RingHeight * 0.5f) - Gap, 24, HousingColor, HousingColor, HousingColor);
        }
    }

    /// <summary>The ring a body turns on; none for one that is fixed to its hull.</summary>
    public static void AddTurntable(ref PropMeshBuilder solid, VehicleDefinition d, in Matrix4x4 world)
    {
        if (d.Tracks!.TurntableRadius is > 0f and var radius)
        {
            const float Gap = 0.005f; // To the hull and to the body: no two faces at the same place.
            var middle = d.Chassis.CollisionBottom - (TracksDefinition.TurntableHeight * 0.5f);
            solid.AddCylinder(Matrix4x4.CreateRotationZ(MathF.PI * 0.5f) * Matrix4x4.CreateTranslation(0f, middle, 0f) * world, radius, (TracksDefinition.TurntableHeight * 0.5f) - Gap, 24, HousingColor, HousingColor, HousingColor);
        }
    }

    private static void Cylinder(ref PropMeshBuilder solid, Vector3 a, Vector3 b, float radius, Vector3 color, in Matrix4x4 world) =>
        solid.AddCylinder(Matrix4x4.CreateTranslation((a + b) * 0.5f) * world, radius, MathF.Abs(b.X - a.X) * 0.5f, Sides, color, color, color);

    private static void Box(ref PropMeshBuilder mesh, in PartBox box, Vector3 color, in Matrix4x4 world) =>
        mesh.AddBox(Matrix4x4.CreateTranslation(box.Center) * world, box.HalfExtents, color);
}
