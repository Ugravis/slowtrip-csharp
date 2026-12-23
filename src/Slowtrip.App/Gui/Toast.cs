using System.Numerics;
using Hexa.NET.ImGui;

namespace Slowtrip.App.Gui;

/// <summary>
/// Short-lived message, centred at the top of the screen: an icon and a line of text on a dark panel, whose bottom edge
/// shrinks as its time runs out, or shows a progress. Only draws: the caller keeps the time. Drawn behind the panels. Allocation-free.
/// </summary>
public static class Toast
{
    private const float Padding = 8f;
    private const float IconGap = 8f;
    private const float EdgeHeight = 3f;
    internal const float FadeTime = 0.25f; // s, the end of it.
    private const uint PanelU32 = 0xE01E1A17u; // InteractionPrompt's, less see-through.

    /// <param name="icon">One of <see cref="LucideIcons"/>.</param>
    /// <param name="color">Of the icon and the text, ABGR, opaque.</param>
    /// <param name="edge">Of the bottom edge, ABGR, opaque.</param>
    /// <param name="top">Top of the panel, screen pixels.</param>
    /// <param name="left">Seconds left...</param>
    /// <param name="total">...out of these.</param>
    /// <returns>Bottom of the panel.</returns>
    public static float Draw(ReadOnlySpan<byte> icon, ReadOnlySpan<byte> text, uint color, uint edge, float top, float left, float total) =>
        Draw(icon, text, color, edge, top, left / total, 1f, left / FadeTime);

    /// <summary>The same, with the bottom edge as a progress.</summary>
    /// <param name="fill">Share of the bottom edge shown, from the left.</param>
    /// <param name="light">Strength of the bottom edge's colour, 0..1.</param>
    /// <param name="alpha">Of the whole toast.</param>
    /// <returns>Bottom of the panel.</returns>
    public static float Draw(ReadOnlySpan<byte> icon, ReadOnlySpan<byte> text, uint color, uint edge, float top, float fill, float light, float alpha)
    {
        alpha = Math.Clamp(alpha, 0f, 1f);
        var padding = UiTheme.Scaled(Padding);
        var gap = UiTheme.Scaled(IconGap);
        var iconSize = InteractionPrompt.TextSize(icon); // Icons are in the regular face only.
        ImGui.PushFont(UiFonts.Bold, 0f);
        var textSize = InteractionPrompt.TextSize(text);
        ImGui.PopFont();

        var size = new Vector2(iconSize.X + gap + textSize.X + (3f * padding), MathF.Max(iconSize.Y, textSize.Y) + (2f * padding));
        var min = InteractionPrompt.Round(new Vector2((ImGui.GetIO().DisplaySize.X - size.X) * 0.5f, top));
        var max = InteractionPrompt.Round(min + size);
        var rounding = UiTheme.Scaled(InteractionPrompt.Rounding);
        var draw = ImGui.GetBackgroundDrawList();
        draw.AddRectFilled(min, max, Fade(PanelU32, alpha), rounding);

        // The panel again, cut to its bottom edge: follows the rounded corners.
        var shown = (max.X - min.X) * Math.Clamp(fill, 0f, 1f);
        draw.PushClipRect(new Vector2(min.X, max.Y - MathF.Round(UiTheme.Scaled(EdgeHeight))), new Vector2(min.X + shown, max.Y), true);
        draw.AddRectFilled(min, max, Fade(edge, alpha * light), rounding);
        draw.PopClipRect();

        var x = min.X + (1.5f * padding);
        InteractionPrompt.AddText(draw, Middle(x, iconSize.Y), Fade(color, alpha), icon);
        ImGui.PushFont(UiFonts.Bold, 0f);
        InteractionPrompt.AddText(draw, Middle(x + iconSize.X + gap, textSize.Y), Fade(color, alpha), text);
        ImGui.PopFont();
        return max.Y;

        Vector2 Middle(float left, float height) => InteractionPrompt.Round(new Vector2(left, (min.Y + max.Y - height) * 0.5f));
    }

    private static uint Fade(uint color, float alpha) => (color & 0x00FFFFFFu) | ((uint)MathF.Round((color >> 24) * alpha) << 24);
}
