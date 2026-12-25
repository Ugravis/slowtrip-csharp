using System.Numerics;
using Slowtrip.Sim.Interactables;

namespace Slowtrip.Render.Props;

/// <summary>
/// Dev look of a fuel station: see-through tank with its fuel, see-through pump housing, and as solids the mechanism:
/// pipe on the ground, pump, meter, hose and nozzle. Its markings are <see cref="FuelStation.BuildPaint"/>.
/// </summary>
public static class FuelStationMesh
{
    private const int Sides = 8;
    private const int TankSegments = 32;
    private const int HosePoints = 17;
    private const int BendPoints = 5;
    private const int PipePoints = 2 + (2 * BendPoints);
    private const int Rods = 2;
    private const int Boxes = 5;

    internal const float TankAlpha = 0.22f;
    private const float HousingAlpha = 0.25f;
    private const float FuelHeight = 1.1f; // The reservoir never runs out: always as deep.
    private const float PumpHeight = 0.42f;
    private const float MeterHeight = 1.4f;

    internal static readonly Vector3 ShellColor = new(0.92f, 0.94f, 0.97f);
    private static readonly Vector3 SaddleColor = new(0.09f, 0.10f, 0.12f);
    private static readonly Vector3 PipeColor = new(0.22f, 0.24f, 0.27f);
    private static readonly Vector3 MechanismColor = new(0.20f, 0.36f, 0.72f);
    private static readonly Vector3 HoseColor = new(0.03f, 0.03f, 0.04f);
    private static readonly Vector3 NozzleColor = new(0.75f, 0.10f, 0.08f);

    /// <summary>Vertices <see cref="Build"/> adds to the opaque mesh.</summary>
    public static int SolidVertices =>
        (Boxes * PropMeshBuilder.BoxVertexCount) + (Rods * PropMeshBuilder.RodVertexCount(Sides)) + PropMeshBuilder.RodVertexCount(TankSegments)
        + PropMeshBuilder.TubeVertexCount(PipePoints, Sides) + PropMeshBuilder.TubeVertexCount(HosePoints, Sides);

    /// <summary>Vertices <see cref="Build"/> adds at most to the translucent mesh.</summary>
    public static int ShellVertices =>
        FuelMesh.CylinderVertexCount(TankSegments) + PropMeshBuilder.CylinderVertexCount(TankSegments) + PropMeshBuilder.BoxVertexCount;

    /// <param name="solid">Of an opaque <see cref="PropRenderer"/>.</param>
    /// <param name="shell">Of a translucent one.</param>
    public static void Build(ref PropMeshBuilder solid, ref PropMeshBuilder shell, in Interactable station)
    {
        var world = Matrix4x4.CreateFromQuaternion(station.Rotation) * Matrix4x4.CreateTranslation(station.Position);
        var tank = FuelStation.TankCenter;

        // Back to front as the blending goes: fuel, then the walls around it.
        var tankSpace = Matrix4x4.CreateTranslation(tank) * world;
        FuelMesh.AddCylinder(ref shell, tankSpace, FuelStation.TankRadius, FuelStation.TankHalfLength, FuelHeight, TankSegments);
        shell.Alpha = TankAlpha;
        shell.AddCylinder(tankSpace, FuelStation.TankRadius, FuelStation.TankHalfLength, TankSegments, ShellColor, ShellColor, ShellColor);
        shell.Alpha = HousingAlpha;
        shell.AddBox(Matrix4x4.CreateTranslation(FuelStation.PumpCenter) * world, FuelStation.PumpHalfExtents, ShellColor, bottom: false);

        for (var side = -1f; side <= 1f; side += 2f)
        {
            var saddle = new Vector3(side * FuelStation.SaddleOffset, FuelStation.SaddleHalfExtents.Y, tank.Z);
            solid.AddBox(Matrix4x4.CreateTranslation(saddle) * world, FuelStation.SaddleHalfExtents, SaddleColor);
        }

        AddMechanism(ref solid, world);
    }

    private static void AddMechanism(ref PropMeshBuilder solid, in Matrix4x4 world)
    {
        // Pipe: from the bottom of the tank down to the ground, along it, and up to the pump.
        const float Bend = 0.35f;
        const float PumpBend = 0.15f;
        const float Low = FuelStation.PipeRadius;
        var tank = FuelStation.TankCenter;
        Span<Vector3> pipe = stackalloc Vector3[PipePoints];
        pipe[0] = new Vector3(0f, tank.Y - FuelStation.TankRadius + 0.03f, tank.Z);
        for (var i = 0; i < BendPoints; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.PI * 0.5f * i / (BendPoints - 1f));
            pipe[1 + i] = new Vector3(0f, Low + (Bend * (1f - sin)), tank.Z - (Bend * (1f - cos)));
            pipe[1 + BendPoints + i] = new Vector3(0f, Low + (PumpBend * (1f - cos)), PumpBend * (1f - sin));
        }

        pipe[^1] = new Vector3(0f, PumpHeight, 0f);
        Transform(pipe, world);
        solid.AddTube(pipe, FuelStation.PipeRadius, Sides, PipeColor);

        // Pump, riser, meter.
        solid.AddRod(Vector3.Transform(new Vector3(0f, PumpHeight, -0.2f), world), Vector3.Transform(new Vector3(0f, PumpHeight, 0.2f), world), 0.13f, TankSegments, MechanismColor);
        Rod(ref solid, new Vector3(0f, PumpHeight, 0f), new Vector3(0f, MeterHeight, 0f), 0.035f, PipeColor, world);
        solid.AddBox(Matrix4x4.CreateTranslation(0f, MeterHeight, 0f) * world, new Vector3(0.17f, 0.15f, 0.13f), MechanismColor);

        // Hose: out of the housing's front, a loop hanging almost to the ground, and up to the nozzle on its hook.
        var front = -FuelStation.PumpHalfExtents.Z;
        var outlet = new Vector3(-0.08f, MeterHeight, front - 0.12f);
        var nozzle = new Vector3(0.12f, 1.12f, front - 0.1f);
        Rod(ref solid, new Vector3(-0.08f, MeterHeight, -0.1f), outlet + new Vector3(0f, 0f, 0.02f), 0.028f, HoseColor, world);
        Span<Vector3> hose = stackalloc Vector3[HosePoints];
        for (var i = 0; i < HosePoints; i++)
        {
            var t = i / (HosePoints - 1f);
            hose[i] = Vector3.Lerp(outlet, nozzle, t * t * (3f - (2f * t))) - new Vector3(0f, 0.95f * MathF.Sin(MathF.PI * t), 0f);
        }

        Transform(hose, world);
        solid.AddTube(hose, 0.028f, Sides, HoseColor);
        solid.AddBox(Matrix4x4.CreateTranslation(nozzle + new Vector3(0f, 0.08f, 0f)) * world, new Vector3(0.035f, 0.11f, 0.05f), NozzleColor);
        solid.AddBox(Matrix4x4.CreateTranslation(nozzle + new Vector3(0f, 0.17f, 0.05f)) * world, new Vector3(0.025f, 0.025f, 0.1f), NozzleColor);
        solid.AddBox(Matrix4x4.CreateTranslation(nozzle.X, nozzle.Y + 0.02f, front - 0.02f) * world, new Vector3(0.07f, 0.03f, 0.03f), SaddleColor);
    }

    private static void Transform(Span<Vector3> points, in Matrix4x4 world)
    {
        foreach (ref var point in points)
        {
            point = Vector3.Transform(point, world);
        }
    }

    private static void Rod(ref PropMeshBuilder solid, Vector3 a, Vector3 b, float radius, Vector3 color, in Matrix4x4 world) =>
        solid.AddRod(Vector3.Transform(a, world), Vector3.Transform(b, world), radius, Sides, color);
}
