using System.Numerics;
using Hexa.NET.ImGui;

namespace Slowtrip.App.Gui;

/// <summary>
/// Lucide icons (https://lucide.dev), merged into the default ImGui font: an icon is a single
/// glyph, usable in any label. Codepoints come from lucide-static's font/lucide.css.
/// </summary>
public static unsafe class LucideIcons
{
    private const float IconSize = 13f; // Matches the default font.

    /// <summary>Crosshair in a circle.</summary>
    public static ReadOnlySpan<byte> Locate => "\uE1DA"u8;

    /// <summary>Merges the embedded icon font into the last added font. Call once, at startup.</summary>
    public static void MergeInto(ImFontAtlasPtr atlas)
    {
        using var stream = typeof(LucideIcons).Assembly.GetManifestResourceStream("Fonts/lucide.ttf")
            ?? throw new InvalidOperationException("Embedded font Fonts/lucide.ttf not found.");

        // The atlas keeps and frees the data: glyphs are rasterized on demand, at any UI scale.
        var size = (int)stream.Length;
        var data = (byte*)ImGui.MemAlloc((nuint)size);
        stream.ReadExactly(new Span<byte>(data, size));

        var config = ImGui.ImFontConfig();
        config.MergeMode = true;
        config.FontDataOwnedByAtlas = true;
        config.GlyphMinAdvanceX = IconSize; // Fixed width: icons line up.
        config.GlyphOffset = new Vector2(0f, 2f); // Lucide glyphs sit high on the baseline.
        atlas.AddFontFromMemoryTTF(data, size, IconSize, config);
        config.Destroy();
    }
}
