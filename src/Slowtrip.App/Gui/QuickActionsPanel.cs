using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.App.Input;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.App.Gui;

/// <summary>
/// Quick actions docked to the top-right corner, above the dev panel: one labelled row per action
/// group. Allocation-free.
/// </summary>
public static class QuickActionsPanel
{
    private const ImGuiWindowFlags PanelFlags = ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings
        | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoCollapse
        | ImGuiWindowFlags.NoTitleBar;

    private const float Margin = 10f;

    /// <param name="mode">Edited in place.</param>
    /// <param name="map">Edited in place.</param>
    /// <param name="fitMap">True when "Fit map" was pressed (Map mode only).</param>
    /// <param name="width">Panel width, to match the panel below; 0 to fit the contents.</param>
    /// <returns>Y of the panel's bottom edge, in display coordinates: where the next panel may start.</returns>
    public static float Draw(ref CameraMode mode, ref MapKind map, out bool fitMap, float width)
    {
        fitMap = false;
        var display = ImGui.GetIO().DisplaySize;
        ImGui.SetNextWindowPos(new Vector2(display.X - Margin, Margin), ImGuiCond.Always, new Vector2(1f, 0f));
        if (width > 0f)
        {
            ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0f), new Vector2(width, float.MaxValue));
        }

        ImGui.SetNextWindowBgAlpha(0.8f);
        var bottom = Margin;
        if (ImGui.Begin("Quick actions"u8, PanelFlags))
        {
            // One row per action group: values line up on the theme's value column.
            UiWidgets.RowLabel(UiText.Text(TextId.QuickMap));
            DrawMap(ref map);
            UiWidgets.RowLabel(UiText.Text(TextId.QuickCamera));
            DrawCameraMode(ref mode, ref fitMap);
            bottom = ImGui.GetWindowPos().Y + ImGui.GetWindowSize().Y;
        }

        ImGui.End();
        return bottom;
    }

    private static void DrawCameraMode(ref CameraMode mode, ref bool fitMap)
    {
        if (UiWidgets.Segment(UiText.Label(TextId.CameraFly), mode == CameraMode.Fly, 0, 3))
        {
            mode = CameraMode.Fly;
        }

        if (UiWidgets.Segment(UiText.Label(TextId.CameraMap), mode == CameraMode.Map, 1, 3))
        {
            mode = CameraMode.Map;
        }

        // Always laid out, so the row does not reflow; usable in Map mode only.
        ImGui.BeginDisabled(mode != CameraMode.Map);
        ImGui.PushID("fit-map"u8);
        fitMap = UiWidgets.Segment(LucideIcons.Locate, false, 2, 3) && mode == CameraMode.Map;
        ImGui.PopID();
        ImGui.EndDisabled();
        UiWidgets.Tooltip(UiText.Text(TextId.FitMap), ImGuiHoveredFlags.AllowWhenDisabled);
    }

    private static void DrawMap(ref MapKind map)
    {
        if (UiWidgets.Segment(UiText.Label(TextId.MapWorld), map == MapKind.World, 0, 2))
        {
            map = MapKind.World;
        }

        if (UiWidgets.Segment(UiText.Label(TextId.MapLab), map == MapKind.Lab, 1, 2))
        {
            map = MapKind.Lab;
        }
    }
}
