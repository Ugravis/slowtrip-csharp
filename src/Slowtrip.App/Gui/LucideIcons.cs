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

    /// <summary>Play triangle: start or resume a game.</summary>
    public static ReadOnlySpan<byte> Play => "\uE13C"u8;

    /// <summary>Cog: settings.</summary>
    public static ReadOnlySpan<byte> Settings => "\uE154"u8;

    /// <summary>Keyboard: controls.</summary>
    public static ReadOnlySpan<byte> Keyboard => "\uE284"u8;

    /// <summary>Bar chart (bar-chart-3): statistics.</summary>
    public static ReadOnlySpan<byte> BarChart => "\uE2A3"u8;

    /// <summary>Counter-clockwise arrow: restart.</summary>
    public static ReadOnlySpan<byte> RotateCcw => "\uE148"u8;

    /// <summary>Arrow out of a door (log-out): quit to the start menu.</summary>
    public static ReadOnlySpan<byte> LogOut => "\uE10E"u8;

    /// <summary>Power symbol: quit the game.</summary>
    public static ReadOnlySpan<byte> Power => "\uE140"u8;

    /// <summary>Left arrow: back.</summary>
    public static ReadOnlySpan<byte> ArrowLeft => "\uE048"u8;

    /// <summary>Cross: cancel.</summary>
    public static ReadOnlySpan<byte> X => "\uE1B2"u8;

    /// <summary>Code brackets (code-xml, "code-2" in this release): dev commands.</summary>
    public static ReadOnlySpan<byte> CodeXml => "\uE206"u8;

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
