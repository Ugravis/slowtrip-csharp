using System.Numerics;
using Slowtrip.App.Input;
using Slowtrip.App.Localization;
using Slowtrip.App.Vehicles;
using Slowtrip.Physics;
using Slowtrip.Render;
using Slowtrip.Render.Lighting;
using Slowtrip.Render.Props;
using Slowtrip.Render.Terrain;
using Slowtrip.Render.Text;
using Slowtrip.Render.Vehicles;
using Slowtrip.Sim;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles;
using Slowtrip.Vehicles.Parking;

namespace Slowtrip.App;

/// <summary>
/// One loaded map: its simulation state (terrain, physics, vehicles), its GPU resources and its
/// saved camera views. Sessions stay resident while another map is shown, frozen (not ticked), so
/// switching back is instant and finds everything as it was.
/// </summary>
public sealed class MapSession : IDisposable
{
    private const float LabGridSpacing = 1f;
    private const float MannequinInset = 1f; // Meters behind the spawn's front edge.
    private const float SlotMargin = 0.5f; // Around the largest vehicle, per side.
    private const float SpawnBorder = 2f; // Flat ground around the parking row.
    private const float MannequinSpace = 4f; // Flat ground ahead of the parking row, for the mannequin.
    private const float LabelLift = 1.1f; // Sign centre above the tallest vehicle's roof.
    private const float LabelTextHeight = 0.2f;
    private const float LabelSideMargin = 0.15f; // Between the signs of neighbouring slots.

    private readonly Vector2[] _footprints;
    private readonly Vector2 _parkingSize;
    private readonly VehicleCatalog _catalog;
    private readonly Vector3[] _labelAnchors;
    private readonly float _labelLift;

    public MapSession(GpuContext gpu, in TerrainSettings settings, VehicleCatalog catalog)
    {
        var definitions = catalog.Definitions;
        _footprints = new Vector2[definitions.Length];
        for (var i = 0; i < definitions.Length; i++)
        {
            _footprints[i] = new Vector2(definitions[i].Chassis.Width, definitions[i].Chassis.Length);
        }

        _catalog = catalog;
        _labelAnchors = new Vector3[definitions.Length];
        foreach (var d in definitions)
        {
            _labelLift = MathF.Max(_labelLift, d.Chassis.Height + LabelLift);
        }

        _parkingSize = ParkingLayout.Measure(_footprints, SlotMargin);
        Map = new MapInstance(WithParking(settings));
        Physics = new PhysicsWorld();
        TerrainCollider.Build(Physics, Map.Terrain);
        Fleet = new VehicleFleet(Physics, definitions, ParkingLayout.Create(_footprints, ParkingCenter(), SlotMargin), Terrain.SampleHeight);
        Fleet.MaxLitVehicles = SceneLights.MaxSpots / 2; // Two headlamps each.
        StartVehicleIndex = Math.Max(Fleet.IndexOf(VehicleCatalog.StartVehicleId), 0);
        Fleet.Select(StartVehicleIndex);

        TerrainRenderer = new TerrainRenderer(gpu, Map.Terrain);
        PropRenderer = new PropRenderer(gpu, MannequinMesh.VertexCount + ((definitions.Length + 3) * PropMeshBuilder.BoxVertexCount));
        VehicleRenderer = new VehicleDevRenderer(gpu);
        SyncWithMap();
    }

    public MapInstance Map { get; }

    public TerrainMap Terrain => Map.Terrain;

    public PhysicsWorld Physics { get; }

    public VehicleFleet Fleet { get; }

    /// <summary>Vehicle active when the map starts or is reset.</summary>
    public int StartVehicleIndex { get; }

    public TerrainRenderer TerrainRenderer { get; }

    public PropRenderer PropRenderer { get; }

    public VehicleDevRenderer VehicleRenderer { get; }

    /// <summary>Camera poses saved when the map was last left; null before that.</summary>
    public CameraViews? Views { get; set; }

    /// <summary>One fixed simulation step: map clock, vehicles, physics.</summary>
    public void Tick(float dt)
    {
        Map.Tick(dt);
        Fleet.Tick(dt);
    }

    /// <summary>
    /// In place: chunk versions bump and the terrain remeshes over the next frames; the collision
    /// mesh is rebuilt and every vehicle goes back to its parking slot.
    /// </summary>
    public void Regenerate(in TerrainSettings settings)
    {
        Map.Regenerate(WithParking(settings));
        Physics.ClearStatic();
        TerrainCollider.Build(Physics, Terrain);
        Fleet.ResetToParking();
        SyncWithMap();
    }

    /// <summary>Back to the starting state: vehicles parked, engines and lights off, the start vehicle active. The terrain stays.</summary>
    public void Reset() => Fleet.Reset(StartVehicleIndex);

    /// <summary>A sign above each parking slot with the name of the vehicle it belongs to.</summary>
    public void AddParkingLabels(LabelRenderer labels)
    {
        var vehicles = Fleet.Vehicles;
        var maxWidth = Fleet.Parking.SlotSize.X - (2f * LabelSideMargin);
        for (var i = 0; i < vehicles.Length; i++)
        {
            labels.Add(_labelAnchors[i], UiText.Text(_catalog.NameOf(vehicles[i].Definition)), LabelTextHeight, maxWidth);
        }
    }

    public void Dispose()
    {
        TerrainRenderer.Dispose();
        PropRenderer.Dispose();
        VehicleRenderer.Dispose();
        Physics.Dispose();
    }

    /// <summary>Grows the flat spawn rectangle to hold the parking row and the mannequin ahead of it.</summary>
    private TerrainSettings WithParking(in TerrainSettings settings)
    {
        var needed = new Vector2(_parkingSize.X + (2f * SpawnBorder), _parkingSize.Y + SpawnBorder + MannequinSpace);
        return settings with { SpawnSize = Vector2.Max(settings.SpawnSize, needed) };
    }

    /// <summary>Row centred in X, against the back (-Z) of the spawn.</summary>
    private Vector2 ParkingCenter()
    {
        var spawn = Map.Spawn;
        return new Vector2(spawn.Center.X, spawn.Min.Y + SpawnBorder + (_parkingSize.Y * 0.5f));
    }

    /// <summary>
    /// Fits the terrain view to the map (altitude ramp over its actual height range, water level,
    /// Lab floor grid, spawn and parking outlines), and puts the mannequin back in the spawn.
    /// </summary>
    private void SyncWithMap()
    {
        var s = Terrain.Settings;
        var slots = Fleet.Parking.SlotCenters;
        for (var i = 0; i < slots.Length; i++)
        {
            _labelAnchors[i] = new Vector3(slots[i].X, Terrain.SampleHeight(slots[i].X, slots[i].Y) + _labelLift, slots[i].Y);
        }

        TerrainRenderer.View = TerrainRenderer.View with
        {
            AltitudeMin = MathF.Floor(Terrain.MinHeight),
            AltitudeMax = MathF.Ceiling(Terrain.MaxHeight),
            WaterLevel = s.Biomes.WaterLevel,
            GridSpacing = s.Kind == MapKind.Lab ? LabGridSpacing : 0f,
            GridOrigin = s.SpawnCenter,
            Spawn = s.Spawn,
            Parking = new SpawnZone((slots[0] + slots[^1]) * 0.5f, Fleet.Parking.Size),
            ParkingSlots = slots.Length,
        };

        var builder = PropRenderer.BeginMesh();
        MannequinMesh.Build(ref builder, Map.SpawnFrontPoint(MannequinInset), MannequinMesh.DefaultColor);
        PropRenderer.EndMesh(builder);
    }

}
