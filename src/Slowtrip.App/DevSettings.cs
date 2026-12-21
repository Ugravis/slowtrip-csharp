namespace Slowtrip.App;

/// <summary>Code switches for development. Read in Debug builds only: Release builds ignore them.</summary>
internal static class DevSettings
{
    /// <summary>True: Debug builds start in game, without the start menu (same as --play).</summary>
    public const bool SkipStartMenu = true;
}
