using System.Numerics;
using Hexa.NET.ImGui;
using static SDL.SDL3;

namespace Slowtrip.App.Gui;

/// <summary>Building blocks of the full-screen menus: centered panel, titles, large buttons. Allocation-free.</summary>
public static unsafe class MenuWidgets
{
    private const ImGuiWindowFlags PanelFlags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove
        | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.AlwaysAutoResize
        | ImGuiWindowFlags.NoScrollbar;

    /// <summary>Menu panel width, at 100% zoom.</summary>
    public const float PanelWidth = 320f;

    private const float ButtonHeight = 34f;
    private const float PanelPadding = 22f;
    private const uint WhiteU32 = 0xFFFFFFFF;
    private const float IconInset = 12f; // From the button's left edge to its icon.

    /// <summary>Darkens the whole screen behind every window, e.g. over a frozen scene.</summary>
    public static void Dim(float alpha)
    {
        var display = ImGui.GetIO().DisplaySize;
        ImGui.GetBackgroundDrawList().AddRectFilled(Vector2.Zero, display, ImGui.GetColorU32(new Vector4(0f, 0f, 0f, alpha)));
    }

    /// <summary>Panel centered on the screen. Always pair with <see cref="End"/>.</summary>
    /// <param name="id">Window ID: one per panel.</param>
    /// <param name="focus">True to bring the panel in front of the others, e.g. a confirmation.</param>
    public static bool Begin(ReadOnlySpan<byte> id, float width = PanelWidth, bool focus = false)
    {
        var display = ImGui.GetIO().DisplaySize;
        ImGui.SetNextWindowPos(display * 0.5f, ImGuiCond.Always, new Vector2(0.5f, 0.5f));
        ImGui.SetNextWindowSize(new Vector2(UiTheme.Scaled(width), 0f));
        ImGui.SetNextWindowBgAlpha(0.94f);
        if (focus)
        {
            ImGui.SetNextWindowFocus();
        }

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(UiTheme.Scaled(PanelPadding)));
        var open = ImGui.Begin(id, PanelFlags);
        ImGui.PopStyleVar();
        return open;
    }

    public static void End() => ImGui.End();

    /// <summary>Bold text centered in the panel, at <paramref name="size"/> times the UI font size.</summary>
    public static void Title(ReadOnlySpan<byte> text, float size)
    {
        ImGui.PushFont(UiFonts.Bold, UiFonts.Size * size);
        Centered(text, UiTheme.TextU32);
        ImGui.PopFont();
    }

    /// <summary>One line centered in the panel.</summary>
    public static void Centered(ReadOnlySpan<byte> text, uint color)
    {
        fixed (byte* p = text)
        {
            var width = ImGui.CalcTextSize(p, p + text.Length).X;
            ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), (ImGui.GetWindowWidth() - width) * 0.5f));
            ImGui.PushStyleColor(ImGuiCol.Text, color);
            ImGui.TextUnformatted(p, p + text.Length);
            ImGui.PopStyleColor();
        }
    }

    /// <summary>Two links centred on one line, a middle dot between. URLs are null-terminated UTF-8 ("..."u8 literals).</summary>
    public static void LinkPair(ReadOnlySpan<byte> first, ReadOnlySpan<byte> firstUrl, ReadOnlySpan<byte> second, ReadOnlySpan<byte> secondUrl)
    {
        var gap = UiTheme.Scaled(8f);
        var dot = "·"u8;
        var width = TextWidth(first) + TextWidth(dot) + TextWidth(second) + (2f * gap);
        ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), (ImGui.GetWindowWidth() - width) * 0.5f));
        Link(first, firstUrl);
        ImGui.SameLine(0f, gap);
        ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDimU32);
        ImGui.TextUnformatted(dot);
        ImGui.PopStyleColor();
        ImGui.SameLine(0f, gap);
        Link(second, secondUrl);
    }

    private static float TextWidth(ReadOnlySpan<byte> text)
    {
        fixed (byte* p = text)
        {
            return ImGui.CalcTextSize(p, p + text.Length).X;
        }
    }

    /// <summary>Dimmed text, white when hovered, always underlined; a click opens <paramref name="url"/> in the browser.</summary>
    private static void Link(ReadOnlySpan<byte> text, ReadOnlySpan<byte> url)
    {
        var size = new Vector2(TextWidth(text), ImGui.GetTextLineHeight());
        var clicked = ImGui.InvisibleButton(url, size);
        var hovered = ImGui.IsItemHovered();
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var color = ImGui.GetColorU32(hovered ? WhiteU32 : UiTheme.TextDimU32);
        var list = ImGui.GetWindowDrawList();
        fixed (byte* p = text)
        {
            list.AddText(min, color, p, p + text.Length);
        }

        list.AddLine(new Vector2(min.X, max.Y), max, color, 1f);
        if (hovered)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }

        if (clicked)
        {
            fixed (byte* p = url)
            {
                SDL_OpenURL(p);
            }
        }
    }

    /// <summary>Text wrapped to the panel width.</summary>
    public static void Paragraph(ReadOnlySpan<byte> text)
    {
        ImGui.PushTextWrapPos(0f);
        fixed (byte* p = text)
        {
            ImGui.TextUnformatted(p, p + text.Length);
        }

        ImGui.PopTextWrapPos();
    }

    /// <summary>Full-width button, its icon on the left; the label stays centered.</summary>
    public static bool Button(ReadOnlySpan<byte> icon, ReadOnlySpan<byte> label, MenuButtonStyle style = MenuButtonStyle.Normal) =>
        Button(icon, label, ImGui.GetContentRegionAvail().X, style);

    /// <summary>Two buttons sharing the row: returns 1 or 2 when one is pressed, else 0.</summary>
    public static int ButtonPair(ReadOnlySpan<byte> firstIcon, ReadOnlySpan<byte> first, ReadOnlySpan<byte> secondIcon,
        ReadOnlySpan<byte> second, MenuButtonStyle secondStyle)
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var width = (ImGui.GetContentRegionAvail().X - spacing) * 0.5f;
        var pressed = Button(firstIcon, first, width, MenuButtonStyle.Normal) ? 1 : 0;
        ImGui.SameLine();
        return Button(secondIcon, second, width, secondStyle) ? 2 : pressed;
    }

    /// <summary>Horizontal rule across the panel, e.g. between value rows.</summary>
    public static void Separator() => ImGui.Separator();

    /// <summary>Vertical gap, at 100% zoom.</summary>
    public static void Gap(float height) => ImGui.Dummy(new Vector2(0f, UiTheme.Scaled(height)));

    /// <summary>Label on the left, value right-aligned, on one row.</summary>
    public static void ValueRow(ReadOnlySpan<byte> label, ReadOnlySpan<byte> value, uint valueColor = 0u)
    {
        fixed (byte* l = label)
        fixed (byte* v = value)
        {
            var right = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X;
            ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDimU32);
            ImGui.TextUnformatted(l, l + label.Length);
            ImGui.PopStyleColor();
            var width = ImGui.CalcTextSize(v, v + value.Length).X;
            ImGui.SameLine(right - width);
            ImGui.PushStyleColor(ImGuiCol.Text, valueColor != 0u ? valueColor : UiTheme.TextU32);
            ImGui.TextUnformatted(v, v + value.Length);
            ImGui.PopStyleColor();
        }
    }

    private static bool Button(ReadOnlySpan<byte> icon, ReadOnlySpan<byte> label, float width, MenuButtonStyle style)
    {
        var colored = style != MenuButtonStyle.Normal;
        if (colored)
        {
            var danger = style == MenuButtonStyle.Danger;
            ImGui.PushStyleColor(ImGuiCol.Button, danger ? UiTheme.Danger : UiTheme.Accent);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, danger ? UiTheme.DangerHovered : UiTheme.AccentHovered);
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, danger ? UiTheme.DangerActive : UiTheme.AccentActive);
        }

        var height = UiTheme.Scaled(ButtonHeight);
        var clicked = ImGui.Button(label, new Vector2(width, height));
        if (colored)
        {
            ImGui.PopStyleColor(3);
        }

        // Icon drawn over the button's left edge: the label keeps its centered position.
        var min = ImGui.GetItemRectMin();
        fixed (byte* p = icon)
        {
            var size = ImGui.CalcTextSize(p, p + icon.Length);
            var pos = new Vector2(min.X + UiTheme.Scaled(IconInset), min.Y + ((height - size.Y) * 0.5f));
            ImGui.GetWindowDrawList().AddText(new Vector2(MathF.Round(pos.X), MathF.Round(pos.Y)), UiTheme.TextU32, p, p + icon.Length);
        }

        return clicked;
    }
}

public enum MenuButtonStyle
{
    Normal,

    /// <summary>Accent fill: the main action of the panel.</summary>
    Primary,

    /// <summary>Red fill: a destructive action, e.g. a confirmation that loses progress.</summary>
    Danger,
}
