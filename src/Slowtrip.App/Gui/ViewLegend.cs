using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Render.Terrain;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.App.Gui;

/// <summary>
/// Legend of the active terrain view, docked bottom-left. Hidden in <see cref="TerrainViewMode.Normal"/>.
/// Colors come from <see cref="TerrainPalette"/>, like the shader's. Allocation-free.
/// </summary>
public static unsafe class ViewLegend
{
    private const ImGuiWindowFlags Flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoInputs;

    public static void Draw(in TerrainView view)
    {
        if (view.Mode == TerrainViewMode.Normal)
        {
            return;
        }

        var display = ImGui.GetIO().DisplaySize;
        ImGui.SetNextWindowPos(new Vector2(10f, display.Y - 10f), ImGuiCond.Always, new Vector2(0f, 1f));
        ImGui.SetNextWindowBgAlpha(0.75f);
        if (ImGui.Begin("legend"u8, Flags))
        {
            Span<byte> buf = stackalloc byte[96];
            ImGui.TextUnformatted(UiText.Text(UiNames.ViewMode(view.Mode)));
            ImGui.Separator();
            switch (view.Mode)
            {
                case TerrainViewMode.Biomes:
                    var biomes = TerrainPalette.BiomeColors;
                    for (var i = 0; i < biomes.Length; i++)
                    {
                        Swatch(biomes[i]);
                        ImGui.TextUnformatted(UiText.Text(UiNames.Biome((Biome)i)));
                    }

                    break;
                case TerrainViewMode.Altitude:
                    AltitudeBar(buf, view);
                    break;
                case TerrainViewMode.Slope:
                    SlopeBar(buf);
                    break;
            }

            if (view.Contours)
            {
                ImGui.Separator();
                ImGuiText.Line(buf, $"{UiText.Text(TextId.ContoursEvery)} {view.ContourInterval:F0} m, {UiText.Text(TextId.ThickEvery)} {view.ContourInterval * view.MajorContourEvery:F0} m");
            }
        }

        ImGui.End();
    }

    /// <summary>Color square on the current line; the caller's text follows on the same line.</summary>
    private static void Swatch(Vector3 color)
    {
        var size = ImGui.GetTextLineHeight();
        var p = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddRectFilled(p, p + new Vector2(size * 1.6f, size), ImGui.ColorConvertFloat4ToU32(new Vector4(color, 1f)));
        ImGui.Dummy(new Vector2(size * 1.6f, size));
        ImGui.SameLine();
    }

    /// <summary>Slope ramp, stops spaced by angle, labelled with their degrees.</summary>
    private static void SlopeBar(Span<byte> buf)
    {
        var colors = TerrainPalette.SlopeColors;
        var stops = TerrainPalette.SlopeStops;
        var height = ImGui.GetTextLineHeight();
        var width = height * 14f;
        var max = stops[^1];
        var p = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();
        for (var i = 0; i < stops.Length - 1; i++)
        {
            var left = ImGui.ColorConvertFloat4ToU32(new Vector4(colors[i], 1f));
            var right = ImGui.ColorConvertFloat4ToU32(new Vector4(colors[i + 1], 1f));
            var a = p + new Vector2(width * stops[i] / max, 0f);
            var b = p + new Vector2(width * stops[i + 1] / max, height);
            drawList.AddRectFilledMultiColor(a, b, left, right, right, left);
        }

        ImGui.Dummy(new Vector2(width, height));
        var origin = ImGui.GetCursorPosX();
        for (var i = 0; i < stops.Length; i++)
        {
            if (i > 0)
            {
                ImGui.SameLine(origin + (width * stops[i] / max) - (height * 0.6f));
            }

            if (i == stops.Length - 1)
            {
                ImGuiText.Line(buf, $"{stops[i]:F0}°+");
            }
            else
            {
                ImGuiText.Line(buf, $"{stops[i]:F0}°");
            }
        }
    }

    /// <summary>Horizontal ramp with its min, middle and max altitudes underneath.</summary>
    private static void AltitudeBar(Span<byte> buf, in TerrainView view)
    {
        var ramp = TerrainPalette.AltitudeRamp;
        var height = ImGui.GetTextLineHeight();
        var width = height * 14f;
        var segment = width / (ramp.Length - 1);
        var p = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();
        for (var i = 0; i < ramp.Length - 1; i++)
        {
            var left = ImGui.ColorConvertFloat4ToU32(new Vector4(ramp[i], 1f));
            var right = ImGui.ColorConvertFloat4ToU32(new Vector4(ramp[i + 1], 1f));
            var a = p + new Vector2(segment * i, 0f);
            drawList.AddRectFilledMultiColor(a, a + new Vector2(segment, height), left, right, right, left);
        }

        ImGui.Dummy(new Vector2(width, height));
        var mid = (view.AltitudeMin + view.AltitudeMax) * 0.5f;
        ImGuiText.Line(buf, $"{view.AltitudeMin:F0} m");
        ImGui.SameLine(width * 0.5f - (height * 0.8f));
        ImGuiText.Line(buf, $"{mid:F0} m");
        ImGui.SameLine(width - (height * 1.6f));
        ImGuiText.Line(buf, $"{view.AltitudeMax:F0} m");
    }
}
