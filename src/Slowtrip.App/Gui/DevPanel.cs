using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.Render.Lighting;
using Slowtrip.App.Localization;
using Slowtrip.Render.Terrain;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>
/// Developer panel docked to the right edge, scrollable when taller than the screen (toggle with F2): edits a copy of the terrain
/// settings and requests a regeneration. With "Auto" on, a slider commits on release, never
/// while dragging, so generation does not run every frame. Allocation-free while idle.
/// </summary>
public sealed unsafe class DevPanel
{
    private const ImGuiWindowFlags PanelFlags = ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings
        | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoCollapse
        | ImGuiWindowFlags.NoTitleBar;

    private TerrainSettings _edit;
    private bool _collapsed = true;
    private bool _regenerate;
    private bool _committed;

    private readonly UiScale _uiScale;
    private readonly SunSettings _sun;

    public DevPanel(in TerrainSettings current, UiScale uiScale, SunSettings sun)
    {
        _edit = current;
        _uiScale = uiScale;
        _sun = sun;
    }

    /// <summary>Discards pending edits, e.g. after a map switch.</summary>
    public void Reset(in TerrainSettings current)
    {
        _edit = current;
        _regenerate = false;
        _committed = false;
    }

    public bool Visible { get; set; } = true;

    /// <summary>Width of the panel last frame, 0 before the first draw: other panels align on it.</summary>
    public float Width { get; private set; }

    /// <summary>Height the panel needs to show everything, as of last frame: the column is shared with it.</summary>
    public float WantedHeight { get; private set; }

    /// <summary>Chunk borders (<see cref="Slowtrip.App.Diagnostics.ChunkDebugView"/>); also toggled with F3.</summary>
    public bool ShowChunks { get; set; }

    /// <summary>Every collider but the heightmap (<see cref="Slowtrip.App.Diagnostics.ColliderDebugView"/>); also toggled with F7.</summary>
    public bool ShowColliders { get; set; }

    /// <summary>Heightmap collision mesh of the camera's chunk.</summary>
    public bool ShowTerrainColliders { get; set; }

    /// <summary>Anchors around the driven vehicle's winch, by verdict; also toggled with F8.</summary>
    public bool ShowAnchors { get; set; }

    /// <summary>Vehicles' centre of mass, marked over the scene (<see cref="CenterOfMassMarkers"/>).</summary>
    public bool ShowCenterOfMass { get; set; } = true;

    /// <summary>Regenerates as soon as an edit is committed.</summary>
    public bool AutoRegenerate { get; set; } = true;

    /// <summary>Duration of the last (re)generation, shown in the panel.</summary>
    public double LastGenerationMs { get; set; }

    /// <summary>Returns true once per regeneration request, with the settings to generate.</summary>
    public bool TryTakeRegenerateRequest(out TerrainSettings settings)
    {
        settings = _edit;
        var requested = _regenerate;
        _regenerate = false;
        return requested;
    }

    /// <param name="vehicle">The active vehicle, whose fuel, damage and cargo the panel sets.</param>
    /// <param name="view">Terrain view settings, edited in place.</param>
    /// <param name="cameraSpeed">Camera base speed, edited in place.</param>
    /// <param name="top">Y of the panel's top edge, in display coordinates.</param>
    public void Draw(TerrainMap map, Vehicle vehicle, Vector3 cameraPosition, ref TerrainView view, ref float cameraSpeed, float top, float bottom)
    {
        if (!Visible)
        {
            return;
        }

        var display = ImGui.GetIO().DisplaySize;
        var width = UiTheme.Scaled(UiTheme.PanelWidth);
        ImGui.SetNextWindowPos(new Vector2(display.X - 10f, top), ImGuiCond.Always, new Vector2(1f, 0f));
        // Fixed width; auto height down to the bottom limit, taller contents scroll.
        ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0f), new Vector2(width, MathF.Max(bottom - top, 100f)));
        ImGui.SetNextWindowBgAlpha(0.8f);
        if (ImGui.Begin("Dev panel"u8, PanelFlags))
        {
            Width = ImGui.GetWindowSize().X;
            _committed = false;
            if (UiWidgets.PanelHeader(UiText.Text(TextId.DevPanelTitle), ref _collapsed))
            {
                Span<byte> buf = stackalloc byte[160];
                DrawInterface();
                DrawView(ref view);
                DrawLighting();
                DrawDebug(vehicle);
                DrawMap(buf, map);
                DrawRelief();
                DrawBiomes();
                DrawCamera(buf, map, cameraPosition, ref cameraSpeed);
            }

            if (_committed && AutoRegenerate)
            {
                _regenerate = true;
            }

            // Content height, scrolled or not: the cursor is in content coordinates.
            WantedHeight = ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y + ImGui.GetStyle().WindowPadding.Y;
        }

        ImGui.End();
    }

    private static void DrawCamera(Span<byte> buf, TerrainMap map, Vector3 cameraPosition, ref float cameraSpeed)
    {
        if (!UiWidgets.BeginSection(UiText.Label(TextId.SectionCamera)))
        {
            return;
        }

        UiWidgets.Slider(UiText.Label(TextId.CameraSpeed), ref cameraSpeed, 1f, 500f, "F0", logarithmic: true);
        var biome = map.BiomeAt(cameraPosition.X, cameraPosition.Z);
        ImGuiText.Line(buf, $"{UiText.Text(TextId.Ground)} {map.SampleHeight(cameraPosition.X, cameraPosition.Z):F1} m   {UiText.Text(TextId.Biome)} ");
        ImGui.SameLine(0f, 0f);
        ImGui.TextUnformatted(UiText.Text(UiNames.Biome(biome)));
        UiWidgets.EndSection();
    }

    private static void DrawView(ref TerrainView view)
    {
        if (!UiWidgets.BeginSection(UiText.Label(TextId.SectionView)))
        {
            return;
        }

        UiWidgets.RowLabel(UiText.Text(TextId.ViewMode));
        ImGui.SetNextItemWidth(-float.Epsilon);
        if (ImGui.BeginCombo("##mode"u8, UiText.Text(UiNames.ViewMode(view.Mode))))
        {
            for (var i = 0; i < TerrainView.ModeCount; i++)
            {
                var mode = (TerrainViewMode)i;
                if (ImGui.Selectable(UiText.Label(UiNames.ViewMode(mode)), mode == view.Mode))
                {
                    view.Mode = mode;
                }
            }

            ImGui.EndCombo();
        }

        var contours = view.Contours;
        UiWidgets.RowLabel(UiText.Text(TextId.ContourLines));
        if (UiWidgets.Checkbox("##contours"u8, ref contours))
        {
            view.Contours = contours;
        }

        if (contours)
        {
            var interval = view.ContourInterval;
            UiWidgets.Slider(UiText.Label(TextId.ContourInterval), ref interval, 1f, 50f, "F0");
            view.ContourInterval = interval;

            var major = view.MajorContourEvery;
            UiWidgets.Slider(UiText.Label(TextId.MajorContourEvery), ref major, 1, 10);
            view.MajorContourEvery = major;
        }

        UiWidgets.EndSection();
    }

    private void DrawDebug(Vehicle vehicle)
    {
        if (!UiWidgets.BeginSection(UiText.Label(TextId.SectionDebug)))
        {
            return;
        }

        var chunks = ShowChunks;
        UiWidgets.RowLabel(UiText.Text(TextId.ShowChunks));
        if (UiWidgets.Checkbox("##chunks"u8, ref chunks))
        {
            ShowChunks = chunks;
        }

        var colliders = ShowColliders;
        UiWidgets.RowLabel(UiText.Text(TextId.ShowColliders));
        if (UiWidgets.Checkbox("##colliders"u8, ref colliders))
        {
            ShowColliders = colliders;
        }

        var terrainColliders = ShowTerrainColliders;
        UiWidgets.RowLabel(UiText.Text(TextId.ShowTerrainColliders));
        if (UiWidgets.Checkbox("##terrainColliders"u8, ref terrainColliders))
        {
            ShowTerrainColliders = terrainColliders;
        }

        var anchors = ShowAnchors;
        UiWidgets.RowLabel(UiText.Text(TextId.ShowAnchors));
        if (UiWidgets.Checkbox("##anchors"u8, ref anchors))
        {
            ShowAnchors = anchors;
        }

        var centerOfMass = ShowCenterOfMass;
        UiWidgets.RowLabel(UiText.Text(TextId.ShowCenterOfMass));
        if (UiWidgets.Checkbox("##centerOfMass"u8, ref centerOfMass))
        {
            ShowCenterOfMass = centerOfMass;
        }

        if (!vehicle.Definition.HasEngine)
        {
            UiWidgets.EndSection();
            return; // A bicycle: neither fuel, damage nor goods.
        }

        var fuel = vehicle.Fuel;
        if ((UiWidgets.Slider(UiText.Label(TextId.VehicleFuel), ref fuel, 0f, vehicle.Definition.Fuel.Capacity, "F1") & SliderResult.Changed) != 0)
        {
            vehicle.SetFuel(fuel);
        }

        var damage = vehicle.Damage;
        if (vehicle.Definition.TakesDamage && (UiWidgets.Slider(UiText.Label(TextId.VehicleDamage), ref damage, 0f, vehicle.Definition.Durability, "F0") & SliderResult.Changed) != 0)
        {
            vehicle.SetDamage(damage);
        }

        var cargo = vehicle.Cargo.Level * 100f;
        if (vehicle.Definition.HasCargo && (UiWidgets.Slider(UiText.Label(TextId.VehicleCargo), ref cargo, 0f, 100f, "F0") & SliderResult.Changed) != 0)
        {
            vehicle.Cargo.FillTo(cargo / 100f);
        }

        UiWidgets.EndSection();
    }

    private void DrawMap(Span<byte> buf, TerrainMap map)
    {
        if (!UiWidgets.BeginSection(UiText.Label(TextId.SectionMap)))
        {
            return;
        }

        var s = map.Settings;
        ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDim);
        ImGuiText.Line(buf, $"{UiText.Text(TextId.MapLayout)} {s.ChunksX}x{s.ChunksZ} {UiText.Text(TextId.Chunks)} x {s.ChunkCells} {UiText.Text(TextId.Cells)}");
        ImGuiText.Line(buf, $"{UiText.Text(TextId.MapSize)} {s.WorldSizeX:F0} x {s.WorldSizeZ:F0} m, {UiText.Text(TextId.Cell)} {s.CellSize:F1} m");
        ImGuiText.Line(buf, $"{UiText.Text(TextId.Seed)} {s.Seed}");
        ImGuiText.Line(buf, $"{UiText.Text(TextId.GeneratedIn)} {LastGenerationMs:F1} ms");
        ImGui.PopStyleColor();

        var seed = _edit.Seed;
        UiWidgets.RowLabel(UiText.Text(TextId.Seed));
        ImGui.SetNextItemWidth(-float.Epsilon);
        if (ImGui.InputScalar("##seed"u8, ImGuiDataType.U64, &seed))
        {
            _edit = _edit with { Seed = seed };
        }

        _committed |= ImGui.IsItemDeactivatedAfterEdit();

        var auto = AutoRegenerate;
        UiWidgets.RowLabel(UiText.Text(TextId.AutoRegenerate));
        if (UiWidgets.Checkbox("##auto"u8, ref auto))
        {
            AutoRegenerate = auto;
        }

        // One row of three: narrower padding so the labels fit the fixed panel width.
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, ImGui.GetStyle().FramePadding with { X = UiTheme.Scaled(3f) });
        if (UiWidgets.Segment(UiText.Label(TextId.Random), false, 0, 3))
        {
            _edit = _edit with { Seed = (ulong)Random.Shared.NextInt64() };
            _regenerate = true;
        }

        UiWidgets.Tooltip(UiText.Text(TextId.RandomSeed));

        if (UiWidgets.Segment(UiText.Label(TextId.Defaults), false, 1, 3))
        {
            _edit = TerrainSettings.For(_edit.Kind) with { Seed = _edit.Seed };
            _regenerate = true;
        }

        // Accent-filled: the main action of the row.
        if (UiWidgets.Segment(UiText.Label(TextId.Regenerate), true, 2, 3))
        {
            _regenerate = true;
        }

        ImGui.PopStyleVar();

        UiWidgets.EndSection();
    }

    private void DrawRelief()
    {
        if (!UiWidgets.BeginSection(UiText.Label(TextId.SectionRelief)))
        {
            return;
        }

        var e = _edit;
        var heightScale = e.HeightScale;
        var wavelength = e.BaseWavelength;
        var octaves = e.Octaves;
        var jitter = e.Jitter;
        Slider(UiText.Label(TextId.MountainRelief), ref heightScale, 0f, 250f);
        Slider(UiText.Label(TextId.DetailWavelength), ref wavelength, 50f, 1000f);
        _committed |= (UiWidgets.Slider(UiText.Label(TextId.DetailOctaves), ref octaves, 1, 8) & SliderResult.Committed) != 0;
        Slider(UiText.Label(TextId.GridJitter), ref jitter, 0f, 0.45f, "F2");
        _edit = e with { HeightScale = heightScale, BaseWavelength = wavelength, Octaves = octaves, Jitter = jitter };
        UiWidgets.EndSection();
    }

    private void DrawBiomes()
    {
        if (!UiWidgets.BeginSection(UiText.Label(TextId.SectionBiomes)))
        {
            return;
        }

        var b = _edit.Biomes;
        var region = b.RegionWavelength;
        var warp = b.WarpStrength;
        var blend = b.BlendWidth;
        var hillsT = b.HillsThreshold;
        var mountainsT = b.MountainsThreshold;
        var lakeT = b.LakeThreshold;
        var water = b.WaterLevel;
        var plainsH = b.PlainsHeight;
        var plainsR = b.PlainsRelief;
        var hillsH = b.HillsHeight;
        var hillsR = b.HillsRelief;
        var mountainsH = b.MountainsHeight;
        var lakeDepth = b.LakeDepth;
        var bank = b.BankWidth;
        var treeLine = b.TreeLine;
        var flatBonus = b.FlatTreeLineBonus;
        var snow = b.SnowLine;

        Slider(UiText.Label(TextId.RegionSize), ref region, 100f, 3000f, "F0");
        Slider(UiText.Label(TextId.Warp), ref warp, 0f, 300f, "F0");
        Slider(UiText.Label(TextId.BlendWidth), ref blend, 0.01f, 0.25f, "F2");
        if (UiWidgets.BeginSection(UiText.Label(TextId.SectionThresholds)))
        {
            Slider(UiText.Label(TextId.ThresholdHills), ref hillsT, 0f, 1f, "F2");
            Slider(UiText.Label(TextId.ThresholdMountains), ref mountainsT, 0f, 1f, "F2");
            Slider(UiText.Label(TextId.ThresholdLakes), ref lakeT, 0f, 1f, "F2");
            UiWidgets.EndSection();
        }

        if (UiWidgets.BeginSection(UiText.Label(TextId.SectionHeights)))
        {
            Slider(UiText.Label(TextId.WaterLevel), ref water, -20f, 40f);
            Slider(UiText.Label(TextId.PlainsHeight), ref plainsH, -10f, 40f);
            Slider(UiText.Label(TextId.PlainsRelief), ref plainsR, 0f, 20f);
            Slider(UiText.Label(TextId.HillsHeight), ref hillsH, 0f, 60f);
            Slider(UiText.Label(TextId.HillsRelief), ref hillsR, 0f, 80f);
            Slider(UiText.Label(TextId.MountainsFoot), ref mountainsH, 0f, 80f);
            Slider(UiText.Label(TextId.LakeDepth), ref lakeDepth, 0f, 40f);
            Slider(UiText.Label(TextId.BankWidth), ref bank, 0f, 10f);
            Slider(UiText.Label(TextId.TreeLine), ref treeLine, 0f, 250f);
            Slider(UiText.Label(TextId.FlatGroundBonus), ref flatBonus, 0f, 100f);
            Slider(UiText.Label(TextId.SnowLine), ref snow, 0f, 300f);
            UiWidgets.EndSection();
        }

        _edit = _edit with
        {
            Biomes = b with
            {
                RegionWavelength = region,
                WarpStrength = warp,
                BlendWidth = blend,
                HillsThreshold = hillsT,
                MountainsThreshold = mountainsT,
                LakeThreshold = lakeT,
                WaterLevel = water,
                PlainsHeight = plainsH,
                PlainsRelief = plainsR,
                HillsHeight = hillsH,
                HillsRelief = hillsR,
                MountainsHeight = mountainsH,
                LakeDepth = lakeDepth,
                BankWidth = bank,
                TreeLine = treeLine,
                FlatTreeLineBonus = flatBonus,
                SnowLine = snow,
            },
        };
        UiWidgets.EndSection();
    }

    /// <summary>Terrain slider: a released drag or a validated typed value counts as a commit.</summary>
    private void Slider(ReadOnlySpan<byte> label, ref float value, float min, float max, string format = "F1") =>
        _committed |= (UiWidgets.Slider(label, ref value, min, max, format) & SliderResult.Committed) != 0;

    /// <summary>Interface section: the language selector.</summary>
    private void DrawLighting()
    {
        if (!UiWidgets.BeginSection(UiText.Label(TextId.SectionLighting)))
        {
            return;
        }

        var azimuth = _sun.Azimuth;
        UiWidgets.Slider(UiText.Label(TextId.SunAzimuth), ref azimuth, 0f, 360f, "F0");
        _sun.Azimuth = azimuth;

        var elevation = _sun.Elevation;
        UiWidgets.Slider(UiText.Label(TextId.SunElevation), ref elevation, 5f, 90f, "F0");
        _sun.Elevation = elevation;

        var intensity = _sun.Intensity;
        UiWidgets.Slider(UiText.Label(TextId.SunIntensity), ref intensity, 0f, 1.5f, "F2");
        _sun.Intensity = intensity;

        var ambient = _sun.Ambient;
        UiWidgets.Slider(UiText.Label(TextId.AmbientLight), ref ambient, 0f, 1.5f, "F2");
        _sun.Ambient = ambient;
        UiWidgets.EndSection();
    }

    /// <summary>Zoom of the whole UI: minus, the current level (click: back to 100%), plus.</summary>
    private void DrawZoom()
    {
        UiWidgets.RowLabel(UiText.Text(TextId.UiZoom));
        var side = ImGui.GetFrameHeight();
        if (ImGui.Button("-##zoomOut"u8, new Vector2(side, 0f)))
        {
            _uiScale.Request(_uiScale.Scale - UiScale.Step);
        }

        ImGui.SameLine();
        Span<byte> label = stackalloc byte[24];
        Utf8.TryWrite(label, $"{MathF.Round(_uiScale.Scale * 100f):F0} %##zoomReset\0", out _);
        if (ImGui.Button(label, new Vector2(MathF.Max(ImGui.GetContentRegionAvail().X - side - ImGui.GetStyle().ItemSpacing.X, side), 0f)))
        {
            _uiScale.Request(1f);
        }

        UiWidgets.Tooltip(UiText.Text(TextId.UiZoomTip));
        ImGui.SameLine();
        if (ImGui.Button("+##zoomIn"u8, new Vector2(side, 0f)))
        {
            _uiScale.Request(_uiScale.Scale + UiScale.Step);
        }
    }

    private void DrawInterface()
    {
        if (!UiWidgets.BeginSection(UiText.Label(TextId.SectionInterface)))
        {
            return;
        }

        LanguagePicker.Draw();
        DrawZoom();
        UiWidgets.EndSection();
    }
}
