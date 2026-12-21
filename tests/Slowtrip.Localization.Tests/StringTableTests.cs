using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Slowtrip.App.Localization;
using Slowtrip.Localization;
using Xunit;

namespace Slowtrip.Localization.Tests;

public class StringTableTests
{
    private enum Key
    {
        Hello,
        Bye,
    }

    private static ReadOnlySpan<byte> Json(string text) => Encoding.UTF8.GetBytes(text);

    private static string Str(ReadOnlySpan<byte> utf8) => Encoding.UTF8.GetString(utf8);

    [Fact]
    public void TextAndLabelAreNullTerminated()
    {
        var table = StringTable.Parse<Key>("fr", Json("""{ "Hello": "Bonjour", "Bye": "Au revoir" }"""));

        var text = table.Text(Key.Hello);
        Assert.Equal("Bonjour", Str(text));
        Assert.Equal(0, Unsafe.Add(ref MemoryMarshal.GetReference(text), text.Length));
        Assert.Equal("Bonjour###Hello", Str(table.Label(Key.Hello)));
    }

    [Fact]
    public void MissingKeyFallsBackThenToKeyName()
    {
        var en = StringTable.Parse<Key>("en", Json("""{ "Hello": "Hello" }"""));
        var fr = StringTable.Parse("fr", Json("{}"), en);

        Assert.Equal(["Bye"], en.MissingKeys);
        Assert.Equal("Bye", Str(en.Text(Key.Bye)));
        Assert.Equal("Hello", Str(fr.Text(Key.Hello)));
        Assert.Equal(["Hello", "Bye"], fr.MissingKeys);
    }

    [Fact]
    public void UnknownKeyThrows() =>
        Assert.Throws<FormatException>(() => StringTable.Parse<Key>("en", Json("""{ "Helo": "typo" }""")));

    [Fact]
    public void LocalizerSwitchesLanguageAndKeepsLabelIds()
    {
        var en = StringTable.Parse<Key>("en", Json("""{ "Hello": "Hello", "Bye": "Bye" }"""));
        var fr = StringTable.Parse("fr", Json("""{ "Hello": "Bonjour", "Bye": "Salut" }"""), en);
        var localizer = new Localizer<Key>(en, fr);

        Assert.Equal("Hello", Str(localizer.Text(Key.Hello)));
        localizer.SetLanguage(1);
        Assert.Equal(1, localizer.CurrentIndex);
        Assert.EndsWith("###Hello", Str(localizer.Label(Key.Hello)), StringComparison.Ordinal);
        Assert.Equal("Bonjour", Str(localizer.Text(Key.Hello)));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("fr")]
    public void GameTablesDefineEveryTextId(string code)
    {
        var json = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Locales", $"{code}.json"));

        var table = StringTable.Parse<TextId>(code, json);

        Assert.Empty(table.MissingKeys);
    }
}
