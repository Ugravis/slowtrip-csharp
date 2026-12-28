using System.Numerics;
using Slowtrip.Gameplay.Characters;
using Slowtrip.Physics;
using Slowtrip.Render;
using Slowtrip.Render.Debug;
using Slowtrip.Sim.Courses;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Diagnostics;

/// <summary>
/// Collision shapes overlay, in two independent parts (dev panel, or F7). Colliders: everything but
/// the heightmap. Moving ones (vehicles' boxes, wheel stand-ins and suspension rays, cones, the
/// pedestrian on foot) are rebuilt every frame in an overlay batch drawn over the whole scene; course
/// obstacles are depth-tested and built once, on first display. Terrain: the heightmap collision mesh
/// of the camera's chunk, rebuilt only when the camera changes chunk or that chunk changes. No
/// allocation per frame.
/// </summary>
public sealed class ColliderDebugView
{
    private const float TerrainLift = 0.03f; // Above the ground it outlines, against z-fighting.
    private const float ContactSize = 0.08f;
    private const float CourseLift = 0.01f; // Along the face normal, against z-fighting.
    private const int CylinderSegments = 16;

    private static readonly uint TerrainColor = DebugLineRenderer.Rgba(70, 230, 120, 170);
    private static readonly uint BoxColor = DebugLineRenderer.Rgba(40, 220, 255);
    private static readonly uint RayColor = DebugLineRenderer.Rgba(255, 150, 40);
    private static readonly uint ContactColor = DebugLineRenderer.Rgba(255, 60, 60);
    private static readonly uint WheelColor = DebugLineRenderer.Rgba(190, 120, 255);
    private static readonly uint PropColor = DebugLineRenderer.Rgba(255, 230, 60);
    private static readonly uint CourseColor = DebugLineRenderer.Rgba(255, 80, 200);
    private static readonly uint PedestrianColor = DebugLineRenderer.Rgba(40, 220, 255);

    private readonly DebugLineRenderer _terrainLines;
    private readonly DebugLineRenderer _lines;
    private TerrainMap? _builtMap;
    private int _builtChunkX = int.MinValue;
    private int _builtChunkZ = int.MinValue;
    private int _builtVersion = -1;
    private bool _bodiesCleared = true;
    private LabCourse? _builtCourse;

    /// <param name="terrainLines">Depth-tested batch for the terrain mesh.</param>
    /// <param name="bodyLines">Overlay batch (<see cref="DebugLineRenderer.Overlay"/>) for vehicles and pedestrian.</param>
    public ColliderDebugView(DebugLineRenderer terrainLines, DebugLineRenderer bodyLines)
    {
        _terrainLines = terrainLines;
        _lines = bodyLines;
    }

    /// <summary>Batch for the course obstacles, depth-tested; null until <see cref="CreateCourseBatch"/>.</summary>
    public DebugLineRenderer? CourseLines { get; private set; }

    /// <summary>Every collider but the heightmap.</summary>
    public bool ShowBodies { get; set; }

    /// <summary>Terrain collision mesh of the camera's chunk.</summary>
    public bool ShowTerrain { get; set; }

    public void Update(MapSession session, float alpha, Vector3 cameraPosition)
    {
        UpdateTerrain(ShowTerrain ? session.Terrain : null, cameraPosition);
        UpdateCourse(ShowBodies ? session.Course : null);
        if (!ShowBodies)
        {
            if (!_bodiesCleared)
            {
                _lines.Clear();
                _bodiesCleared = true;
            }

            return;
        }

        _bodiesCleared = false;
        _lines.Clear();
        foreach (var vehicle in session.Fleet.All)
        {
            AddVehicle(vehicle, alpha);
        }

        if (session.Cones != null)
        {
            foreach (var cone in session.Cones.Bodies)
            {
                AddBoxes(MapSession.ConeColliders, cone.Position, cone.Rotation, PropColor);
            }
        }

        foreach (var box in session.InteractableBoxes)
        {
            AddBox(box.Center, box.HalfExtents, box.Rotation, PropColor);
        }

        if (session.OnFoot)
        {
            AddPedestrian(session.Pedestrian, alpha);
        }
    }

    /// <summary>
    /// Sizes and creates the batch of <paramref name="course"/>'s obstacles, once: the caller adds it to
    /// the frame's overlays. Allocates.
    /// </summary>
    public DebugLineRenderer CreateCourseBatch(GpuContext gpu, LabCourse course)
    {
        var edges = 0;
        ForEachEdge(course, (_, _) => edges++);
        return CourseLines = new DebugLineRenderer(gpu, edges);
    }

    /// <param name="course">Null when hidden.</param>
    private void UpdateCourse(LabCourse? course)
    {
        if (CourseLines == null || course == _builtCourse)
        {
            return;
        }

        _builtCourse = course;
        CourseLines.Clear();
        if (course != null)
        {
            ForEachEdge(course, (a, b) => CourseLines.AddLine(a, b, CourseColor)); // Once per display.
        }
    }

    /// <summary>Each triangle edge of the obstacles once, even when two triangles share it.</summary>
    private static void ForEachEdge(LabCourse course, Action<Vector3, Vector3> edge)
    {
        var seen = new HashSet<(Vector3, Vector3)>();
        foreach (var mesh in course.Solids)
        {
            var vertices = mesh.Vertices;
            var indices = mesh.Indices;
            for (var i = 0; i < indices.Length; i++)
            {
                var from = vertices[indices[i]];
                var to = vertices[indices[i % 3 == 2 ? i - 2 : i + 1]];
                var a = from.Position + (from.Normal * CourseLift);
                var b = to.Position + (to.Normal * CourseLift);
                if (!seen.Contains((b, a)) && seen.Add((a, b)))
                {
                    edge(a, b);
                }
            }
        }
    }

    /// <param name="map">Null when hidden.</param>
    private void UpdateTerrain(TerrainMap? map, Vector3 cameraPosition)
    {
        if (map == null)
        {
            if (_builtMap != null)
            {
                _terrainLines.Clear();
                _builtMap = null;
            }

            return;
        }

        var s = map.Settings;
        var cx = (int)MathF.Floor(cameraPosition.X / s.ChunkWorldSize);
        var cz = (int)MathF.Floor(cameraPosition.Z / s.ChunkWorldSize);
        var inside = cx >= 0 && cz >= 0 && cx < s.ChunksX && cz < s.ChunksZ;
        var version = inside ? map.GetChunk(cx, cz).Version : -1;
        if (map == _builtMap && cx == _builtChunkX && cz == _builtChunkZ && version == _builtVersion)
        {
            return;
        }

        _builtMap = map;
        (_builtChunkX, _builtChunkZ, _builtVersion) = (cx, cz, version);
        _terrainLines.Clear();
        if (inside)
        {
            AddChunk(map, cx * s.ChunkCells, cz * s.ChunkCells, s.ChunkCells);
        }
    }

    /// <summary>Same cells and diagonals as <see cref="Slowtrip.Physics.TerrainCollider"/>: edges a-c, a-b and c-b per cell.</summary>
    private void AddChunk(TerrainMap map, int x0, int z0, int cells)
    {
        var lift = new Vector3(0f, TerrainLift, 0f);
        for (var z = 0; z <= cells; z++)
        {
            for (var x = 0; x <= cells; x++)
            {
                var a = map.GetVertex(x0 + x, z0 + z) + lift;
                if (x < cells)
                {
                    _terrainLines.AddLine(a, map.GetVertex(x0 + x + 1, z0 + z) + lift, TerrainColor);
                }

                if (z < cells)
                {
                    _terrainLines.AddLine(a, map.GetVertex(x0 + x, z0 + z + 1) + lift, TerrainColor);
                }

                if (x < cells && z < cells)
                {
                    _terrainLines.AddLine(map.GetVertex(x0 + x + 1, z0 + z) + lift, map.GetVertex(x0 + x, z0 + z + 1) + lift, TerrainColor);
                }
            }
        }
    }

    private void AddVehicle(Vehicle vehicle, float alpha)
    {
        vehicle.InterpolateBody(alpha, out var position, out var rotation);
        AddBoxes(vehicle.Colliders, position, rotation, BoxColor);
        if (vehicle.Interior != null)
        {
            AddBoxes(vehicle.WalkColliders, position, rotation, PedestrianColor);
        }

        AddBoxes(vehicle.WheelColliders, position, rotation, WheelColor);
        AddBoxes(vehicle.UnderbodyColliders, position, rotation, WheelColor);

        for (var i = 0; i < vehicle.WalkwayCount; i++)
        {
            var walkway = vehicle.Walkway(i);
            AddBox(position + Vector3.Transform(walkway.Center, rotation), walkway.HalfExtents, rotation * walkway.Rotation, WheelColor);
        }

        var down = Vector3.Transform(-Vector3.UnitY, rotation);
        var layout = vehicle.Layout;
        var wheels = vehicle.Wheels;
        for (var i = 0; i < layout.Length; i++)
        {
            var place = vehicle.Definition.IsHinged(layout[i].Axle) ? Vector3.Transform(layout[i].Mount, vehicle.InterpolateHinge(alpha)) : layout[i].Mount;
            var mount = position + Vector3.Transform(place, rotation);
            _lines.AddLine(mount, mount + (down * layout[i].Reach), RayColor);
            if (wheels[i].InContact)
            {
                AddCross(wheels[i].ContactPoint, ContactSize, ContactColor);
            }
        }
    }

    private void AddBoxes(ReadOnlySpan<ColliderBox> boxes, Vector3 position, Quaternion rotation, uint color)
    {
        foreach (var box in boxes)
        {
            AddBox(position + Vector3.Transform(box.Center, rotation), box.HalfExtents, rotation * box.Rotation, color);
        }
    }

    private void AddBox(Vector3 center, Vector3 half, Quaternion rotation, uint color)
    {
        var x = Vector3.Transform(new Vector3(half.X, 0f, 0f), rotation);
        var y = Vector3.Transform(new Vector3(0f, half.Y, 0f), rotation);
        var z = Vector3.Transform(new Vector3(0f, 0f, half.Z), rotation);
        for (var sy = -1f; sy <= 1f; sy += 2f)
        {
            for (var sz = -1f; sz <= 1f; sz += 2f)
            {
                var edge = center + (y * sy) + (z * sz);
                _lines.AddLine(edge - x, edge + x, color); // Along X.
            }

            for (var sx = -1f; sx <= 1f; sx += 2f)
            {
                var edge = center + (x * sx) + (y * sy);
                _lines.AddLine(edge - z, edge + z, color); // Along Z.
            }
        }

        for (var sx = -1f; sx <= 1f; sx += 2f)
        {
            for (var sz = -1f; sz <= 1f; sz += 2f)
            {
                var edge = center + (x * sx) + (z * sz);
                _lines.AddLine(edge - y, edge + y, color); // Along Y.
            }
        }
    }

    /// <summary>Upright cylinder: <see cref="PedestrianSettings.Radius"/> by the current height, from the feet.</summary>
    private void AddPedestrian(Pedestrian pedestrian, float alpha)
    {
        var feet = pedestrian.InterpolatedEye(alpha) - new Vector3(0f, pedestrian.EyeHeight, 0f);
        var top = new Vector3(0f, pedestrian.Height, 0f);
        var radius = pedestrian.Settings.Radius;
        var previous = feet + new Vector3(radius, 0f, 0f);
        for (var i = 1; i <= CylinderSegments; i++)
        {
            var angle = i * (MathF.Tau / CylinderSegments);
            var point = feet + new Vector3(MathF.Cos(angle) * radius, 0f, MathF.Sin(angle) * radius);
            _lines.AddLine(previous, point, PedestrianColor);
            _lines.AddLine(previous + top, point + top, PedestrianColor);
            if ((i & 3) == 0)
            {
                _lines.AddLine(point, point + top, PedestrianColor);
            }

            previous = point;
        }
    }

    private void AddCross(Vector3 center, float size, uint color)
    {
        _lines.AddLine(center - new Vector3(size, 0f, 0f), center + new Vector3(size, 0f, 0f), color);
        _lines.AddLine(center - new Vector3(0f, size, 0f), center + new Vector3(0f, size, 0f), color);
        _lines.AddLine(center - new Vector3(0f, 0f, size), center + new Vector3(0f, 0f, size), color);
    }
}
