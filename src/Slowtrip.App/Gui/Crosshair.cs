using System.Numerics;
using Hexa.NET.ImGui;

namespace Slowtrip.App.Gui;

/// <summary>Center-screen pointer shown while the mouse is captured.</summary>
public static class Crosshair
{
    private const float Radius = 2.5f;
    private const uint Fill = 0xE6FFFFFF; // ABGR: white.

    public static void Draw()
    {
        var center = ImGui.GetIO().DisplaySize * 0.5f;
        var drawList = ImGui.GetForegroundDrawList();
        drawList.AddCircleFilled(center, Radius, Fill);
    }
}
