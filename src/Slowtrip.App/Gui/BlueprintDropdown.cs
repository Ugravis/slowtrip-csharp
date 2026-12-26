using System.Numerics;
using Hexa.NET.ImGui;

namespace Slowtrip.App.Gui;

/// <summary>A small panel under the button that opens it. A window, not a popup: a click beside it closes it and still reaches what is under. Allocation-free.</summary>
internal static class BlueprintDropdown
{
    private const float Edge = 8f; // Kept free at the sides of the window, unscaled.

    /// <param name="at">Middle of its top; it stays in the window.</param>
    /// <param name="width">Unscaled.</param>
    /// <param name="appearing">It was not there the frame before.</param>
    public static void Begin(ReadOnlySpan<byte> id, Vector2 at, float width, bool appearing)
    {
        width = UiTheme.Scaled(width);
        var edge = UiTheme.Scaled(Edge);
        at.X = MathF.Max(MathF.Min(MathF.Round(at.X - (width * 0.5f)), ImGui.GetIO().DisplaySize.X - width - edge), edge);
        ImGui.SetNextWindowPos(at);
        ImGui.SetNextWindowSize(new Vector2(width, 0f));
        if (appearing)
        {
            ImGui.SetNextWindowFocus(); // Over the other panels.
        }

        ImGui.PushStyleColor(ImGuiCol.WindowBg, BlueprintColors.Panel with { W = 0.97f });
        ImGui.PushStyleColor(ImGuiCol.Border, BlueprintColors.Line with { W = 0.45f }); // Told apart from what is under it.
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(UiTheme.Scaled(12f)));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 1f);
        ImGui.Begin(id, BlueprintList.PanelFlags | ImGuiWindowFlags.AlwaysAutoResize);
    }

    /// <summary>True when a click beside it asks to close it.</summary>
    /// <param name="onButton">The mouse is on a button that opens and closes it itself.</param>
    public static bool End(bool onButton)
    {
        var min = ImGui.GetWindowPos();
        var beside = ImGui.IsMouseClicked(ImGuiMouseButton.Left) && !onButton && !ImGui.IsMouseHoveringRect(min, min + ImGui.GetWindowSize(), false);
        ImGui.End();
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor(2);
        return beside;
    }
}
