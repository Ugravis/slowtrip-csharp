using Slowtrip.Localization;

namespace Slowtrip.App.Localization;

/// <summary>
/// UI strings of the current language, loaded from the embedded Assets/Locales JSON files. Lookups are
/// allocation-free; the language lasts for the session only (English at startup).
/// </summary>
public static class UiText
{
    private static readonly (Language Language, string Code)[] Files = [(Language.English, "en"), (Language.French, "fr")];

    private static Localizer<TextId>? _localizer;

    private static Localizer<TextId> Localizer => _localizer ?? throw new InvalidOperationException("UiText.Load was not called.");

    public static Language Language => (Language)Localizer.CurrentIndex;

    /// <summary>Loads every language. Call once, at startup.</summary>
    public static void Load()
    {
        var tables = new StringTable<TextId>[Files.Length];
        for (var i = 0; i < Files.Length; i++)
        {
            tables[i] = StringTable.Parse(Files[i].Code, ReadEmbedded(Files[i].Code), i == 0 ? null : tables[0]);
        }

        _localizer = new Localizer<TextId>(tables);
    }

    public static void SetLanguage(Language language) => Localizer.SetLanguage((int)language);

    /// <summary>Name of <paramref name="language"/>, in that language.</summary>
    public static ReadOnlySpan<byte> NativeName(Language language) => Localizer.Table((int)language).Text(TextId.LanguageName);

    /// <inheritdoc cref="StringTable{TKey}.Text"/>
    public static ReadOnlySpan<byte> Text(TextId id) => Localizer.Text(id);

    /// <inheritdoc cref="StringTable{TKey}.Label"/>
    public static ReadOnlySpan<byte> Label(TextId id) => Localizer.Label(id);

    private static byte[] ReadEmbedded(string code)
    {
        var resource = $"Locales/{code}.json";
        using var stream = typeof(UiText).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Embedded string table {resource} not found.");
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        return data;
    }
}
