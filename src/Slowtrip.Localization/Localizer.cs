namespace Slowtrip.Localization;

/// <summary>
/// Set of languages with one current language. Switching is a reference swap: no reload, no allocation.
/// Table 0 is the reference language, the fallback of the others.
/// </summary>
public sealed class Localizer<TKey> where TKey : unmanaged, Enum
{
    private readonly StringTable<TKey>[] _tables;

    public Localizer(params StringTable<TKey>[] tables)
    {
        if (tables.Length == 0)
        {
            throw new ArgumentException("At least one string table is required.", nameof(tables));
        }

        _tables = tables;
        Current = tables[0];
    }

    public int LanguageCount => _tables.Length;

    /// <summary>Index of the current language, in constructor order.</summary>
    public int CurrentIndex { get; private set; }

    public StringTable<TKey> Current { get; private set; }

    public StringTable<TKey> Table(int index) => _tables[index];

    public void SetLanguage(int index)
    {
        Current = _tables[index];
        CurrentIndex = index;
    }

    /// <inheritdoc cref="StringTable{TKey}.Text"/>
    public ReadOnlySpan<byte> Text(TKey key) => Current.Text(key);

    /// <inheritdoc cref="StringTable{TKey}.Label"/>
    public ReadOnlySpan<byte> Label(TKey key) => Current.Label(key);
}
