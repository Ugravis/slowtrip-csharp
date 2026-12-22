namespace Slowtrip.App.Gui;

/// <summary>Author and repository links, then the version, centred at the bottom of a menu panel. Allocation-free.</summary>
internal static class Credits
{
    public static void Draw()
    {
        MenuWidgets.Gap(16f);
        MenuWidgets.LinkPair("Ulysse Pennetier"u8, "https://ulysse.host"u8, "GitHub"u8, "https://github.com/Ugravis/slowtrip-csharp"u8);
        MenuWidgets.Centered(AppInfo.Version, UiTheme.TextDimU32);
    }
}
