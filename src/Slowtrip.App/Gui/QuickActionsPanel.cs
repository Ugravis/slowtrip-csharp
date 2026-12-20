using System.Numerics;
using Hexa.NET.ImGui;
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
        | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoCollapse;

    private const float Margin = 10f;

    private static readonly Vector4 ActiveColor = new(0.20f, 0.45f, 0.90f, 1f);
    private static readonly Vector4 ActiveHoveredColor = new(0.28f, 0.53f, 0.95f, 1f);
    private static readonly Vector4 InactiveColor = new(0.30f, 0.30f, 0.33f, 1f);
    private static readonly Vector4 InactiveHoveredColor = new(0.40f, 0.40f, 0.44f, 1f);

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
            // One row per action group: labels in the first column, so rows line up.
            if (ImGui.BeginTable("rows"u8, 2, ImGuiTableFlags.SizingFixedFit))
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted("Camera mode (F6)"u8);
                ImGui.TableNextColumn();
                DrawCameraMode(ref mode, ref fitMap);

                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted("Map"u8);
                ImGui.TableNextColumn();
                DrawMap(ref map);
                ImGui.EndTable();
            }

            bottom = ImGui.GetWindowPos().Y + ImGui.GetWindowSize().Y;
        }

        ImGui.End();
        return bottom;
    }

    private static void DrawCameraMode(ref CameraMode mode, ref bool fitMap)
    {
        if (ModeButton("Fly"u8, mode == CameraMode.Fly))
        {
            mode = CameraMode.Fly;
        }

        ImGui.SameLine();
        if (ModeButton("Map"u8, mode == CameraMode.Map))
        {
            mode = CameraMode.Map;
        }

        if (mode == CameraMode.Map)
        {
            ImGui.SameLine();
            ImGui.PushID("fit-map"u8);
            fitMap = ImGui.Button(LucideIcons.Locate);
            ImGui.PopID();
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip("Fit map"u8);
            }
        }
    }

    private static void DrawMap(ref MapKind map)
    {
        if (ModeButton("World"u8, map == MapKind.World))
        {
            map = MapKind.World;
        }

        ImGui.SameLine();
        if (ModeButton("Lab"u8, map == MapKind.Lab))
        {
            map = MapKind.Lab;
        }
    }

    /// <summary>Toggle-style button: blue while <paramref name="active"/>.</summary>
    private static bool ModeButton(ReadOnlySpan<byte> label, bool active)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, active ? ActiveColor : InactiveColor);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, active ? ActiveHoveredColor : InactiveHoveredColor);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, ActiveHoveredColor);
        var pressed = ImGui.Button(label);
        ImGui.PopStyleColor(3);
        return pressed;
    }
}
