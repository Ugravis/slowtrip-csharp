using Slowtrip.App.Input;
using Slowtrip.Render;
using Slowtrip.Render.Props;
using Slowtrip.Render.Terrain;
using Slowtrip.Sim;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.App;

/// <summary>
/// One loaded map: its simulation state, its GPU resources and its saved camera views. Sessions
/// stay resident while another map is shown, frozen (not ticked), so switching back is instant
/// and finds everything as it was.
/// </summary>
public sealed class MapSession : IDisposable
{
    private const float LabGridSpacing = 1f;
    private const float MannequinInset = 1f; // Meters behind the spawn's front edge.

    public MapSession(GpuContext gpu, in TerrainSettings settings)
    {
        Map = new MapInstance(settings);
        TerrainRenderer = new TerrainRenderer(gpu, Map.Terrain);
        PropRenderer = new PropRenderer(gpu, MannequinMesh.VertexCount);
        SyncWithMap();
    }

    public MapInstance Map { get; }

    public TerrainMap Terrain => Map.Terrain;

    public TerrainRenderer TerrainRenderer { get; }

    public PropRenderer PropRenderer { get; }

    /// <summary>Camera poses saved when the map was last left; null before that.</summary>
    public CameraViews? Views { get; set; }

    /// <summary>In place: chunk versions bump and the terrain remeshes over the next frames.</summary>
    public void Regenerate(in TerrainSettings settings)
    {
        Map.Regenerate(settings);
        SyncWithMap();
    }

    public void Dispose()
    {
        TerrainRenderer.Dispose();
        PropRenderer.Dispose();
    }

    /// <summary>
    /// Fits the terrain view to the map (altitude ramp over its actual height range, water level,
    /// Lab floor grid, spawn outline) and puts the mannequin back in the spawn.
    /// </summary>
    private void SyncWithMap()
    {
        var s = Terrain.Settings;
        TerrainRenderer.View = TerrainRenderer.View with
        {
            AltitudeMin = MathF.Floor(Terrain.MinHeight),
            AltitudeMax = MathF.Ceiling(Terrain.MaxHeight),
            WaterLevel = s.Biomes.WaterLevel,
            GridSpacing = s.Kind == MapKind.Lab ? LabGridSpacing : 0f,
            GridOrigin = s.SpawnCenter,
            Spawn = s.Spawn,
        };

        var builder = PropRenderer.BeginMesh();
        MannequinMesh.Build(ref builder, Map.SpawnFrontPoint(MannequinInset), MannequinMesh.DefaultColor);
        PropRenderer.EndMesh(builder);
    }
}
