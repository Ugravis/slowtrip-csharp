using Slowtrip.App.Localization;

namespace Slowtrip.App.Gui;

/// <summary>Language selector: one segment per language, each named in its own language.</summary>
public static class LanguagePicker
{
    public static void Draw()
    {
        UiWidgets.RowLabel(UiText.Text(TextId.Language));
        if (UiWidgets.Segment("EN###lang-en"u8, UiText.Language == Language.English, 0, 2))
        {
            UiText.SetLanguage(Language.English);
        }

        UiWidgets.Tooltip(UiText.NativeName(Language.English));
        if (UiWidgets.Segment("FR###lang-fr"u8, UiText.Language == Language.French, 1, 2))
        {
            UiText.SetLanguage(Language.French);
        }

        UiWidgets.Tooltip(UiText.NativeName(Language.French));
    }
}
