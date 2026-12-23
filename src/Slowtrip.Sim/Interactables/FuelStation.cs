using System.Numerics;
using Slowtrip.Sim.Courses;

namespace Slowtrip.Sim.Interactables;

/// <summary>Texts painted at the entry of a fuel station.</summary>
public enum FuelStationText
{
    Name,

    /// <summary>Left lane: the pump is on the vehicle's right.</summary>
    FillerRight,
    FillerLeft,
}

/// <summary>
/// Shape of a <see cref="InteractableKind.FuelPump"/>, in its own space: the pump at the origin, on a painted island
/// between two lanes along X. The tank it draws from (about 16 m³) lies beyond the lane behind it, parallel to the
/// lanes, on two saddles; a pipe on the ground joins them.
/// </summary>
public static class FuelStation
{
    /// <summary>Length of the hose: from the pump to a vehicle's body.</summary>
    public const float HoseReach = 4f;

    public const float TankRadius = 1f;
    public const float TankHalfLength = 2.5f;

    /// <summary>Distance of each saddle from the tank's middle.</summary>
    public const float SaddleOffset = 1.9f;

    /// <summary>Half sizes of the painted island, along and across the lanes.</summary>
    public const float IslandHalfLength = 3f;

    public const float IslandHalfWidth = 0.62f;

    /// <summary>Outer edge of the lane on each side of the pump.</summary>
    public const float LaneEdge = 5.1f;

    public const float LaneHalfLength = 9f;

    public const float PipeRadius = 0.07f;

    public static readonly Vector3 PumpCenter = new(0f, 0.85f, 0f);
    public static readonly Vector3 PumpHalfExtents = new(0.42f, 0.85f, 0.3f);
    public static readonly Vector3 TankCenter = new(0f, 1.5f, 9f);
    public static readonly Vector3 SaddleHalfExtents = new(0.09f, 0.45f, 0.93f);

    /// <summary>Box around the tank and its saddles, down to the ground.</summary>
    public static readonly Vector3 TankBoxCenter = new(0f, (TankCenter.Y + TankRadius) * 0.5f, TankCenter.Z);

    public static readonly Vector3 TankBoxHalfExtents = new(TankHalfLength, TankBoxCenter.Y, TankRadius);

    public static Interactable Create(Vector3 ground, Vector2 heading) => new(InteractableKind.FuelPump, ground, heading, HoseReach);

    /// <summary>
    /// Markings, in the style of the obstacle courses: the island, the hose's reach and the outer edge of both lanes.
    /// <paramref name="grid"/>: on ground showing the 1 m grid. Allocates.
    /// </summary>
    public static CourseMesh BuildPaint(in Interactable station, bool grid)
    {
        var f = Lanes(station);
        var paint = new GroundPaint(f.Ground);
        paint.Mesh.Grid = grid;
        paint.Outline(f, -IslandHalfWidth, IslandHalfWidth, -IslandHalfLength, IslandHalfLength, GroundPaint.White);
        paint.Circle(f.Origin, HoseReach, GroundPaint.LineWidth, GroundPaint.White);
        paint.Line(f.PointXZ(LaneEdge, -LaneHalfLength), f.PointXZ(LaneEdge, LaneHalfLength), GroundPaint.White);
        paint.Line(f.PointXZ(-LaneEdge, -LaneHalfLength), f.PointXZ(-LaneEdge, LaneHalfLength), GroundPaint.White);
        return paint.Mesh;
    }

    /// <summary>Place and style of a text on the ground at the lanes' entry, read by a driver coming in. Its words are the caller's.</summary>
    public static CourseLabel Label(in Interactable station, FuelStationText text)
    {
        const float LaneMiddle = (LaneEdge + IslandHalfWidth) * 0.5f;
        var f = Lanes(station);
        var (u, v, height, width) = text switch
        {
            FuelStationText.FillerRight => (LaneMiddle, -10.4f, GroundPaint.ValueHeight, LaneEdge - 1f),
            FuelStationText.FillerLeft => (-LaneMiddle, -10.4f, GroundPaint.ValueHeight, LaneEdge - 1f),
            _ => (0f, -12f, GroundPaint.NameHeight, 2f * LaneEdge),
        };
        return new CourseLabel(f.Point(u, v, GroundPaint.LineLift), -f.Direction(1f, 0f, 0f), f.Direction(0f, 1f, 0f), height, width, GroundPaint.White, null, null);
    }

    /// <summary>Along the lanes as they are driven: the pump faces the left one, the tank lies beyond the right one.</summary>
    private static CourseFrame Lanes(in Interactable station) =>
        new(new Vector2(station.Position.X, station.Position.Z), new Vector2(-station.Heading.Y, station.Heading.X), station.Position.Y);

    /// <summary>What vehicles bump into; the pipe is low enough to drive over. Allocates.</summary>
    public static CourseMesh BuildSolid(in Interactable station)
    {
        var mesh = new CourseMesh();
        var axes = Matrix4x4.CreateFromQuaternion(station.Rotation);
        mesh.AddBox(station.ToWorld(PumpCenter), axes, PumpHalfExtents, Vector3.One);
        var end = new Vector3(TankHalfLength, 0f, 0f);
        mesh.AddCylinder(station.ToWorld(TankCenter - end), station.ToWorld(TankCenter + end), TankRadius, 16, Vector3.One, Vector3.One);
        for (var side = -1f; side <= 1f; side += 2f)
        {
            mesh.AddBox(station.ToWorld(new Vector3(side * SaddleOffset, SaddleHalfExtents.Y, TankCenter.Z)), axes, SaddleHalfExtents, Vector3.One);
        }

        var pipe = new Vector3(0f, PipeRadius, 0f);
        mesh.AddCylinder(station.ToWorld(pipe), station.ToWorld(pipe with { Z = TankCenter.Z }), PipeRadius, 8, Vector3.One, Vector3.One);
        return mesh;
    }
}
