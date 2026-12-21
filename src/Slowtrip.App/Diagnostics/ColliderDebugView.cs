using System.Numerics;
using Slowtrip.Gameplay.Characters;
using Slowtrip.Render.Debug;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Diagnostics;

/// <summary>
/// Collision shapes overlay, in two independent parts. Bodies (dev panel, or F7): the body boxes and
/// suspension rays of every vehicle and the pedestrian's cylinder while on foot, rebuilt every frame
/// at the interpolated pose, in an overlay batch drawn over the whole scene. Terrain (dev panel): the
/// collision mesh of the camera's chunk, depth-tested, rebuilt only when the camera changes chunk or
/// that chunk changes. No allocation after construction.
/// </summary>
public sealed class ColliderDebugView
{
    private const float TerrainLift = 0.03f; // Above the ground it outlines, against z-fighting.
    private const float ContactSize = 0.08f;
    private const int CylinderSegments = 16;

    private static readonly uint TerrainColor = DebugLineRenderer.Rgba(70, 230, 120, 170);
    private static readonly uint BoxColor = DebugLineRenderer.Rgba(40, 220, 255);
    private static readonly uint RayColor = DebugLineRenderer.Rgba(255, 150, 40);
    private static readonly uint ContactColor = DebugLineRenderer.Rgba(255, 60, 60);
    private static readonly uint PedestrianColor = DebugLineRenderer.Rgba(40, 220, 255);

    private readonly DebugLineRenderer _terrainLines;
    private readonly DebugLineRenderer _lines;
    private TerrainMap? _builtMap;
    private int _builtChunkX = int.MinValue;
    private int _builtChunkZ = int.MinValue;
    private int _builtVersion = -1;
    private bool _bodiesCleared = true;

    /// <param name="terrainLines">Depth-tested batch for the terrain mesh.</param>
    /// <param name="bodyLines">Overlay batch (<see cref="DebugLineRenderer.Overlay"/>) for vehicles and pedestrian.</param>
    public ColliderDebugView(DebugLineRenderer terrainLines, DebugLineRenderer bodyLines)
    {
        _terrainLines = terrainLines;
        _lines = bodyLines;
    }

    /// <summary>Vehicles' boxes and rays, pedestrian's cylinder.</summary>
    public bool ShowBodies { get; set; }

    /// <summary>Terrain collision mesh of the camera's chunk.</summary>
    public bool ShowTerrain { get; set; }

    public void Update(MapSession session, float alpha, Vector3 cameraPosition)
    {
        UpdateTerrain(ShowTerrain ? session.Terrain : null, cameraPosition);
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
        foreach (var vehicle in session.Fleet.Vehicles)
        {
            AddVehicle(vehicle, alpha);
        }

        if (session.OnFoot)
        {
            AddPedestrian(session.Pedestrian, alpha);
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
        foreach (var box in vehicle.Colliders)
        {
            AddBox(position + Vector3.Transform(box.Center, rotation), box.HalfExtents, rotation);
        }

        var down = Vector3.Transform(-Vector3.UnitY, rotation);
        var layout = vehicle.Layout;
        var wheels = vehicle.Wheels;
        for (var i = 0; i < layout.Length; i++)
        {
            var mount = position + Vector3.Transform(layout[i].Mount, rotation);
            _lines.AddLine(mount, mount + (down * layout[i].Reach), RayColor);
            if (wheels[i].InContact)
            {
                AddCross(wheels[i].ContactPoint, ContactSize, ContactColor);
            }
        }
    }

    private void AddBox(Vector3 center, Vector3 half, Quaternion rotation)
    {
        var x = Vector3.Transform(new Vector3(half.X, 0f, 0f), rotation);
        var y = Vector3.Transform(new Vector3(0f, half.Y, 0f), rotation);
        var z = Vector3.Transform(new Vector3(0f, 0f, half.Z), rotation);
        for (var sy = -1f; sy <= 1f; sy += 2f)
        {
            for (var sz = -1f; sz <= 1f; sz += 2f)
            {
                var edge = center + (y * sy) + (z * sz);
                _lines.AddLine(edge - x, edge + x, BoxColor); // Along X.
            }

            for (var sx = -1f; sx <= 1f; sx += 2f)
            {
                var edge = center + (x * sx) + (y * sy);
                _lines.AddLine(edge - z, edge + z, BoxColor); // Along Z.
            }
        }

        for (var sx = -1f; sx <= 1f; sx += 2f)
        {
            for (var sz = -1f; sz <= 1f; sz += 2f)
            {
                var edge = center + (x * sx) + (z * sz);
                _lines.AddLine(edge - y, edge + y, BoxColor); // Along Y.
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
