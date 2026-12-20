using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.Render.Terrain;
using Slowtrip.Sim.Terrain;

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

    public DevPanel(in TerrainSettings current) => _edit = current;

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

    /// <param name="view">Terrain view settings, edited in place.</param>
    /// <param name="cameraSpeed">Camera base speed, edited in place.</param>
    /// <param name="top">Y of the panel's top edge, in display coordinates.</param>
    public void Draw(TerrainMap map, Vector3 cameraPosition, ref TerrainView view, ref float cameraSpeed, float top)
    {
        if (!Visible)
        {
            return;
        }

        var display = ImGui.GetIO().DisplaySize;
        var width = UiTheme.Scaled(UiTheme.PanelWidth);
        ImGui.SetNextWindowPos(new Vector2(display.X - 10f, top), ImGuiCond.Always, new Vector2(1f, 0f));
        // Fixed width; auto height up to the bottom of the screen, taller contents scroll.
        ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0f), new Vector2(width, MathF.Max(display.Y - top - 10f, 100f)));
        ImGui.SetNextWindowBgAlpha(0.8f);
        if (ImGui.Begin("Dev panel"u8, PanelFlags))
        {
            Width = ImGui.GetWindowSize().X;
            _committed = false;
            if (UiWidgets.PanelHeader("Dev panel (F2)"u8, ref _collapsed))
            {
                Span<byte> buf = stackalloc byte[160];
                DrawView(ref view);
                DrawMap(buf, map);
                DrawRelief();
                DrawBiomes();
                DrawCamera(buf, map, cameraPosition, ref cameraSpeed);
            }

            if (_committed && AutoRegenerate)
            {
                _regenerate = true;
            }
        }

        ImGui.End();
    }

    private static void DrawCamera(Span<byte> buf, TerrainMap map, Vector3 cameraPosition, ref float cameraSpeed)
    {
        if (!UiWidgets.BeginSection("Camera"u8))
        {
            return;
        }

        UiWidgets.Slider("Speed (m/s)"u8, ref cameraSpeed, 1f, 500f, "F0", logarithmic: true);
        var biome = map.BiomeAt(cameraPosition.X, cameraPosition.Z);
        ImGuiText.Line(buf, $"Ground {map.SampleHeight(cameraPosition.X, cameraPosition.Z):F1} m   biome ");
        ImGui.SameLine(0f, 0f);
        ImGui.TextUnformatted(BiomeName(biome));
        UiWidgets.EndSection();
    }

    private static void DrawView(ref TerrainView view)
    {
        if (!UiWidgets.BeginSection("View"u8))
        {
            return;
        }

        UiWidgets.RowLabel("Mode (F4)"u8);
        ImGui.SetNextItemWidth(-float.Epsilon);
        if (ImGui.BeginCombo("##mode"u8, TerrainView.Name(view.Mode)))
        {
            for (var i = 0; i < TerrainView.ModeCount; i++)
            {
                var mode = (TerrainViewMode)i;
                if (ImGui.Selectable(TerrainView.Name(mode), mode == view.Mode))
                {
                    view.Mode = mode;
                }
            }

            ImGui.EndCombo();
        }

        var contours = view.Contours;
        UiWidgets.RowLabel("Contour lines (F5)"u8);
        if (UiWidgets.Checkbox("##contours"u8, ref contours))
        {
            view.Contours = contours;
        }

        if (contours)
        {
            var interval = view.ContourInterval;
            UiWidgets.Slider("Interval (m)"u8, ref interval, 1f, 50f, "F0");
            view.ContourInterval = interval;

            var major = view.MajorContourEvery;
            UiWidgets.Slider("Major every"u8, ref major, 1, 10);
            view.MajorContourEvery = major;
        }

        UiWidgets.EndSection();
    }

    private void DrawMap(Span<byte> buf, TerrainMap map)
    {
        if (!UiWidgets.BeginSection("Map"u8))
        {
            return;
        }

        var s = map.Settings;
        ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDim);
        ImGuiText.Line(buf, $"Layout {s.ChunksX}x{s.ChunksZ} chunks x {s.ChunkCells} cells");
        ImGuiText.Line(buf, $"Size {s.WorldSizeX:F0} x {s.WorldSizeZ:F0} m, cell {s.CellSize:F1} m");
        ImGuiText.Line(buf, $"Seed {s.Seed}");
        ImGuiText.Line(buf, $"Generated in {LastGenerationMs:F1} ms");
        ImGui.PopStyleColor();

        var seed = _edit.Seed;
        UiWidgets.RowLabel("Seed"u8);
        ImGui.SetNextItemWidth(-float.Epsilon);
        if (ImGui.InputScalar("##seed"u8, ImGuiDataType.U64, &seed))
        {
            _edit = _edit with { Seed = seed };
        }

        _committed |= ImGui.IsItemDeactivatedAfterEdit();

        var auto = AutoRegenerate;
        UiWidgets.RowLabel("Auto regenerate"u8);
        if (UiWidgets.Checkbox("##auto"u8, ref auto))
        {
            AutoRegenerate = auto;
        }

        // One row of three: narrower padding so the labels fit the fixed panel width.
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, ImGui.GetStyle().FramePadding with { X = UiTheme.Scaled(3f) });
        if (UiWidgets.Segment("Random"u8, false, 0, 3))
        {
            _edit = _edit with { Seed = (ulong)Random.Shared.NextInt64() };
            _regenerate = true;
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip("Random seed"u8);
        }

        if (UiWidgets.Segment("Defaults"u8, false, 1, 3))
        {
            _edit = TerrainSettings.For(_edit.Kind) with { Seed = _edit.Seed };
            _regenerate = true;
        }

        // Accent-filled: the main action of the row.
        if (UiWidgets.Segment("Regenerate"u8, true, 2, 3))
        {
            _regenerate = true;
        }

        ImGui.PopStyleVar();

        UiWidgets.EndSection();
    }

    private void DrawRelief()
    {
        if (!UiWidgets.BeginSection("Relief"u8))
        {
            return;
        }

        var e = _edit;
        var heightScale = e.HeightScale;
        var wavelength = e.BaseWavelength;
        var octaves = e.Octaves;
        var jitter = e.Jitter;
        Slider("Mountain relief (m)"u8, ref heightScale, 0f, 250f);
        Slider("Detail wavelength (m)"u8, ref wavelength, 50f, 1000f);
        _committed |= (UiWidgets.Slider("Detail octaves"u8, ref octaves, 1, 8) & SliderResult.Committed) != 0;
        Slider("Grid jitter"u8, ref jitter, 0f, 0.45f, "F2");
        _edit = e with { HeightScale = heightScale, BaseWavelength = wavelength, Octaves = octaves, Jitter = jitter };
        UiWidgets.EndSection();
    }

    private void DrawBiomes()
    {
        if (!UiWidgets.BeginSection("Biomes"u8))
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

        Slider("Region size (m)"u8, ref region, 100f, 3000f, "F0");
        Slider("Warp (m)"u8, ref warp, 0f, 300f, "F0");
        Slider("Blend width"u8, ref blend, 0.01f, 0.25f, "F2");
        if (UiWidgets.BeginSection("Thresholds"u8))
        {
            Slider("Hills"u8, ref hillsT, 0f, 1f, "F2");
            Slider("Mountains"u8, ref mountainsT, 0f, 1f, "F2");
            Slider("Lakes"u8, ref lakeT, 0f, 1f, "F2");
            UiWidgets.EndSection();
        }

        if (UiWidgets.BeginSection("Heights (m)"u8))
        {
            Slider("Water level"u8, ref water, -20f, 40f);
            Slider("Plains height"u8, ref plainsH, -10f, 40f);
            Slider("Plains relief"u8, ref plainsR, 0f, 20f);
            Slider("Hills height"u8, ref hillsH, 0f, 60f);
            Slider("Hills relief"u8, ref hillsR, 0f, 80f);
            Slider("Mountains foot"u8, ref mountainsH, 0f, 80f);
            Slider("Lake depth"u8, ref lakeDepth, 0f, 40f);
            Slider("Bank width"u8, ref bank, 0f, 10f);
            Slider("Tree line (steep)"u8, ref treeLine, 0f, 250f);
            Slider("Flat ground bonus"u8, ref flatBonus, 0f, 100f);
            Slider("Snow line"u8, ref snow, 0f, 300f);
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

    private static ReadOnlySpan<byte> BiomeName(Biome biome) => biome switch
    {
        Biome.Plains => "plains"u8,
        Biome.Hills => "hills"u8,
        Biome.Mountains => "mountains"u8,
        _ => "lake"u8,
    };
}
