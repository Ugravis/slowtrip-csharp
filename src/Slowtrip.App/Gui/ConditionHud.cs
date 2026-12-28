using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>
/// What a trip uses up, at the bottom of the left column. Fuel: litres left out of the capacity, a gauge the colour of fuel
/// (red on the reserve), and the consumption in litres per minute (<see cref="FuelRateAverage"/>). Damage: points taken out
/// of the vehicle's durability, a gauge that turns from green to red as it fills up, with a mark where the engine starts to suffer.
/// Allocation-free.
/// </summary>
public static class ConditionHud
{
    private const float ReserveLevel = 0.1f;

    internal const uint FuelU32 = 0xFF1BA2D9u; // FuelMesh.Color, ABGR.
    private const uint AlertU32 = 0xFF2626DCu; // UiTheme.Danger, ABGR.

    private const float SectionGap = 8f; // Between fuel and damage, on top of the usual spacing.
    private const float MarkOverhang = 2f; // Of the mark, above and below the gauge.
    private const float MarkWidth = 2f;

    // Colour of the damage gauge by level, ABGR: green, yellow, orange, then red from where the engine suffers.
    private static readonly (float Level, uint Color)[] DamageStops =
        [(0f, 0xFF5EC522u), (0.4f, 0xFF15CCFAu), (0.65f, 0xFF1673F9u), (Vehicle.WornLevel, AlertU32), (1f, 0xFF1C1CB9u)];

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
        if (HudPanel.Begin("hud-condition"u8, TextId.HudCondition))
        {
            DrawFuel(vehicle);
            if (vehicle.Definition.TakesDamage)
            {
                ImGui.Dummy(new Vector2(0f, UiTheme.Scaled(SectionGap) - ImGui.GetStyle().ItemSpacing.Y));
                DrawDamage(vehicle);
            }
        }

        HudPanel.End();
    }

    private static void DrawFuel(Vehicle vehicle)
    {
        Span<byte> buf = stackalloc byte[32];

        // Never "0 L" while the engine still runs.
        Utf8.TryWrite(buf, $"{MathF.Ceiling(vehicle.Fuel):F0} / {vehicle.Definition.Fuel.Capacity:F0} L", out var n);
        Row(UiText.Text(TextId.HudFuel), buf[..n], dim: false);
        var level = vehicle.FuelLevel;
        Gauge(level, level <= ReserveLevel ? AlertU32 : FuelU32);
        if (vehicle.FuelEmpty)
        {
            Alert(UiText.Text(TextId.HudFuelEmpty));
            return;
        }

        Utf8.TryWrite(buf, $"{Rate.Value:F2} L/min\0", out n); // ImGui reads up to the zero: the longer text above is still behind.
        Row(UiText.Text(TextId.HudFuelRate), buf[..(n - 1)], dim: true);
    }

    private static void DrawDamage(Vehicle vehicle)
    {
        Span<byte> buf = stackalloc byte[32];

        // Full only once broken.
        Utf8.TryWrite(buf, $"{MathF.Floor(vehicle.Damage):F0} / {vehicle.Definition.Durability:F0}", out var n);
        Row(UiText.Text(TextId.HudDamage), buf[..n], dim: false);
        var worn = vehicle.DamageLevel >= Vehicle.WornLevel;
        var gauge = ImGui.GetCursorScreenPos();
        Gauge(vehicle.DamageLevel, DamageColor(vehicle.DamageLevel));
        WornMark(gauge);
        if (worn)
        {
            Alert(UiText.Text(vehicle.EngineBroken ? TextId.HudEngineBroken : TextId.HudEngineWorn));
        }
    }

    /// <summary>A name on the left, its value on the right: white with the value in bold, or all dim.</summary>
    internal static void Row(ReadOnlySpan<byte> label, ReadOnlySpan<byte> value, bool dim)
    {
        var right = ImGui.GetCursorPosX() + UiTheme.Scaled(UiTheme.HudPanelWidth);
        ImGui.PushStyleColor(ImGuiCol.Text, dim ? UiTheme.TextDim : Vector4.One);
        ImGui.TextUnformatted(label);
        ImGui.SameLine();
        if (!dim)
        {
            ImGui.PushFont(UiFonts.Bold, 0f);
        }

        ImGui.SetCursorPosX(right - InteractionPrompt.TextSize(value).X);
        ImGui.TextUnformatted(value);
        if (!dim)
        {
            ImGui.PopFont();
        }

        ImGui.PopStyleColor();
    }

    private static void Alert(ReadOnlySpan<byte> text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.DangerHovered);
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
    }

    private static void Gauge(float level, uint color)
    {
        var bar = new Vector2(UiTheme.Scaled(UiTheme.HudPanelWidth), MathF.Round(UiTheme.Scaled(VehicleTelemetryHud.BarHeight)));
        var min = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, min + bar, UiTheme.FrameU32, bar.Y * 0.5f);
        if (level > 0f)
        {
            draw.AddRectFilled(min, min + new Vector2(MathF.Round(bar.X * level), bar.Y), color, bar.Y * 0.5f);
        }

        ImGui.Dummy(bar);
    }

    /// <summary>Mark on the gauge at <paramref name="min"/>, where <see cref="Vehicle.WornLevel"/> is: power loss and stalls start there.</summary>
    private static void WornMark(Vector2 min)
    {
        var overhang = MathF.Round(UiTheme.Scaled(MarkOverhang));
        var height = MathF.Round(UiTheme.Scaled(VehicleTelemetryHud.BarHeight)) + (2f * overhang);
        var mark = min + new Vector2(MathF.Round(UiTheme.Scaled(UiTheme.HudPanelWidth) * Vehicle.WornLevel), -overhang);
        ImGui.GetWindowDrawList().AddRectFilled(mark, mark + new Vector2(MathF.Round(UiTheme.Scaled(MarkWidth)), height), 0xFFFFFFFFu);
    }

    /// <summary>Of the whole gauge at <paramref name="level"/>, blended between the <see cref="DamageStops"/> around it.</summary>
    private static uint DamageColor(float level)
    {
        var i = 1;
        while (i < DamageStops.Length - 1 && level > DamageStops[i].Level)
        {
            i++;
        }

        var (from, a) = DamageStops[i - 1];
        var (to, b) = DamageStops[i];
        var t = Math.Clamp((level - from) / (to - from), 0f, 1f);
        var color = 0xFF000000u;
        for (var shift = 0; shift < 24; shift += 8)
        {
            color |= (uint)MathF.Round(float.Lerp((a >> shift) & 0xFF, (b >> shift) & 0xFF, t)) << shift;
        }

        return color;
    }
}
