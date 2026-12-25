using System.Numerics;
using Hexa.NET.ImGui;

namespace Slowtrip.App.Gui;

/// <summary>
/// Floating action prompt, "[E] Drive": a key cap and the action's name on a translucent dark panel
/// with rounded corners (like the parking signs), centred on a screen point. Drawn behind the panels. Allocation-free.
/// </summary>
public static unsafe class InteractionPrompt
{
    private const float Padding = 6f;
    private const float Gap = 8f;
    private const float OtherGap = 4f; // Between two actions.
    private const float KeyDepth = 2f; // Darker bottom edge: reads as a key, not a badge.
    internal const float Rounding = 6f;

    internal static readonly uint PanelU32 = Rgba(0x17, 0x1A, 0x1E, 0x99); // Parking signs' panel colour, at 60 %.
    private static readonly uint KeyFaceU32 = Rgba(0xF2, 0xF3, 0xF5, 0xFF);
    private static readonly uint KeyEdgeU32 = Rgba(0x9A, 0x9F, 0xA8, 0xFF);
    private static readonly uint KeyTextU32 = Rgba(0x17, 0x1A, 0x1E, 0xFF);
    private static readonly uint NoticeU32 = Rgba(0xF5, 0x9E, 0x0B, 0xFF); // UiTheme.Warning.
    internal static readonly uint LabelU32 = Rgba(0xFF, 0xFF, 0xFF, 0xF2);

    /// <param name="center">Screen point, in ImGui display units.</param>
    /// <param name="key">Key name, e.g. "E".</param>
    /// <param name="label">Action name.</param>
    /// <param name="size">1 for the main action.</param>
    /// <returns>Its height, in the same units.</returns>
    public static float Draw(Vector2 center, ReadOnlySpan<byte> key, ReadOnlySpan<byte> label, float size = 1f)
    {
        var scale = UiTheme.Scale * size;
        var padding = Padding * scale;
        var draw = ImGui.GetBackgroundDrawList();

        ImGui.PushFont(UiFonts.Bold, size == 1f ? 0f : UiFonts.Size * size);
        var keySize = TextSize(key);
        var labelSize = TextSize(label);
        var cap = MathF.Max(keySize.X + (padding * 1.4f), keySize.Y + (padding * 0.6f)); // Square at least.
        var height = cap + (padding * 2f);
        var width = padding + cap + (Gap * scale) + labelSize.X + (padding * 2f);
        var exact = center - (new Vector2(width, height) * 0.5f);
        var min = new Vector2(MathF.Floor(exact.X), MathF.Floor(exact.Y));
        var first = draw.VtxBuffer.Size;
        draw.AddRectFilled(min, min + new Vector2(width, height), PanelU32, Rounding * scale);

        var capMin = min + new Vector2(padding);
        var rounding = cap * 0.2f;
        draw.AddRectFilled(capMin, capMin + new Vector2(cap), KeyEdgeU32, rounding);
        draw.AddRectFilled(capMin, capMin + new Vector2(cap, cap - (KeyDepth * scale)), KeyFaceU32, rounding);
        AddText(draw, Round(capMin + (new Vector2(cap, cap - (KeyDepth * scale)) - keySize) * 0.5f), KeyTextU32, key);
        AddText(draw, Round(new Vector2(capMin.X + cap + (Gap * scale), min.Y + ((height - labelSize.Y) * 0.5f))), LabelU32, label);
        ImGui.PopFont();

        ShiftFrom(draw, first, exact - min);
        return height;
    }

    /// <summary>The main action, and under it, smaller, the key to pick the next one instead of it.</summary>
    /// <param name="center">Of the main one.</param>
    public static void Draw(Vector2 center, ReadOnlySpan<byte> key, ReadOnlySpan<byte> label, ReadOnlySpan<byte> otherKey, ReadOnlySpan<byte> otherLabel)
    {
        const float OtherSize = 0.8f;
        var height = Draw(center, key, label);
        Draw(center + new Vector2(0f, (height * (1f + OtherSize) * 0.5f) + (OtherGap * UiTheme.Scale)), otherKey, otherLabel, OtherSize);
    }

    /// <summary>The same panel with no key: something to know, nothing to press.</summary>
    public static void DrawNotice(Vector2 center, ReadOnlySpan<byte> title, ReadOnlySpan<byte> detail)
    {
        var padding = Padding * UiTheme.Scale;
        var draw = ImGui.GetBackgroundDrawList();
        ImGui.PushFont(UiFonts.Bold, 0f);
        var titleSize = TextSize(title);
        var detailSize = TextSize(detail);
        var size = new Vector2(MathF.Max(titleSize.X, detailSize.X), titleSize.Y + detailSize.Y) + new Vector2(padding * 4f, padding * 2f);
        var exact = center - (size * 0.5f);
        var min = new Vector2(MathF.Floor(exact.X), MathF.Floor(exact.Y));
        var first = draw.VtxBuffer.Size;
        draw.AddRectFilled(min, min + size, PanelU32, Rounding * UiTheme.Scale);
        AddText(draw, Round(new Vector2(min.X + ((size.X - titleSize.X) * 0.5f), min.Y + padding)), NoticeU32, title);
        AddText(draw, Round(new Vector2(min.X + ((size.X - detailSize.X) * 0.5f), min.Y + padding + titleSize.Y)), LabelU32, detail);
        ImGui.PopFont();
        ShiftFrom(draw, first, exact - min);
    }

    /// <summary>
    /// Laid out on whole pixels, then moved as one by what is left: it follows its point smoothly. ImGui would
    /// round the text alone, and rounding it all makes the prompt step along as the view moves.
    /// </summary>
    private static void ShiftFrom(ImDrawListPtr draw, int first, Vector2 rest)
    {
        for (var i = first; i < draw.VtxBuffer.Size; i++)
        {
            draw.VtxBuffer.Data[i].Pos += rest;
        }
    }

    internal static Vector2 TextSize(ReadOnlySpan<byte> text)
    {
        fixed (byte* p = text)
        {
            return ImGui.CalcTextSize(p, p + text.Length);
        }
    }

    internal static void AddText(ImDrawListPtr draw, Vector2 position, uint color, ReadOnlySpan<byte> text)
    {
        fixed (byte* p = text)
        {
            draw.AddText(position, color, p, p + text.Length);
        }
    }

    /// <summary>Halves always up: rounded to even, text on a half pixel would step back and forth as the panel moves.</summary>
    internal static Vector2 Round(Vector2 v) => new(MathF.Floor(v.X + 0.5f), MathF.Floor(v.Y + 0.5f));

    private static uint Rgba(uint r, uint g, uint b, uint a) => (a << 24) | (b << 16) | (g << 8) | r;
}
