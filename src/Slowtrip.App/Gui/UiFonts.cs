using Hexa.NET.ImGui;

namespace Slowtrip.App.Gui;

/// <summary>
/// UI fonts, embedded in the assembly: JetBrains Mono NL (OFL license: jetbrains-mono-OFL.txt) with the
/// Lucide icons merged into the regular face. Glyphs are rasterized on demand, at any UI scale.
/// </summary>
public static unsafe class UiFonts
{
    /// <summary>Base size in pixels, at 100% zoom.</summary>
    public const float Size = 14f;

    /// <summary>Default font: labels, values, body text.</summary>
    public static ImFontPtr Regular { get; private set; }

    /// <summary>Section and panel titles.</summary>
    public static ImFontPtr Bold { get; private set; }

    /// <summary>Loads every UI font. Call once, at startup; the first font loaded is ImGui's default.</summary>
    public static void Load(ImFontAtlasPtr atlas)
    {
        Regular = AddEmbedded(atlas, "Fonts/JetBrainsMonoNL-Regular.ttf", Size, null);
        LucideIcons.MergeInto(atlas, Size);
        Bold = AddEmbedded(atlas, "Fonts/JetBrainsMonoNL-SemiBold.ttf", Size, null);
    }

    /// <summary>Adds an embedded TTF; the atlas keeps and frees its data.</summary>
    internal static ImFontPtr AddEmbedded(ImFontAtlasPtr atlas, string resource, float size, ImFontConfig* config)
    {
        using var stream = typeof(UiFonts).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Embedded font {resource} not found.");

        var length = (int)stream.Length;
        var data = (byte*)ImGui.MemAlloc((nuint)length);
        stream.ReadExactly(new Span<byte>(data, length));
        return config == null
            ? atlas.AddFontFromMemoryTTF(data, length, size)
            : atlas.AddFontFromMemoryTTF(data, length, size, config);
    }
}
