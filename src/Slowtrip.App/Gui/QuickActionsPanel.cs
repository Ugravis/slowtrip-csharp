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
    private const float FitMapDisabledAlpha = 0.22f;

    private const ImGuiWindowFlags PanelFlags = ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings
        | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoCollapse
        | ImGuiWindowFlags.NoTitleBar;

    private const float Margin = 10f;

    /// <param name="mode">Edited in place.</param>
    /// <param name="map">Edited in place.</param>
    /// <param name="fitMap">True when "Fit map" was pressed (Map mode only).</param>
    /// <param name="blueprints">True when the blueprints are asked for.</param>
    /// <param name="width">Panel width, to match the panel below; 0 to fit the contents.</param>
    /// <returns>Y of the panel's bottom edge, in display coordinates: where the next panel may start.</returns>
    public static float Draw(ref CameraMode mode, ref MapKind map, out bool fitMap, out bool blueprints, float width)
    {
        fitMap = blueprints = false;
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
            UiWidgets.RowLabel(UiText.Text(TextId.BlueprintTitle));
            blueprints = UiWidgets.Segment(UiText.Label(TextId.BlueprintOpen), false, 0, 1);
            bottom = ImGui.GetWindowPos().Y + ImGui.GetWindowSize().Y;
        }

        ImGui.End();
        return bottom;
    }

    private static void DrawCameraMode(ref CameraMode mode, ref bool fitMap)
    {
        // Icons only: four segments share the row.
        if (CameraSegment(LucideIcons.Joystick, "player-camera"u8, mode == CameraMode.Player, 0, TextId.CameraPlayer))
        {
            mode = CameraMode.Player;
        }

        if (CameraSegment(LucideIcons.Feather, "fly-camera"u8, mode == CameraMode.Fly, 1, TextId.CameraFly))
        {
            mode = CameraMode.Fly;
        }

        if (CameraSegment(LucideIcons.VectorPolygon, "map-camera"u8, mode == CameraMode.Map, 2, TextId.CameraMap))
        {
            mode = CameraMode.Map;
        }

        // Always laid out, so the row does not reflow; usable in Map mode only.
        // Faded well below the default disabled look, so it reads as unavailable at a glance.
        ImGui.PushStyleVar(ImGuiStyleVar.DisabledAlpha, FitMapDisabledAlpha);
        ImGui.BeginDisabled(mode != CameraMode.Map);
        ImGui.PushID("fit-map"u8);
        fitMap = UiWidgets.Segment(LucideIcons.Locate, false, 3, 4) && mode == CameraMode.Map;
        ImGui.PopID();
        ImGui.EndDisabled();
        ImGui.PopStyleVar();
        UiWidgets.Tooltip(UiText.Text(TextId.FitMap), ImGuiHoveredFlags.AllowWhenDisabled);
    }

    /// <summary>One icon segment of the camera row, with its name as tooltip.</summary>
    private static bool CameraSegment(ReadOnlySpan<byte> icon, ReadOnlySpan<byte> id, bool selected, int index, TextId tooltip)
    {
        ImGui.PushID(id);
        var pressed = UiWidgets.Segment(icon, selected, index, 4);
        ImGui.PopID();
        UiWidgets.Tooltip(UiText.Text(tooltip));
        return pressed;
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
