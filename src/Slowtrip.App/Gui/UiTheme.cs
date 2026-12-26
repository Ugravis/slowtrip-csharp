using System.Numerics;
using Hexa.NET.ImGui;

namespace Slowtrip.App.Gui;

/// <summary>
/// Single source of the UI look: palette, rounding, spacing and layout metrics. Applied once to the
/// ImGui style at startup; <see cref="UiScale"/> scales it from there. Layout metrics are unscaled:
/// read them through <see cref="Scaled"/>.
/// </summary>
public static class UiTheme
{
    // Palette, as 0xRRGGBB.
    private const uint PanelRgb = 0x1E2027;
    private const uint FrameRgb = 0x2E323C;
    private const uint FrameHoveredRgb = 0x3A3F4B;
    private const uint AccentRgb = 0x3B82F6;
    private const uint AccentHoveredRgb = 0x5B97F8;
    private const uint AccentActiveRgb = 0x2F6FDB;
    private const uint TextRgb = 0xE6E8EC;
    private const uint TextDimRgb = 0xA0A4AE;
    private const uint LineRgb = 0x343843;
    private const uint GuideRgb = 0x555C6C;
    private const uint ButtonRgb = 0x3D4250;
    private const uint ButtonHoveredRgb = 0x4B5162;
    private const uint BorderRgb = 0x4A505E;

    public static readonly Vector4 Frame = Rgb(FrameRgb);
    public static readonly Vector4 FrameHovered = Rgb(FrameHoveredRgb);
    public static readonly Vector4 Accent = Rgb(AccentRgb);
    public static readonly Vector4 AccentHovered = Rgb(AccentHoveredRgb);
    public static readonly Vector4 AccentActive = Rgb(AccentActiveRgb);
    public static readonly Vector4 TextDim = Rgb(TextDimRgb);
    public static readonly Vector4 Warning = Rgb(0xF59E0B);
    public static readonly Vector4 Danger = Rgb(0xDC2626);
    public static readonly Vector4 DangerHovered = Rgb(0xEF4444);
    public static readonly Vector4 DangerActive = Rgb(0xB91C1C);

    // Draw-list colors (ImGui packs them as 0xAABBGGRR).
    public static readonly uint AccentU32 = U32(AccentRgb);
    public static readonly uint AccentHoveredU32 = U32(AccentHoveredRgb);
    public static readonly uint TrackU32 = U32(FrameHoveredRgb);
    public static readonly uint TextU32 = U32(TextRgb);
    public static readonly uint TextDimU32 = U32(TextDimRgb);
    public static readonly uint GuideU32 = U32(GuideRgb);
    public static readonly uint FrameU32 = U32(FrameRgb);
    public static readonly uint BorderU32 = U32(BorderRgb);

    /// <summary>Fixed width of the docked right-hand panels.</summary>
    public const float PanelWidth = 310f;

    /// <summary>X where row values start, from the window's left edge: values line up at every nesting depth.</summary>
    public const float ValueColumnX = 120f;

    /// <summary>Width of a slider's value box.</summary>
    public const float ValueBoxWidth = 52f;

    /// <summary>Content width of the panels stacked on the left (perf overlay, vehicle telemetry), unscaled.</summary>
    public const float HudPanelWidth = 220f;

    /// <summary>Horizontal padding of those panels, unscaled.</summary>
    public const float HudPanelPadding = 8f;

    /// <summary>Pins the next window's width to a left-column panel's (it still sizes its height to its contents).</summary>
    public static void HudPanelWidthNext()
    {
        var width = Scaled(HudPanelWidth + (2f * HudPanelPadding));
        ImGui.SetNextWindowSizeConstraints(new System.Numerics.Vector2(width, 0f), new System.Numerics.Vector2(width, float.MaxValue));
    }

    /// <summary>Current UI zoom, as set by <see cref="UiScale"/>.</summary>
    public static float Scale => ImGui.GetStyle().FontScaleMain;

    public static float Scaled(float size) => size * Scale;

    /// <summary>Sets rounding, spacing and colors. Call once, before <see cref="UiScale"/> snapshots the style.</summary>
    public static void Apply(ImGuiStylePtr style)
    {
        style.WindowRounding = 8f;
        style.ChildRounding = 4f;
        style.PopupRounding = 4f;
        style.FrameRounding = 3f;
        style.GrabRounding = 2f;
        style.ScrollbarRounding = 3f;
        style.TabRounding = 3f;
        style.WindowBorderSize = 0f;
        style.ChildBorderSize = 0f;
        style.PopupBorderSize = 0f;
        style.FrameBorderSize = 0f;
        style.WindowPadding = new Vector2(12f, 10f);
        style.FramePadding = new Vector2(8f, 4f);
        style.ItemSpacing = new Vector2(6f, 4f);
        style.ItemInnerSpacing = new Vector2(5f, 4f);
        style.IndentSpacing = 14f;
        style.ScrollbarSize = 10f;
        style.GrabMinSize = 10f;
        style.SeparatorTextBorderSize = 1f;
        style.SeparatorTextPadding = new Vector2(20f, 8f); // Y: air above and below section titles.

        var c = style.Colors;
        var panel = Rgb(PanelRgb);
        var line = Rgb(LineRgb);
        var clear = Vector4.Zero;
        c[(int)ImGuiCol.Text] = Rgb(TextRgb);
        c[(int)ImGuiCol.TextDisabled] = TextDim;
        c[(int)ImGuiCol.WindowBg] = panel;
        c[(int)ImGuiCol.ChildBg] = clear;
        c[(int)ImGuiCol.PopupBg] = panel;
        c[(int)ImGuiCol.Border] = line;
        c[(int)ImGuiCol.BorderShadow] = clear;
        c[(int)ImGuiCol.FrameBg] = Frame;
        c[(int)ImGuiCol.FrameBgHovered] = FrameHovered;
        c[(int)ImGuiCol.FrameBgActive] = FrameHovered;
        c[(int)ImGuiCol.TitleBg] = panel;
        c[(int)ImGuiCol.TitleBgActive] = panel;
        c[(int)ImGuiCol.TitleBgCollapsed] = panel;
        c[(int)ImGuiCol.ScrollbarBg] = clear;
        c[(int)ImGuiCol.ScrollbarGrab] = Frame;
        c[(int)ImGuiCol.ScrollbarGrabHovered] = FrameHovered;
        c[(int)ImGuiCol.ScrollbarGrabActive] = FrameHovered;
        c[(int)ImGuiCol.CheckMark] = Accent;
        c[(int)ImGuiCol.SliderGrab] = Accent;
        c[(int)ImGuiCol.SliderGrabActive] = AccentHovered;
        // Buttons a step lighter than fields, so secondary actions read on the panel.
        c[(int)ImGuiCol.Button] = Rgb(ButtonRgb);
        c[(int)ImGuiCol.ButtonHovered] = Rgb(ButtonHoveredRgb);
        c[(int)ImGuiCol.ButtonActive] = AccentActive;
        // Section headers carry no background: only hover feedback.
        c[(int)ImGuiCol.Header] = clear;
        c[(int)ImGuiCol.HeaderHovered] = new Vector4(1f, 1f, 1f, 0.05f);
        c[(int)ImGuiCol.HeaderActive] = new Vector4(1f, 1f, 1f, 0.08f);
        c[(int)ImGuiCol.Separator] = line;
        c[(int)ImGuiCol.SeparatorHovered] = line;
        c[(int)ImGuiCol.SeparatorActive] = line;
        c[(int)ImGuiCol.PlotLines] = Accent;
        c[(int)ImGuiCol.PlotLinesHovered] = AccentHovered;
        c[(int)ImGuiCol.PlotHistogram] = Accent;
        c[(int)ImGuiCol.TextSelectedBg] = Accent with { W = 0.35f };
    }

    private static Vector4 Rgb(uint rgb) =>
        new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

    private static uint U32(uint rgb) =>
        0xFF000000u | ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | ((rgb >> 16) & 0xFF);
}
