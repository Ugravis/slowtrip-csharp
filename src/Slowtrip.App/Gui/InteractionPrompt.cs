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
    private const float KeyDepth = 2f; // Darker bottom edge: reads as a key, not a badge.
    internal const float Rounding = 6f;

    internal static readonly uint PanelU32 = Rgba(0x17, 0x1A, 0x1E, 0x99); // Parking signs' panel colour, at 60 %.
    private static readonly uint KeyFaceU32 = Rgba(0xF2, 0xF3, 0xF5, 0xFF);
    private static readonly uint KeyEdgeU32 = Rgba(0x9A, 0x9F, 0xA8, 0xFF);
    private static readonly uint KeyTextU32 = Rgba(0x17, 0x1A, 0x1E, 0xFF);
    internal static readonly uint LabelU32 = Rgba(0xFF, 0xFF, 0xFF, 0xF2);

    /// <param name="center">Screen point, in ImGui display units.</param>
    /// <param name="key">Key name, e.g. "E".</param>
    /// <param name="label">Action name.</param>
    public static void Draw(Vector2 center, ReadOnlySpan<byte> key, ReadOnlySpan<byte> label)
    {
        var scale = UiTheme.Scale;
        var padding = Padding * scale;
        var draw = ImGui.GetBackgroundDrawList();

        ImGui.PushFont(UiFonts.Bold, 0f);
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

        // Laid out on whole pixels, then moved as one by what is left: it follows its point smoothly. ImGui would
        // round the text alone, and rounding it all makes the prompt step along as the view moves.
        var rest = exact - min;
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

    internal static Vector2 Round(Vector2 v) => new(MathF.Round(v.X), MathF.Round(v.Y));

    private static uint Rgba(uint r, uint g, uint b, uint a) => (a << 24) | (b << 16) | (g << 8) | r;
}
