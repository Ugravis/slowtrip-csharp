using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>
/// Tire pressure, left column under the driveline: the pressure now (in the warning colour while it
/// works towards the target), a slider for the target, and one button per preset.
/// Allocation-free.
/// </summary>
public static class TirePressureHud
{
    private static readonly TextId[] PresetNames =
        [TextId.HudPressureRoad, TextId.HudPressureGravel, TextId.HudPressureMud, TextId.HudPressureRock, TextId.HudPressureSand];

    /// <summary>Draws the panel in the left column (<see cref="HudPanel.BeginColumn"/>); true when the driver picked a new target.</summary>
    public static bool Draw(Vehicle vehicle, out float target)
    {
        target = vehicle.TirePressureTarget;
        var range = vehicle.Definition.Tire.Pressure;
        var picked = false;
        if (HudPanel.Begin("hud-tires"u8, TextId.HudTires))
        {
            Span<byte> buf = stackalloc byte[32];
            var moving = vehicle.TirePressure != vehicle.TirePressureTarget;
            Utf8.TryWrite(buf, $"{vehicle.TirePressure:F1} bar", out var n);
            ImGui.PushFont(UiFonts.Bold, 0f);
            ImGui.PushStyleColor(ImGuiCol.Text, moving ? UiTheme.Warning : ImGui.GetStyle().Colors[(int)ImGuiCol.Text]);
            ImGui.TextUnformatted(buf[..n]);
            ImGui.PopStyleColor();
            ImGui.PopFont();

            var value = target;
            if ((UiWidgets.Slider("##tire-pressure"u8, ref value, range.Min, range.Max, "F1") & SliderResult.Changed) != 0)
            {
                target = MathF.Round(value * 10f) / 10f; // 0.1 bar steps.
                picked = true;
            }

            // Two rows of three equal columns: road, gravel, mud; rock, sand.
            for (var i = 0; i < PresetNames.Length; i++)
            {
                var pressure = range.Of((TirePressurePreset)i);
                var active = MathF.Abs(vehicle.TirePressureTarget - pressure) < 0.01f;
                if (UiWidgets.Segment(UiText.Label(PresetNames[i]), active, i % 3, 3))
                {
                    target = pressure;
                    picked = true;
                }

                Utf8.TryWrite(buf, $"{pressure:F1} bar", out n);
                UiWidgets.Tooltip(buf[..n]);
            }
        }

        HudPanel.End();
        return picked;
    }
}
