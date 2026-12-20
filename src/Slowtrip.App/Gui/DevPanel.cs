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
        | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoCollapse;

    private TerrainSettings _edit;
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
        ImGui.SetNextWindowPos(new Vector2(display.X - 10f, top), ImGuiCond.Always, new Vector2(1f, 0f));
        // Auto-sized up to the bottom of the screen; taller contents scroll.
        ImGui.SetNextWindowSizeConstraints(Vector2.Zero, new Vector2(float.MaxValue, MathF.Max(display.Y - top - 10f, 100f)));
        ImGui.SetNextWindowBgAlpha(0.8f);
        if (ImGui.Begin("Dev panel (F2)"u8, PanelFlags))
        {
            Width = ImGui.GetWindowSize().X;
            Span<byte> buf = stackalloc byte[160];
            _committed = false;

            DrawView(ref view);
            DrawMap(buf, map);
            DrawRelief();
            DrawBiomes();

            if (ImGui.CollapsingHeader("Camera"u8, ImGuiTreeNodeFlags.DefaultOpen))
            {
                ImGui.SliderFloat("Speed (m/s)"u8, ref cameraSpeed, 1f, 500f, "%.0f"u8, ImGuiSliderFlags.Logarithmic);
                var biome = map.BiomeAt(cameraPosition.X, cameraPosition.Z);
                ImGuiText.Line(buf, $"Ground {map.SampleHeight(cameraPosition.X, cameraPosition.Z):F1} m   biome ");
                ImGui.SameLine(0f, 0f);
                ImGui.TextUnformatted(BiomeName(biome));
            }

            if (_committed && AutoRegenerate)
            {
                _regenerate = true;
            }
        }

        ImGui.End();
    }

    private static void DrawView(ref TerrainView view)
    {
        if (!ImGui.CollapsingHeader("View"u8, ImGuiTreeNodeFlags.DefaultOpen))
        {
            return;
        }

        if (ImGui.BeginCombo("Mode (F4)"u8, TerrainView.Name(view.Mode)))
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
        if (ImGui.Checkbox("Contour lines (F5)"u8, ref contours))
        {
            view.Contours = contours;
        }

        if (contours)
        {
            var interval = view.ContourInterval;
            if (ImGui.SliderFloat("Interval (m)"u8, ref interval, 1f, 50f, "%.0f"u8))
            {
                view.ContourInterval = Math.Clamp(interval, 1f, 50f);
            }

            var major = view.MajorContourEvery;
            if (ImGui.SliderInt("Major every"u8, ref major, 1, 10))
            {
                view.MajorContourEvery = Math.Clamp(major, 1, 10);
            }
        }
    }

    private void DrawMap(Span<byte> buf, TerrainMap map)
    {
        if (!ImGui.CollapsingHeader("Map"u8, ImGuiTreeNodeFlags.DefaultOpen))
        {
            return;
        }

        var s = map.Settings;
        ImGuiText.Line(buf, $"Layout {s.ChunksX}x{s.ChunksZ} chunks x {s.ChunkCells} cells, {s.CellSize:F1} m ({s.WorldSizeX:F0} x {s.WorldSizeZ:F0} m)");
        ImGuiText.Line(buf, $"Current seed {s.Seed}   last generation {LastGenerationMs:F1} ms");

        var seed = _edit.Seed;
        if (ImGui.InputScalar("Seed"u8, ImGuiDataType.U64, &seed))
        {
            _edit = _edit with { Seed = seed };
        }

        _committed |= ImGui.IsItemDeactivatedAfterEdit();

        if (ImGui.Button("Random seed"u8))
        {
            _edit = _edit with { Seed = (ulong)Random.Shared.NextInt64() };
            _regenerate = true;
        }

        ImGui.SameLine();
        if (ImGui.Button("Regenerate"u8))
        {
            _regenerate = true;
        }

        ImGui.SameLine();
        if (ImGui.Button("Defaults"u8))
        {
            _edit = TerrainSettings.For(_edit.Kind) with { Seed = _edit.Seed };
            _regenerate = true;
        }

        ImGui.SameLine();
        var auto = AutoRegenerate;
        if (ImGui.Checkbox("Auto"u8, ref auto))
        {
            AutoRegenerate = auto;
        }
    }

    private void DrawRelief()
    {
        if (!ImGui.CollapsingHeader("Relief"u8, ImGuiTreeNodeFlags.DefaultOpen))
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
        if (ImGui.SliderInt("Detail octaves"u8, ref octaves, 1, 8))
        {
            octaves = Math.Clamp(octaves, 1, 8);
        }

        _committed |= ImGui.IsItemDeactivatedAfterEdit();
        Slider("Grid jitter"u8, ref jitter, 0f, 0.45f);
        _edit = e with { HeightScale = heightScale, BaseWavelength = wavelength, Octaves = octaves, Jitter = jitter };
    }

    private void DrawBiomes()
    {
        if (!ImGui.CollapsingHeader("Biomes"u8, ImGuiTreeNodeFlags.DefaultOpen))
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

        Slider("Region size (m)"u8, ref region, 100f, 3000f);
        Slider("Warp (m)"u8, ref warp, 0f, 300f);
        Slider("Blend width"u8, ref blend, 0.01f, 0.25f);
        ImGui.SeparatorText("Thresholds"u8);
        Slider("Hills"u8, ref hillsT, 0f, 1f);
        Slider("Mountains"u8, ref mountainsT, 0f, 1f);
        Slider("Lakes"u8, ref lakeT, 0f, 1f);
        ImGui.SeparatorText("Heights (m)"u8);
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
    }

    private void Slider(ReadOnlySpan<byte> label, ref float value, float min, float max)
    {
        // Ctrl+click types a value: keep it in range so generation never sees invalid settings.
        if (ImGui.SliderFloat(label, ref value, min, max))
        {
            value = Math.Clamp(value, min, max);
        }

        _committed |= ImGui.IsItemDeactivatedAfterEdit();
    }

    private static ReadOnlySpan<byte> BiomeName(Biome biome) => biome switch
    {
        Biome.Plains => "plains"u8,
        Biome.Hills => "hills"u8,
        Biome.Mountains => "mountains"u8,
        _ => "lake"u8,
    };
}
