using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Sim.Courses;

namespace Slowtrip.App.Gui;

/// <summary>
/// Station bar, top centre, while driving on a map with stations: a menu of the stations (showing
/// the one the vehicle is in, found from its position) and, inside a station, a Restart button.
/// Allocation-free.
/// </summary>
public static unsafe class StationHud
{
    private const ImGuiWindowFlags PanelFlags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;

    private const float TopMargin = 10f; // Same as the other overlays.
    private const float Space = 7f;
    private const float MenuWidth = 230f;

    /// <param name="current">Index of the station the vehicle is in, or -1.</param>
    /// <param name="restart">True when Restart was clicked this frame.</param>
    /// <param name="bottom">Bottom of the bar, screen pixels.</param>
    /// <returns>Index of the station picked in the menu this frame, or -1.</returns>
    public static int Draw(ReadOnlySpan<Station> stations, int current, out bool restart, out float bottom)
    {
        restart = false;
        var picked = -1;
        var display = ImGui.GetIO().DisplaySize;
        ImGui.SetNextWindowPos(new Vector2(display.X * 0.5f, TopMargin), ImGuiCond.Always, new Vector2(0.5f, 0f));
        ImGui.SetNextWindowBgAlpha(0.72f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(UiTheme.Scaled(Space)));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, UiTheme.Scaled(6f));
        if (ImGui.Begin("station-hud"u8, PanelFlags))
        {
            ImGui.SetNextItemWidth(UiTheme.Scaled(MenuWidth));
            var preview = current >= 0 ? UiText.Text(UiNames.Station(stations[current].Id)) : UiText.Text(TextId.StationsPlaceholder);
            if (ImGui.BeginCombo("##stations"u8, preview, ImGuiComboFlags.HeightLarge))
            {
                for (var i = 0; i < stations.Length; i++)
                {
                    if (ImGui.Selectable(UiText.Label(UiNames.Station(stations[i].Id)), i == current))
                    {
                        picked = i;
                    }

                    if (i == current)
                    {
                        ImGui.SetItemDefaultFocus();
                    }
                }

                ImGui.EndCombo();
            }

            if (current >= 0)
            {
                ImGui.SameLine(0f, UiTheme.Scaled(Space));
                restart = RestartButton();
            }
        }

        bottom = ImGui.GetWindowPos().Y + ImGui.GetWindowSize().Y;
        ImGui.End();
        ImGui.PopStyleVar(2);
        return picked;
    }

    /// <summary>"↺ Restart###StationRestart": icon and text, the ID stable across languages.</summary>
    private static bool RestartButton()
    {
        Span<byte> text = stackalloc byte[128];
        var icon = LucideIcons.RotateCcw;
        var label = UiText.Label(TextId.StationRestart);
        if (icon.Length + 1 + label.Length + 1 > text.Length)
        {
            return ImGui.Button(label);
        }

        icon.CopyTo(text);
        text[icon.Length] = (byte)' ';
        label.CopyTo(text[(icon.Length + 1)..]);
        var length = icon.Length + 1 + label.Length;
        text[length] = 0; // ImGui reads up to the null terminator.
        return ImGui.Button(text[..length]);
    }
}
