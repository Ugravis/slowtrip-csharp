using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace Slowtrip.Localization;

/// <summary>Factory of <see cref="StringTable{TKey}"/>.</summary>
public static class StringTable
{
    /// <summary>
    /// Parses a flat JSON object of key/string pairs. Unknown keys and non-string values throw: a typo
    /// surfaces at load time. Missing keys come from <paramref name="fallback"/>, or are the key name.
    /// </summary>
    /// <param name="code">Language code, e.g. "en": names the table in errors.</param>
    public static StringTable<TKey> Parse<TKey>(string code, ReadOnlySpan<byte> json, StringTable<TKey>? fallback = null)
        where TKey : unmanaged, Enum => StringTable<TKey>.Parse(code, json, fallback);
}

/// <summary>
/// Every string of one language, indexed by <typeparamref name="TKey"/>. Strings are stored as null-terminated
/// UTF-8, ready for native UI libraries; lookups are an array index, allocation-free.
/// </summary>
/// <typeparam name="TKey">Enum of string keys: <see cref="int"/>-backed, values contiguous from 0.</typeparam>
public sealed class StringTable<TKey> where TKey : unmanaged, Enum
{
    private static readonly string[] KeyNames = ValidateKeys();

    private readonly byte[][] _texts;
    private readonly byte[][] _labels;

    private StringTable(string code, byte[][] texts, byte[][] labels, string[] missingKeys)
    {
        Code = code;
        _texts = texts;
        _labels = labels;
        MissingKeys = missingKeys;
    }

    /// <summary>Language code given at load time, e.g. "en".</summary>
    public string Code { get; }

    /// <summary>Keys absent from the source, served by the fallback table (or by the key name without one).</summary>
    public IReadOnlyList<string> MissingKeys { get; }

    /// <summary>Display text. The span excludes the null terminator that follows it in memory.</summary>
    public ReadOnlySpan<byte> Text(TKey key)
    {
        var bytes = _texts[Index(key)];
        return bytes.AsSpan(0, bytes.Length - 1);
    }

    /// <summary>
    /// Widget label "text###Key": shows the text, while the ID (what follows "###") stays the same in every
    /// language, so widget state survives a language switch. Null-terminated like <see cref="Text"/>.
    /// </summary>
    public ReadOnlySpan<byte> Label(TKey key)
    {
        var bytes = _labels[Index(key)];
        return bytes.AsSpan(0, bytes.Length - 1);
    }

    /// <inheritdoc cref="StringTable.Parse{TKey}"/>
    internal static StringTable<TKey> Parse(string code, ReadOnlySpan<byte> json, StringTable<TKey>? fallback = null)
    {
        var texts = new byte[KeyNames.Length][];
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            throw new FormatException($"String table '{code}': expected a JSON object.");
        }

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var name = reader.GetString()!;
            if (!Enum.TryParse<TKey>(name, ignoreCase: false, out var key) || !Enum.IsDefined(key))
            {
                throw new FormatException($"String table '{code}': unknown key '{name}'.");
            }

            if (!reader.Read() || reader.TokenType != JsonTokenType.String)
            {
                throw new FormatException($"String table '{code}': value of '{name}' must be a string.");
            }

            texts[Index(key)] = NullTerminated(reader.GetString()!);
        }

        var missing = new List<string>();
        var labels = new byte[KeyNames.Length][];
        for (var i = 0; i < texts.Length; i++)
        {
            if (texts[i] == null)
            {
                missing.Add(KeyNames[i]);
                texts[i] = fallback?._texts[i] ?? NullTerminated(KeyNames[i]);
            }

            labels[i] = NullTerminated($"{Encoding.UTF8.GetString(texts[i], 0, texts[i].Length - 1)}###{KeyNames[i]}");
        }

        return new StringTable<TKey>(code, texts, labels, [.. missing]);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Index(TKey key) => Unsafe.As<TKey, int>(ref key);

    private static byte[] NullTerminated(string text)
    {
        var bytes = new byte[Encoding.UTF8.GetByteCount(text) + 1];
        Encoding.UTF8.GetBytes(text, bytes);
        return bytes;
    }

    private static string[] ValidateKeys()
    {
        if (Enum.GetUnderlyingType(typeof(TKey)) != typeof(int))
        {
            throw new InvalidOperationException($"{typeof(TKey).Name} must be an int-backed enum.");
        }

        var values = Enum.GetValues<TKey>();
        var names = new string[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            var value = values[i];
            if (Index(value) != i)
            {
                throw new InvalidOperationException($"{typeof(TKey).Name} values must be contiguous from 0.");
            }

            names[i] = value.ToString();
        }

        return names;
    }
}
