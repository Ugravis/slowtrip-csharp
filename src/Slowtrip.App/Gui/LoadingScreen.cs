using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;

namespace Slowtrip.App.Gui;

/// <summary>Covers the whole window while a map loads: the start menu's backdrop and the name of the map. Allocation-free.</summary>
public static class LoadingScreen
{
    private static readonly uint BackgroundU32 = ImGui.ColorConvertFloat4ToU32(new Vector4(0.055f, 0.06f, 0.07f, 1f));

    /// <param name="map">Localized name of the map.</param>
    public static void Draw(ReadOnlySpan<byte> map)
    {
        // Opaque: the scene is already drawn under it, to be ready when it goes.
        ImGui.GetBackgroundDrawList().AddRectFilled(Vector2.Zero, ImGui.GetIO().DisplaySize, BackgroundU32);
        StartBackdrop.Draw();
        if (MenuWidgets.Begin("###loading"u8))
        {
            MenuWidgets.Title(map, 1.6f);
            MenuWidgets.Gap(8f);
            MenuWidgets.Centered(UiText.Text(TextId.Loading), UiTheme.TextDimU32);
        }

        MenuWidgets.End();
    }
}
