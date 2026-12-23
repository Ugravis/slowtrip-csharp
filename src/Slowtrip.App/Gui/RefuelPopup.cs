using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>
/// Middle of the screen while a vehicle is being filled up: a message, the fuel gauge and the litres, on the
/// panel of the <see cref="InteractionPrompt"/>. Drawn behind the panels. Allocation-free.
/// </summary>
public static class RefuelPopup
{
    private const float Width = 260f;
    private const float Padding = 14f;
    private const float Gap = 9f;
    private const float BarHeight = 8f;
    private const float FullLevel = 0.995f; // A running engine burns a little between two steps of filling.

    public static void Draw(Vehicle vehicle)
    {
        var display = ImGui.GetIO().DisplaySize;
        var padding = UiTheme.Scaled(Padding);
        var gap = UiTheme.Scaled(Gap);
        var bar = InteractionPrompt.Round(new Vector2(UiTheme.Scaled(Width), UiTheme.Scaled(BarHeight)));
        var level = vehicle.FuelLevel;
        var message = UiText.Text(level >= FullLevel ? TextId.FuelPumpFull : TextId.FuelPumpFilling);
        Span<byte> buf = stackalloc byte[32];
        Utf8.TryWrite(buf, $"{MathF.Ceiling(vehicle.Fuel):F0} / {vehicle.Definition.Fuel.Capacity:F0} L", out var n);
        ReadOnlySpan<byte> litres = buf[..n];

        ImGui.PushFont(UiFonts.Bold, 0f);
        var messageSize = InteractionPrompt.TextSize(message);
        var litresSize = InteractionPrompt.TextSize(litres);
        var size = new Vector2(bar.X, messageSize.Y + gap + bar.Y + gap + litresSize.Y) + new Vector2(2f * padding);
        var min = InteractionPrompt.Round((display - size) * 0.5f);
        var draw = ImGui.GetBackgroundDrawList();
        draw.AddRectFilled(min, min + size, InteractionPrompt.PanelU32, UiTheme.Scaled(InteractionPrompt.Rounding));

        var y = min.Y + padding;
        InteractionPrompt.AddText(draw, Centered(messageSize.X, y), InteractionPrompt.LabelU32, message);
        y += messageSize.Y + gap;
        var barMin = InteractionPrompt.Round(new Vector2(min.X + padding, y));
        draw.AddRectFilled(barMin, barMin + bar, UiTheme.FrameU32, bar.Y * 0.5f);
        draw.AddRectFilled(barMin, barMin + new Vector2(MathF.Round(bar.X * level), bar.Y), ConditionHud.FuelU32, bar.Y * 0.5f);
        InteractionPrompt.AddText(draw, Centered(litresSize.X, y + bar.Y + gap), InteractionPrompt.LabelU32, litres);
        ImGui.PopFont();

        Vector2 Centered(float width, float top) => InteractionPrompt.Round(new Vector2((display.X - width) * 0.5f, top));
    }
}
