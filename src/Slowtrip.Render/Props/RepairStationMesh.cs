using System.Numerics;
using Slowtrip.Sim.Interactables;

namespace Slowtrip.Render.Props;

/// <summary>Dev look of a repair station: a ribbed container, wooden crates and a red toolbox. Its markings are <see cref="RepairStation.BuildPaint"/>.</summary>
public static class RepairStationMesh
{
    private const int Ribs = 11; // Along each long side of the container.
    private const int DoorBars = 4;
    private const int DoorBoxes = 2;
    private const int BoxesPerCrate = 5;
    private const int ToolboxBoxes = 5;
    private const float RibDepth = 0.03f;
    private const float Plank = 0.05f;

    private static readonly Vector3 ContainerColor = new(0.13f, 0.30f, 0.42f);
    private static readonly Vector3 RibColor = new(0.16f, 0.36f, 0.50f);
    private static readonly Vector3 MetalColor = new(0.62f, 0.64f, 0.67f);
    private static readonly Vector3 WoodColor = new(0.58f, 0.43f, 0.25f);
    private static readonly Vector3 PlankColor = new(0.70f, 0.54f, 0.33f);
    private static readonly Vector3 ToolboxColor = new(0.75f, 0.10f, 0.08f);
    private static readonly Vector3 TrayColor = new(0.09f, 0.10f, 0.12f);

    /// <summary>Vertices <see cref="Build"/> adds.</summary>
    public static int SolidVertices =>
        (1 + (2 * Ribs) + DoorBoxes + DoorBars + ((RepairStation.Boxes.Length - 1) * BoxesPerCrate) + ToolboxBoxes) * PropMeshBuilder.BoxVertexCount;

    /// <param name="solid">Of an opaque <see cref="PropRenderer"/>.</param>
    public static void Build(ref PropMeshBuilder solid, in Interactable station)
    {
        var world = Matrix4x4.CreateFromQuaternion(station.Rotation) * Matrix4x4.CreateTranslation(station.Position);
        var boxes = RepairStation.Boxes;
        AddContainer(ref solid, boxes[RepairStation.Container], world);
        AddCrate(ref solid, boxes[RepairStation.Workbench], world);
        for (var i = RepairStation.FirstCrate; i < boxes.Length; i++)
        {
            AddCrate(ref solid, boxes[i], world);
        }

        var bench = boxes[RepairStation.Workbench];
        AddToolbox(ref solid, bench.Center + new Vector3(0f, bench.HalfExtents.Y, 0f), world);
    }

    /// <summary>Its walls are the collision box: the ribs reach its faces.</summary>
    private static void AddContainer(ref PropMeshBuilder solid, in LocalBox box, in Matrix4x4 world)
    {
        var half = box.HalfExtents;
        Box(ref solid, box.Center, half - new Vector3(RibDepth, 0f, RibDepth), ContainerColor, world);
        var step = 2f * half.X / Ribs;
        for (var i = 0; i < Ribs; i++)
        {
            var x = -half.X + ((i + 0.5f) * step);
            for (var side = -1f; side <= 1f; side += 2f)
            {
                Box(ref solid, box.Center + new Vector3(x, 0f, side * (half.Z - (RibDepth * 0.5f))), new Vector3(step * 0.27f, half.Y - 0.12f, RibDepth * 0.5f), RibColor, world);
            }
        }

        // Two doors at one end, each with two locking bars.
        for (var side = -1f; side <= 1f; side += 2f)
        {
            Box(ref solid, box.Center + new Vector3(half.X - (RibDepth * 0.75f), 0f, side * half.Z * 0.49f), new Vector3(RibDepth * 0.25f, half.Y - 0.12f, half.Z * 0.45f), RibColor, world);
            for (var bar = 0.3f; bar < 0.8f; bar += 0.4f)
            {
                Box(ref solid, box.Center + new Vector3(half.X - (RibDepth * 0.25f), 0f, side * half.Z * bar), new Vector3(RibDepth * 0.25f, half.Y - 0.08f, 0.02f), MetalColor, world);
            }
        }
    }

    /// <summary>A box with a lighter plank round each edge of its front and back, a finger proud.</summary>
    private static void AddCrate(ref PropMeshBuilder solid, in LocalBox box, in Matrix4x4 world)
    {
        const float Proud = 0.012f;
        var half = box.HalfExtents;
        Box(ref solid, box.Center, half - new Vector3(Proud), WoodColor, world);
        for (var side = -1f; side <= 1f; side += 2f)
        {
            Box(ref solid, box.Center + new Vector3(0f, side * (half.Y - Plank), 0f), new Vector3(half.X, Plank, half.Z), PlankColor, world);
            Box(ref solid, box.Center + new Vector3(side * (half.X - Plank), 0f, 0f), new Vector3(Plank, half.Y - (2f * Plank), half.Z), PlankColor, world);
        }
    }

    /// <summary>Standing on <paramref name="foot"/>: tray, lid, and a handle on two posts.</summary>
    private static void AddToolbox(ref PropMeshBuilder solid, Vector3 foot, in Matrix4x4 world)
    {
        Box(ref solid, foot + new Vector3(0f, 0.09f, 0f), new Vector3(0.27f, 0.09f, 0.13f), ToolboxColor, world);
        Box(ref solid, foot + new Vector3(0f, 0.2f, 0f), new Vector3(0.28f, 0.02f, 0.14f), TrayColor, world);
        Box(ref solid, foot + new Vector3(0f, 0.3f, 0f), new Vector3(0.16f, 0.015f, 0.018f), MetalColor, world);
        for (var side = -1f; side <= 1f; side += 2f)
        {
            Box(ref solid, foot + new Vector3(side * 0.145f, 0.2525f, 0f), new Vector3(0.015f, 0.0325f, 0.018f), MetalColor, world);
        }
    }

    private static void Box(ref PropMeshBuilder solid, Vector3 center, Vector3 half, Vector3 color, in Matrix4x4 world) =>
        solid.AddBox(Matrix4x4.CreateTranslation(center) * world, half, color);
}
