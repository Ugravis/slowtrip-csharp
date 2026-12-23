using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>
/// Fuel, at the bottom of the left column: litres left out of the capacity, a gauge the colour of fuel (red on the reserve),
/// and the consumption in litres per minute (<see cref="FuelRateAverage"/>). Allocation-free.
/// </summary>
public static class FuelHud
{
    private const float ReserveLevel = 0.1f;

    internal const uint FuelU32 = 0xFF1BA2D9u; // FuelMesh.Color, ABGR.
    private const uint ReserveU32 = 0xFF2626DCu; // UiTheme.Danger, ABGR.

    private static readonly FuelRateAverage Rate = new();
    private static Vehicle? _rateVehicle; // Whose consumption it averages.

    /// <summary>Draws the panel in the left column (<see cref="HudPanel.BeginColumn"/>).</summary>
    public static void Draw(Vehicle vehicle)
    {
        if (_rateVehicle != vehicle)
        {
            _rateVehicle = vehicle;
            Rate.Reset();
        }

        Rate.Add(vehicle.FuelRate, ImGui.GetIO().DeltaTime);
        if (HudPanel.Begin("hud-fuel"u8, TextId.HudFuel))
        {
            Span<byte> buf = stackalloc byte[32];
            var level = vehicle.FuelLevel;
            var width = UiTheme.Scaled(UiTheme.HudPanelWidth);
            var left = ImGui.GetCursorPosX();

            // Never "0 L" while the engine still runs.
            var litres = MathF.Ceiling(vehicle.Fuel);
            Utf8.TryWrite(buf, $"{litres:F0} / {vehicle.Definition.Fuel.Capacity:F0} L", out var n);
            ImGui.PushFont(UiFonts.Bold, 0f);
            ImGui.TextUnformatted(buf[..n]);
            if (vehicle.FuelEmpty)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.Danger);
                Right(UiText.Text(TextId.HudFuelEmpty), left + width);
                ImGui.PopStyleColor();
            }

            ImGui.PopFont();

            var bar = new Vector2(width, MathF.Round(UiTheme.Scaled(VehicleTelemetryHud.BarHeight)));
            var min = ImGui.GetCursorScreenPos();
            var draw = ImGui.GetWindowDrawList();
            draw.AddRectFilled(min, min + bar, UiTheme.FrameU32, bar.Y * 0.5f);
            if (level > 0f)
            {
                var color = level <= ReserveLevel ? ReserveU32 : FuelU32;
                draw.AddRectFilled(min, min + new Vector2(MathF.Round(bar.X * level), bar.Y), color, bar.Y * 0.5f);
            }

            ImGui.Dummy(bar);

            ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDim);
            ImGui.TextUnformatted(UiText.Text(TextId.HudFuelRate));
            ImGui.PopStyleColor();
            Utf8.TryWrite(buf, $"{Rate.Value:F2} L/min\0", out n);
            Right(buf[..(n - 1)], left + width);
        }

        HudPanel.End();
    }

    /// <summary>On the current line, ending at <paramref name="right"/> (window coordinates).</summary>
    private static void Right(ReadOnlySpan<byte> text, float right)
    {
        ImGui.SameLine();
        ImGui.SetCursorPosX(right - ImGui.CalcTextSize(text).X);
        ImGui.TextUnformatted(text);
    }
}
