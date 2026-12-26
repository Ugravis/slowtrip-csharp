using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Render.Holograms;

namespace Slowtrip.App.Gui;

/// <summary>Buttons at the top right corner of the hologram: its theme, which opens a panel to pick from, and the full screen. Allocation-free.</summary>
internal static class BlueprintCorner
{
    private const float ThemesWidth = 150f; // Unscaled.

    private static readonly (TextId Name, HologramTheme Theme)[] Themes =
    [
        (TextId.BlueprintThemeHologram, HologramTheme.Hologram),
        (TextId.BlueprintThemeClean, HologramTheme.Clean),
    ];

    private static bool _open;
    private static bool _appearing;

    /// <summary>Closes the panel of the themes; false if it is not open.</summary>
    public static bool Close()
    {
        var open = _open;
        _open = false;
        return open;
    }

    /// <param name="theme">Edited in place, as <paramref name="fullScreen"/>.</param>
    /// <param name="corner">Top right.</param>
    public static void Draw(ref HologramTheme theme, ref bool fullScreen, Vector2 corner)
    {
        ImGui.SetNextWindowPos(corner, ImGuiCond.Always, new Vector2(1f, 0f));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, BlueprintColors.Panel);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(UiTheme.Scaled(4f)));
        var (under, onButton) = (Vector2.Zero, false);
        if (ImGui.Begin("###blueprint-corner"u8, BlueprintList.PanelFlags | ImGuiWindowFlags.AlwaysAutoResize))
        {
            if (ImGui.Button(LucideIcons.Palette))
            {
                _open = _appearing = !_open;
            }

            onButton = ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
            under = new Vector2((ImGui.GetItemRectMin().X + ImGui.GetItemRectMax().X) * 0.5f, ImGui.GetItemRectMax().Y + UiTheme.Scaled(8f));
            if (!_open)
            {
                UiWidgets.Tooltip(UiText.Text(TextId.BlueprintTheme));
            }

            ImGui.SameLine(0f, UiTheme.Scaled(4f));
            var full = fullScreen;
            if (ImGui.Button(full ? LucideIcons.Minimize : LucideIcons.Maximize))
            {
                fullScreen = !full;
            }

            UiWidgets.Tooltip(UiText.Text(full ? TextId.BlueprintFullScreenExit : TextId.BlueprintFullScreen));
        }

        ImGui.End();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor();
        if (!_open)
        {
            return;
        }

        BlueprintDropdown.Begin("###blueprint-themes"u8, under, ThemesWidth, _appearing);
        _appearing = false;
        foreach (var (name, value) in Themes)
        {
            if (UiWidgets.Segment(UiText.Label(name), theme == value, 0, 1))
            {
                theme = value;
            }
        }

        _open = !BlueprintDropdown.End(onButton);
    }
}
