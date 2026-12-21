using System.Numerics;
using Hexa.NET.ImGui;

namespace Slowtrip.App.Gui;

/// <summary>
/// Lucide icons (https://lucide.dev), merged into the regular UI font: an icon is a single
/// glyph, usable in any label. Codepoints come from lucide-static's font/lucide.css.
/// </summary>
public static unsafe class LucideIcons
{
    /// <summary>Crosshair in a circle.</summary>
    public static ReadOnlySpan<byte> Locate => "\uE1DA"u8;

    /// <summary>Joystick: vehicle (chase) camera.</summary>
    public static ReadOnlySpan<byte> Joystick => "\uE355"u8;

    /// <summary>Feather: fly camera.</summary>
    public static ReadOnlySpan<byte> Feather => "\uE0BE"u8;

    /// <summary>Polygon with vertex handles (vector-polygon): map camera.</summary>
    public static ReadOnlySpan<byte> VectorPolygon => "\uE74C"u8;

    /// <summary>Engine block: engine on/off.</summary>
    public static ReadOnlySpan<byte> Engine => "\uE758"u8;

    /// <summary>"P" in a circle (circle-letter-p): parking brake.</summary>
    public static ReadOnlySpan<byte> CircleLetterP => "\uE3C9"u8;

    /// <summary>Merges the embedded icon font into the last added font. Call once, at startup.</summary>
    /// <param name="size">Size of the font merged into, in pixels.</param>
    public static void MergeInto(ImFontAtlasPtr atlas, float size)
    {
        var config = ImGui.ImFontConfig();
        config.MergeMode = true;
        config.FontDataOwnedByAtlas = true;
        config.GlyphMinAdvanceX = size; // Fixed width: icons line up.
        config.GlyphOffset = new Vector2(0f, 2f); // Lucide glyphs sit high on the baseline.
        UiFonts.AddEmbedded(atlas, "Fonts/lucide.ttf", size, config);
        config.Destroy();
    }
}
