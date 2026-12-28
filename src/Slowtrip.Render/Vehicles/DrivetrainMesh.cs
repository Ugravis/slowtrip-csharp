using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Render.Vehicles;

/// <summary>
/// The parts between the engine and the wheels, and those around the engine: see-through blocks, but for the
/// transfer case and the pinions. The colours tell the state: engine green running, red broken, flickering on the starter; differentials blue
/// driven, red locked, grey left out. Shafts have their own renderer (<see cref="ShaftRenderer"/>).
/// </summary>
internal static class DrivetrainMesh
{
    /// <summary>Upper bound of the vertices of <see cref="AddEngine"/>.</summary>
    public const int EngineVertexCount = 2 * 36;

    private const int PipeSides = 10;
    private const int FanBlades = 6;

    private const float EngineAlpha = 0.34f;
    private const float EngineLitAlpha = 0.5f;
    private const float GearboxAlpha = 0.42f;
    private const float RadiatorAlpha = 0.45f;
    private const float BatteryAlpha = 0.36f;

    /// <summary>Room <see cref="ExhaustEdges"/> needs at most.</summary>
    public const int MaxExhaustEdges = 160;

    private static readonly Vector3 Blue = new(0.165f, 0.435f, 0.86f);
    private static readonly Vector3 Idle = new(0.42f, 0.44f, 0.46f);
    private static readonly Vector3 Locked = new(0.82f, 0.235f, 0.17f);
    private static readonly Vector3 EngineOff = new(0.165f, 0.185f, 0.205f);
    private static readonly Vector3 EngineOn = new(0.235f, 0.785f, 0.355f);
    private static readonly Vector3 EngineBroken = new(0.88f, 0.23f, 0.165f);
    private static readonly Vector3 GearboxColor = new(0.12f, 0.50f, 0.56f);
    private static readonly Vector3 RadiatorColor = new(0.30f, 0.62f, 0.80f);
    private static readonly Vector3 FanColor = new(0.86f, 0.88f, 0.90f);
    private static readonly Vector3 BatteryColor = new(0.36f, 0.26f, 0.62f);
    private static readonly Vector3 TerminalPlus = new(0.80f, 0.12f, 0.10f);
    private static readonly Vector3 TerminalMinus = new(0.08f, 0.08f, 0.09f);

    /// <summary>Shafts: white with blue stripes when the engine drives them, greys otherwise.</summary>
    public static readonly Vector4 DrivenShaft = new(0.95f, 0.96f, 0.98f, 1f);
    public static readonly Vector4 DrivenStripe = new(Blue, 1f);
    public static readonly Vector4 IdleShaft = new(0.44f, 0.46f, 0.48f, 1f);
    public static readonly Vector4 IdleStripe = new(0.30f, 0.32f, 0.35f, 1f);

    public static Vector3 DifferentialColor(Vehicle vehicle, int axle) =>
        !DrivetrainMotion.IsDriven(vehicle, axle) ? Idle : vehicle.DiffLocked ? Locked : Blue;

    /// <summary>The engine and its sump, in the colour of its state.</summary>
    public static void AddEngine(ref PropMeshBuilder translucent, DrivetrainLayout layout, Vehicle vehicle, in Matrix4x4 world)
    {
        var lit = vehicle.Cranking ? IgnitionFlicker.Level(vehicle) : vehicle.EngineBroken || vehicle.EngineRunning ? 1f : 0f;
        var color = Vector3.Lerp(EngineOff, vehicle.EngineBroken ? EngineBroken : EngineOn, lit);
        var before = translucent.Alpha;
        translucent.Alpha = float.Lerp(EngineAlpha, EngineLitAlpha, lit);
        AddBox(ref translucent, layout.Engine, color, world);
        if (layout.Sump is { } sump)
        {
            AddBox(ref translucent, sump, color, world);
        }

        translucent.Alpha = before;
    }

    /// <summary>What does not move on the body: gearbox, transfer case, radiator, battery, exhaust.</summary>
    public static void AddFixed(ref PropMeshBuilder solid, ref PropMeshBuilder shell, DrivetrainLayout layout, EngineDefinition engine, in Matrix4x4 world)
    {
        var before = shell.Alpha;
        shell.Alpha = GearboxAlpha;
        AddBox(ref shell, layout.Gearbox, GearboxColor, world);
        if (layout.TransferCase is { } transferCase)
        {
            AddBox(ref solid, transferCase, Blue, world);
        }

        shell.Alpha = RadiatorAlpha;
        AddBox(ref shell, new PartBox(engine.Radiator.Position, engine.Radiator.HalfExtents), RadiatorColor, world);

        var battery = new PartBox(engine.Battery.Position, engine.Battery.HalfExtents);
        shell.Alpha = BatteryAlpha;
        AddBox(ref shell, battery, BatteryColor, world);
        var terminal = new Vector3(0.018f, 0.014f, 0.018f);
        for (var side = -1f; side <= 1f; side += 2f)
        {
            var at = new Vector3(battery.Center.X + (side * battery.HalfExtents.X * 0.65f), battery.Max.Y + terminal.Y, battery.Center.Z);
            AddBox(ref shell, new PartBox(at, terminal), side < 0f ? TerminalMinus : TerminalPlus, world);
        }

        shell.Alpha = EngineAlpha; // As the engine at rest.
        AddExhaust(ref shell, engine.Exhaust, EngineOff, world);
        shell.Alpha = before;
    }

    /// <summary>The fan (<see cref="DrivetrainLayout.Fan"/>), turned by <paramref name="angle"/>.</summary>
    public static void AddFan(ref PropMeshBuilder solid, in PartBox box, float angle, in Matrix4x4 world)
    {
        var radius = box.HalfExtents.X;
        var center = box.Center;
        var hub = new Vector3(0f, 0f, 0.02f);
        solid.AddRod(Vector3.Transform(center - hub, world), Vector3.Transform(center + hub, world), radius * 0.2f, 8, FanColor);
        var blade = Matrix4x4.CreateRotationX(0.5f) * Matrix4x4.CreateTranslation(radius * 0.58f, 0f, 0f); // Pitched, then out along X.
        var fan = Matrix4x4.CreateTranslation(center) * world;
        for (var i = 0; i < FanBlades; i++)
        {
            var turned = blade * Matrix4x4.CreateRotationZ(angle + (i * MathF.Tau / FanBlades)) * fan;
            solid.AddBox(turned, new Vector3(radius * 0.42f, radius * 0.13f, 0.004f), FanColor);
        }
    }

    /// <summary>The double joint at the end of the shaft that goes through a hinge: a block turned half as much as the vehicle is folded.</summary>
    public static void AddJoint(ref PropMeshBuilder solid, in ShaftPose shaft, float yaw, in Matrix4x4 world) =>
        solid.AddBox(Matrix4x4.CreateRotationY(yaw * 0.5f) * Matrix4x4.CreateTranslation(shaft.End) * world, new Vector3(0.09f, 0.09f, 0.11f), Blue);

    /// <summary>Housings reaching from the differentials to the joints of a propshaft.</summary>
    public static void AddPinions(ref PropMeshBuilder solid, in ShaftPose shaft, Vector3 startColor, Vector3 endColor, in Matrix4x4 world)
    {
        var along = Vector3.Normalize(shaft.End - shaft.Start);
        var reach = shaft.Radius * 4.2f; // Into the ball.
        var radius = shaft.Radius * 1.9f;
        if (shaft.PinionAtStart)
        {
            solid.AddRod(Vector3.Transform(shaft.Start - (along * reach), world), Vector3.Transform(shaft.Start, world), radius, PipeSides, startColor);
        }

        if (shaft.PinionAtEnd)
        {
            solid.AddRod(Vector3.Transform(shaft.End, world), Vector3.Transform(shaft.End + (along * reach), world), radius, PipeSides, endColor);
        }
    }

    /// <summary>Shaft space (along Z from its start) to vehicle space.</summary>
    public static Matrix4x4 ShaftToVehicle(in ShaftPose shaft)
    {
        var z = Vector3.Normalize(shaft.End - shaft.Start);
        var x = Vector3.Normalize(Vector3.Cross(MathF.Abs(z.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX, z));
        var y = Vector3.Cross(z, x);
        var a = shaft.Start;
        return new Matrix4x4(x.X, x.Y, x.Z, 0f, y.X, y.Y, y.Z, 0f, z.X, z.Y, z.Z, 0f, a.X, a.Y, a.Z, 1f);
    }

    public static void AddExhaust(ref PropMeshBuilder shell, ExhaustDefinition exhaust, Vector3 color, in Matrix4x4 world)
    {
        AddExhaust(ref shell, exhaust, 1f, color, world);
        if (exhaust.Mirrored)
        {
            AddExhaust(ref shell, exhaust, -1f, color, world);
        }
    }

    private static void AddExhaust(ref PropMeshBuilder shell, ExhaustDefinition exhaust, float side, Vector3 color, in Matrix4x4 world)
    {
        var mirror = new Vector3(side, 1f, 1f);
        Span<Vector3> path = stackalloc Vector3[exhaust.Path.Length];
        for (var i = 0; i < path.Length; i++)
        {
            path[i] = Vector3.Transform(exhaust.Path[i].Position * mirror, world);
        }

        var after = exhaust.MufflerAfter;
        var from = path[after];
        var to = path[after + 1];
        var middle = (from + to) * 0.5f;
        var half = MufflerHalf(exhaust, from, to);
        shell.AddRod(middle - half, middle + half, exhaust.MufflerRadius, PipeSides, color);

        // The pipe stops at the muffler: it would show through it.
        Span<Vector3> pipe = stackalloc Vector3[path.Length];
        path[..(after + 1)].CopyTo(pipe);
        pipe[after + 1] = middle - half;
        shell.AddTube(pipe[..(after + 2)], exhaust.Radius, PipeSides, color);
        path[after] = middle + half;
        shell.AddTube(path[after..], exhaust.Radius, PipeSides, color);
    }

    /// <summary>Half the muffler, along the pipe; never quite as long as the straight it is on.</summary>
    private static Vector3 MufflerHalf(ExhaustDefinition exhaust, Vector3 from, Vector3 to)
    {
        var straight = Vector3.Distance(from, to);
        return (to - from) * (MathF.Min(exhaust.MufflerLength, straight * 0.98f) * 0.5f / straight);
    }

    /// <summary>The outline of an exhaust: the rims of its mufflers, the ends of its pipes, and a line along the top and the bottom. Vehicle space.</summary>
    /// <returns>How many are written to <paramref name="edges"/>.</returns>
    public static int ExhaustEdges(ExhaustDefinition exhaust, Span<(Vector3 A, Vector3 B)> edges)
    {
        var count = 0;
        var path = exhaust.Path;
        for (var side = 1f; side >= (exhaust.Mirrored ? -1f : 1f); side -= 2f)
        {
            var mirror = new Vector3(side, 1f, 1f);
            var from = path[exhaust.MufflerAfter].Position * mirror;
            var to = path[exhaust.MufflerAfter + 1].Position * mirror;
            var axis = Vector3.Normalize(to - from);
            var half = MufflerHalf(exhaust, from, to);
            var middle = (from + to) * 0.5f;
            Ring(edges, middle - half, axis, exhaust.MufflerRadius);
            Ring(edges, middle + half, axis, exhaust.MufflerRadius);
            for (var end = -1f; end <= 1f; end += 2f)
            {
                edges[count++] = (middle - half + Over(axis, end * exhaust.MufflerRadius), middle + half + Over(axis, end * exhaust.MufflerRadius));
                var previous = Vector3.Zero;
                for (var i = 0; i < path.Length; i++)
                {
                    var along = Vector3.Normalize((path[Math.Min(i + 1, path.Length - 1)].Position - path[Math.Max(i - 1, 0)].Position) * mirror);
                    var point = (path[i].Position * mirror) + Over(along, end * exhaust.Radius);
                    if (i == exhaust.MufflerAfter + 1) // Up to the muffler, and on from it.
                    {
                        var over = Over(axis, end * exhaust.Radius);
                        edges[count++] = (previous, middle - half + over);
                        edges[count++] = (middle + half + over, point);
                    }
                    else if (i > 0)
                    {
                        edges[count++] = (previous, point);
                    }

                    previous = point;
                }
            }

            Ring(edges, path[0].Position * mirror, Vector3.Normalize((path[1].Position - path[0].Position) * mirror), exhaust.Radius);
            Ring(edges, path[^1].Position * mirror, Vector3.Normalize((path[^1].Position - path[^2].Position) * mirror), exhaust.Radius);
        }

        return count;

        // From the middle of a pipe to its top; of one that stands, to its front.
        static Vector3 Over(Vector3 axis, float radius)
        {
            var up = MathF.Abs(axis.Y) < 0.9f ? Vector3.UnitY : -Vector3.UnitZ;
            return Vector3.Normalize(up - (axis * Vector3.Dot(up, axis))) * radius;
        }

        void Ring(Span<(Vector3 A, Vector3 B)> to, Vector3 center, Vector3 axis, float radius)
        {
            var u = Vector3.Normalize(Vector3.Cross(axis, MathF.Abs(axis.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)) * radius;
            var v = Vector3.Cross(axis, u);
            var previous = center + u;
            for (var k = 1; k <= PipeSides; k++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * k / PipeSides);
                var next = center + (u * cos) + (v * sin);
                to[count++] = (previous, next);
                previous = next;
            }
        }
    }

    private static void AddBox(ref PropMeshBuilder mesh, in PartBox box, Vector3 color, in Matrix4x4 world) =>
        mesh.AddBox(Matrix4x4.CreateTranslation(box.Center) * world, box.HalfExtents, color);
}
