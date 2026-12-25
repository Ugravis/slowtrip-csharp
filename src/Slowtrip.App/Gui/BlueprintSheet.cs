using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>On the right, one over the other: the legend of the hologram, and the figures of the vehicle, or of the two compared. Allocation-free.</summary>
internal static unsafe class BlueprintSheet
{
    private const float MaxLegend = 0.6f; // Of the height, scrolled past that.
    private const float FirstColumn = 0.7f; // Where the first of two values ends, share of the width.

    /// <summary>Writes one figure of a vehicle, returns its length.</summary>
    private delegate int Figure(Span<byte> text, VehicleBlueprint blueprint);

    /// <param name="live">The vehicle as it is in the game, null when there is none.</param>
    /// <param name="other">Compared with it, null for none.</param>
    /// <returns>Bit per kind of part pointed at in the legend.</returns>
    public static ulong Draw(BlueprintLegend legend, Vehicle? live, VehicleBlueprint blueprint, TextId name, VehicleBlueprint? other, TextId otherName, ref BlueprintOptions options, Vector2 at, float width, float height, float gap)
    {
        var pointed = 0UL;
        ImGui.SetNextWindowPos(at);
        ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0f), new Vector2(width, height * MaxLegend));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, BlueprintColors.Panel);
        if (ImGui.Begin("###blueprint-legend"u8, BlueprintList.PanelFlags | ImGuiWindowFlags.AlwaysAutoResize))
        {
            Header(TextId.BlueprintLegend);
            pointed = legend.Draw(blueprint, blueprint.Kinds | (other?.Kinds ?? 0UL), ref options);
        }

        var taken = ImGui.GetWindowHeight() + gap;
        ImGui.End();

        ImGui.SetNextWindowPos(at + new Vector2(0f, taken));
        ImGui.SetNextWindowSize(new Vector2(width, height - taken)); // Down to the foot of the list.
        if (ImGui.Begin("###blueprint-sheet"u8, BlueprintList.PanelFlags))
        {
            Name(name, BlueprintColors.Line);
            if (other != null)
            {
                Name(otherName, BlueprintColors.Dimension);
            }

            if (live != null && other == null)
            {
                State(live);
            }

            Rows(blueprint, other);
            MenuWidgets.Gap(4f);
            ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDimU32);
            MenuWidgets.Paragraph(UiText.Text(TextId.BlueprintHint));
            ImGui.PopStyleColor();
        }

        ImGui.End();
        ImGui.PopStyleColor();
        return pointed;
    }

    /// <summary>What the vehicle driven is like at the moment.</summary>
    private static void State(Vehicle v)
    {
        Header(TextId.BlueprintNow);
        Span<byte> text = stackalloc byte[32];
        Utf8.TryWrite(text, $"{MathF.Min(v.DamageLevel, 1f) * 100f:F0} %", out var n);
        Gauge(TextId.HudDamage, text[..n], v.DamageLevel, v.DamageLevel >= Vehicle.WornLevel ? UiTheme.Danger : BlueprintColors.Dimension);
        Utf8.TryWrite(text, $"{v.Fuel:F0} / {v.Definition.Fuel.Capacity:F0} L", out n);
        Gauge(TextId.HudFuel, text[..n], v.FuelLevel, new Vector4(BlueprintColors.Of(BlueprintPartKind.FuelTank), 1f));
        if (v.Definition.HasCargo)
        {
            Utf8.TryWrite(text, $"{v.Cargo.Contents.Weight:F0} / {v.Cargo.MaxWeight:F0} kg", out n);
            Gauge(TextId.HudCargo, text[..n], v.Cargo.WeightShare, new Vector4(BlueprintColors.Of(BlueprintPartKind.Cargo), 1f));
            Utf8.TryWrite(text, $"{v.Cargo.Contents.Volume:F0} / {v.Cargo.MaxVolume:F0} L", out n);
            Gauge(TextId.BlueprintVolume, text[..n], v.Cargo.VolumeShare, new Vector4(BlueprintColors.Of(BlueprintPartKind.Cargo), 1f));
        }

        Utf8.TryWrite(text, $"{v.Mass:F0} kg", out n);
        Value(UiText.Text(TextId.BlueprintLoadedMass), text[..n]);
        Utf8.TryWrite(text, $"{v.TirePressure:F1} bar", out n);
        Value(UiText.Text(TextId.BlueprintPressure), text[..n]);
        Value(UiText.Text(TextId.BlueprintPartEngine), UiText.Text(v.EngineBroken ? TextId.HudEngineBroken : v.EngineRunning ? TextId.BlueprintRun : TextId.BlueprintStopped));
        var driveline = v.Definition.Driveline;
        Switch(TextId.HudFourWheelDrive, driveline.FourWheelDrive, v.FourWheelDrive);
        Switch(TextId.HudDiffLock, driveline.DiffLocks, v.DiffLocked);
        Switch(TextId.HudLowRange, driveline.LowRangeRatio > 0f, v.LowRange);
    }

    private static void Switch(TextId name, bool fitted, bool on)
    {
        if (fitted)
        {
            Value(UiText.Text(name), UiText.Text(on ? TextId.BlueprintOn : TextId.BlueprintOff));
        }
    }

    /// <summary>A figure over a thin bar.</summary>
    private static void Gauge(TextId name, ReadOnlySpan<byte> value, float share, Vector4 color)
    {
        Value(UiText.Text(name), value);
        var height = UiTheme.Scaled(3f);
        var width = ImGui.GetContentRegionAvail().X;
        var min = ImGui.GetCursorScreenPos() - new Vector2(0f, ImGui.GetStyle().ItemSpacing.Y * 0.5f);
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(min, min + new Vector2(width, height), ImGui.GetColorU32(color with { W = 0.18f }), height);
        list.AddRectFilled(min, min + new Vector2(width * Math.Clamp(share, 0f, 1f), height), ImGui.GetColorU32(color), height);
        ImGui.Dummy(new Vector2(0f, height));
    }

    private static void Rows(VehicleBlueprint a, VehicleBlueprint? b)
    {
        Header(TextId.BlueprintDimensions);
        Row(TextId.BlueprintLength, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Size.Z:F2} m", out var n) ? n : 0);
        Row(TextId.BlueprintWidth, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Size.X:F2} m", out var n) ? n : 0);
        Row(TextId.BlueprintHeight, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Size.Y:F2} m", out var n) ? n : 0);
        Row(TextId.BlueprintWheelbase, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Definition.Wheelbase:F2} m", out var n) ? n : 0);
        Row(TextId.BlueprintTrack, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Definition.Axles[0].Track:F2} m", out var n) ? n : 0);
        Row(TextId.BlueprintClearance, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Clearance * 100f:F0} cm", out var n) ? n : 0);
        Row(TextId.BlueprintPartTire, a, b, static (text, v) => Utf8.TryWrite(text, $"Ø {v.Definition.Axles[0].Wheel.Radius * 200f:F0} cm", out var n) ? n : 0);
        Row(TextId.BlueprintMass, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Definition.Mass:F0} kg", out var n) ? n : 0);

        Header(TextId.BlueprintMechanics);
        Row(TextId.BlueprintTorque, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Definition.Powertrain.MaxTorque:F0} N·m", out var n) ? n : 0);
        Row(TextId.BlueprintRevs, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Definition.Powertrain.IdleRpm:F0}–{v.Definition.Powertrain.MaxRpm:F0}", out var n) ? n : 0);
        Row(TextId.BlueprintGears, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Definition.Powertrain.Gears.Length}", out var n) ? n : 0);
        Row(TextId.BlueprintDrive, a, b, static (text, v) => v.MaxDrivenWheels > v.DrivenWheels
            ? Utf8.TryWrite(text, $"{v.Definition.WheelCount}×{v.DrivenWheels}/{v.Definition.WheelCount}×{v.MaxDrivenWheels}", out var both) ? both : 0
            : Utf8.TryWrite(text, $"{v.Definition.WheelCount}×{v.DrivenWheels}", out var n) ? n : 0);

        Header(TextId.BlueprintLayerStorage);
        Row(TextId.HudFuel, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Definition.Fuel.Capacity:F0} L", out var n) ? n : 0);
        Row(TextId.HudCargo, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Definition.Cargo.MaxWeight:F0} kg", out var n) ? n : 0);
        Row(TextId.BlueprintVolume, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Definition.Cargo.MaxVolume} L", out var n) ? n : 0);
    }

    private static void Row(TextId label, VehicleBlueprint a, VehicleBlueprint? b, Figure figure)
    {
        Span<byte> text = stackalloc byte[32];
        var length = figure(text, a);
        if (b == null)
        {
            Value(UiText.Text(label), text[..length]);
            return;
        }

        var left = ImGui.GetCursorPosX();
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDimU32);
        ImGui.TextUnformatted(UiText.Text(label));
        ImGui.PopStyleColor();
        Value(text[..length], left + (width * FirstColumn), BlueprintColors.Line);
        length = figure(text, b);
        Value(text[..length], left + width, BlueprintColors.Dimension);
    }

    /// <summary>In the colour of the vehicle, as when two are compared.</summary>
    private static void Value(ReadOnlySpan<byte> label, ReadOnlySpan<byte> value) =>
        MenuWidgets.ValueRow(label, value, ImGui.GetColorU32(BlueprintColors.Line));

    private static void Value(ReadOnlySpan<byte> text, float right, Vector4 color)
    {
        fixed (byte* p = text)
        {
            ImGui.SameLine(right - ImGui.CalcTextSize(p, p + text.Length).X);
            ImGui.PushStyleColor(ImGuiCol.Text, color);
            ImGui.TextUnformatted(p, p + text.Length);
            ImGui.PopStyleColor();
        }
    }

    private static void Name(TextId name, Vector4 color)
    {
        ImGui.PushFont(UiFonts.Bold, 0f);
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        MenuWidgets.Paragraph(UiText.Text(name));
        ImGui.PopStyleColor();
        ImGui.PopFont();
    }

    private static void Header(TextId title)
    {
        ImGui.Spacing();
        ImGui.PushFont(UiFonts.Bold, 0f);
        ImGui.PushStyleColor(ImGuiCol.Separator, BlueprintColors.Line with { W = 0.35f });
        ImGui.SeparatorText(UiText.Text(title));
        ImGui.PopStyleColor();
        ImGui.PopFont();
    }
}
