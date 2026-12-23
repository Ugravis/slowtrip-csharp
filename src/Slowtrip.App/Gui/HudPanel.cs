using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;

namespace Slowtrip.App.Gui;

/// <summary>
/// Left HUD column: a transparent window from a given top down to the screen's bottom at most, which
/// scrolls (mouse wheel, thin scrollbar) when its panels do not fit. Each panel is a translucent,
/// fixed-width child with a bold folding title; the fold state lasts for the session only.
/// Allocation-free.
/// </summary>
internal static class HudPanel
{
    /// <summary>Unscaled distance to the screen's edges; same as the other overlays.</summary>
    public const float Margin = 10f;

    private const float Gap = 6f;
    private const float ScrollbarWidth = 6f;
    private const float ScrollbarTime = 1f; // Seconds it stays after its last use, fading over the second half.
    private const float BackgroundAlpha = 0.72f;

    private const ImGuiWindowFlags ColumnFlags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove
        | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.AlwaysAutoResize
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;

    private const ImGuiTreeNodeFlags HeaderFlags = ImGuiTreeNodeFlags.DefaultOpen | ImGuiTreeNodeFlags.NoTreePushOnOpen
        | ImGuiTreeNodeFlags.SpanAvailWidth;

    private static bool _atBottom = true; // The column stays scrolled to its end, until the player scrolls up.
    private static float _scroll; // Last frame.
    private static float _scrollbar; // Seconds the scrollbar still shows for: out of sight unless in use.

    /// <summary>Opens the column below <paramref name="top"/> (screen pixels). Always pair with <see cref="EndColumn"/>.</summary>
    public static void BeginColumn(float top)
    {
        var y = MathF.Round(top + Margin);
        var height = MathF.Max(ImGui.GetIO().DisplaySize.Y - y - Margin, 1f);
        ImGui.SetNextWindowPos(new Vector2(Margin, y), ImGuiCond.Always);
        ImGui.SetNextWindowSizeConstraints(Vector2.Zero, new Vector2(float.MaxValue, height));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, UiTheme.Scaled(ScrollbarWidth));
        var shown = MathF.Min(2f * _scrollbar / ScrollbarTime, 1f);
        PushFaded(ImGuiCol.ScrollbarBg, shown);
        PushFaded(ImGuiCol.ScrollbarGrab, shown);
        PushFaded(ImGuiCol.ScrollbarGrabHovered, shown);
        PushFaded(ImGuiCol.ScrollbarGrabActive, shown);
        ImGui.Begin("hud-left-column"u8, ColumnFlags); // Draws its scrollbar here.
        ImGui.PopStyleColor(4);
        TrackScrollbar();
        KeepAtBottom();
    }

    private static void PushFaded(ImGuiCol color, float alpha)
    {
        var faded = ImGui.GetStyle().Colors[(int)color];
        faded.W *= alpha;
        ImGui.PushStyleColor(color, faded);
    }

    /// <summary>In use: the wheel turns over the column, or the mouse is on the bar, or drags it. Its place stays kept.</summary>
    private static void TrackScrollbar()
    {
        var io = ImGui.GetIO();
        var hovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
        var onBar = io.MousePos.X >= ImGui.GetWindowPos().X + ImGui.GetWindowWidth() - ImGui.GetStyle().ScrollbarSize;
        var dragged = _scrollbar > 0f && ImGui.IsMouseDown(ImGuiMouseButton.Left) && MathF.Abs(ImGui.GetScrollY() - _scroll) > 0f;
        var used = dragged || (hovered && (onBar || io.MouseWheel != 0f));
        _scrollbar = used ? ScrollbarTime : MathF.Max(_scrollbar - io.DeltaTime, 0f);
    }

    /// <summary>
    /// Too tall for the screen, the column shows its end by default, and as panels grow or unfold. Scrolling up releases it;
    /// back down to the end, it holds again.
    /// </summary>
    private static void KeepAtBottom()
    {
        var scroll = ImGui.GetScrollY();
        var end = ImGui.GetScrollMaxY();
        _atBottom = ImGui.IsWindowAppearing() || scroll >= end - 1f || (_atBottom && scroll >= _scroll - 1f);
        _scroll = scroll;
        if (_atBottom && scroll < end)
        {
            ImGui.SetScrollY(end);
        }
    }

    public static void EndColumn()
    {
        ImGui.End();
        ImGui.PopStyleVar(2);
    }

    /// <summary>
    /// Opens a panel in the column; true when its title is unfolded and the body should be drawn.
    /// Always pair with <see cref="End"/>.
    /// </summary>
    public static bool Begin(ReadOnlySpan<byte> id, TextId title)
    {
        var background = ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg];
        background.W = BackgroundAlpha;
        ImGui.PushStyleColor(ImGuiCol.ChildBg, background);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, UiTheme.Scaled(6f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(UiTheme.Scaled(UiTheme.HudPanelPadding)));

        // ImGui checks each window's style stack at its end: the gap to the next panel (the spacing
        // EndChild leaves after the child item) is pushed out here, the usual spacing restored inside.
        var spacing = ImGui.GetStyle().ItemSpacing;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(spacing.X, UiTheme.Scaled(Gap)));
        var width = UiTheme.Scaled(UiTheme.HudPanelWidth + (2f * UiTheme.HudPanelPadding));
        var visible = ImGui.BeginChild(id, new Vector2(width, 0f), ImGuiChildFlags.AutoResizeY | ImGuiChildFlags.AlwaysUseWindowPadding,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoNav);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, spacing);
        if (!visible)
        {
            return false;
        }

        ImGui.PushFont(UiFonts.Bold, 0f);
        var open = ImGui.TreeNodeEx(UiText.Label(title), HeaderFlags);
        ImGui.PopFont();
        return open;
    }

    /// <summary>Closes the panel and leaves the gap to the next one.</summary>
    public static void End()
    {
        ImGui.PopStyleVar(); // Usual spacing, pushed inside the child.
        ImGui.EndChild();
        ImGui.PopStyleVar(3); // Gap spacing, padding, rounding.
        ImGui.PopStyleColor();
    }
}
