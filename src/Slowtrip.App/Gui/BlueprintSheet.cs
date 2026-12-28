using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.App.Vehicles;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>On the right, one over the other: the legend of the hologram, and the figures of the vehicle, or of the two compared. Allocation-free.</summary>
internal static unsafe class BlueprintSheet
{
    private const float MaxLegend = 0.6f; // Of the height, scrolled past that.
    private const float FirstColumn = 0.7f; // Where the first of two values ends, share of the width.

    /// <summary>For <see cref="Draw"/>: nothing is hitched or unhitched.</summary>
    public const int NoChange = -2;

    /// <summary>Writes one figure of a vehicle, returns its length.</summary>
    private delegate int Figure(Span<byte> text, VehicleBlueprint blueprint);

    /// <param name="live">The vehicle as it is in the game, null when there is none.</param>
    /// <param name="other">Compared with it or hitched to it, null for none.</param>
    /// <param name="rig">The two hitched together, null when they are not.</param>
    /// <param name="partners">Those that can be hitched to it, indices in <see cref="VehicleCatalog.All"/>.</param>
    /// <param name="attach">The one picked to be hitched, -1 to let go, or <see cref="NoChange"/>.</param>
    /// <returns>Bit per kind of part pointed at in the legend.</returns>
    public static ulong Draw(BlueprintLegend legend, Vehicle? live, VehicleBlueprint blueprint, TextId name, VehicleBlueprint? other, TextId otherName, BlueprintRig? rig, VehicleCatalog catalog, ReadOnlySpan<int> partners, out int attach, ref BlueprintOptions options, Vector2 at, float width, float height, float gap)
    {
        var pointed = 0UL;
        attach = NoChange;
        ImGui.SetNextWindowPos(at);
        ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0f), new Vector2(width, height * MaxLegend));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, BlueprintColors.Panel);
        if (ImGui.Begin("###blueprint-legend"u8, BlueprintList.PanelFlags | ImGuiWindowFlags.AlwaysAutoResize))
        {
            Header(TextId.BlueprintLegend);
            pointed = legend.Draw(blueprint, rig != null ? other : null, blueprint.Kinds | (other?.Kinds ?? 0UL), ref options);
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

            if (rig != null || partners.Length > 0)
            {
                attach = Hitching(rig, catalog, partners);
            }

            if (live is { IsPedalled: false } && (other == null || rig != null))
            {
                State(live);
            }

            if (rig != null)
            {
                Span<byte> text = stackalloc byte[32];
                Utf8.TryWrite(text, $"{rig.Size.Z:F2} m", out var n);
                Value(UiText.Text(TextId.BlueprintTotalLength), text[..n]);
                Utf8.TryWrite(text, $"{rig.Tow.Definition.Mass + rig.Trailer.Definition.Mass:F0} kg", out n);
                Value(UiText.Text(TextId.BlueprintTotalMass), text[..n]);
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

    /// <summary>The button that lets go, or the one that opens the list of what can be hitched.</summary>
    private static int Hitching(BlueprintRig? rig, VehicleCatalog catalog, ReadOnlySpan<int> partners)
    {
        MenuWidgets.Gap(2f);
        if (rig != null)
        {
            return MenuWidgets.Button(LucideIcons.Unlink, UiText.Label(TextId.TrailerDetach)) ? -1 : NoChange;
        }

        if (MenuWidgets.Button(LucideIcons.Link, UiText.Label(TextId.TrailerAttach)))
        {
            ImGui.OpenPopup("##partners"u8);
        }

        var picked = NoChange;
        if (ImGui.BeginPopup("##partners"u8))
        {
            foreach (var partner in partners)
            {
                ImGui.PushID(partner);
                if (ImGui.Selectable(UiText.Text(catalog.NameOf(catalog.All[partner]))))
                {
                    picked = partner;
                }

                ImGui.PopID();
            }

            ImGui.EndPopup();
        }

        return picked;
    }

    /// <summary>What the vehicle driven is like at the moment.</summary>
    private static void State(Vehicle v)
    {
        Header(TextId.BlueprintNow);
        Span<byte> text = stackalloc byte[32];
        int n;
        if (v.IsTrailer || v.Definition.TakesDamage)
        {
            Utf8.TryWrite(text, $"{MathF.Min(v.DamageLevel, 1f) * 100f:F0} %", out n);
            Gauge(TextId.HudDamage, text[..n], v.DamageLevel, v.DamageLevel >= Vehicle.WornLevel ? UiTheme.Danger : BlueprintColors.Dimension);
        }

        if (!v.IsTrailer)
        {
            Utf8.TryWrite(text, $"{v.Fuel:F0} / {v.Definition.Fuel.Capacity:F0} L", out n);
            Gauge(TextId.HudFuel, text[..n], v.FuelLevel, new Vector4(BlueprintColors.Of(BlueprintPartKind.FuelTank), 1f));
        }

        if (v.Definition.HasCargo)
        {
            Utf8.TryWrite(text, $"{v.Cargo.Contents.Weight:F0} / {v.Cargo.MaxWeight:F0} kg", out n);
            Gauge(TextId.HudCargo, text[..n], v.Cargo.WeightShare, new Vector4(BlueprintColors.Of(BlueprintPartKind.Cargo), 1f));
            Utf8.TryWrite(text, $"{v.Cargo.Contents.Volume:F0} / {v.Cargo.MaxVolume:F0} L", out n);
            Gauge(TextId.BlueprintVolume, text[..n], v.Cargo.VolumeShare, new Vector4(BlueprintColors.Of(BlueprintPartKind.Cargo), 1f));
        }

        Utf8.TryWrite(text, $"{v.Mass:F0} kg", out n);
        Value(UiText.Text(TextId.BlueprintLoadedMass), text[..n]);
        if (!v.IsTracked)
        {
            Utf8.TryWrite(text, $"{v.TirePressure:F1} bar", out n);
            Value(UiText.Text(TextId.BlueprintPressure), text[..n]);
        }

        if (v.IsTrailer)
        {
            return;
        }

        Value(UiText.Text(TextId.BlueprintPartEngine), UiText.Text(v.EngineBroken ? TextId.HudEngineBroken : v.EngineRunning ? TextId.BlueprintRun : TextId.BlueprintStopped));
        var driveline = v.Definition.Driveline;
        Switch(TextId.HudFourWheelDrive, driveline.FourWheelDrive, v.FourWheelDrive);
        Switch(TextId.HudDiffLock, driveline.DiffLocks, v.DiffLocked);
        Switch(TextId.HudLowRange, driveline.LowRangeRatio > 0f, v.LowRange);
        Switch(TextId.HudBogieTracks, v.BogieTracks != null, v.BogieTracks is { On: true });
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
        Row(TextId.BlueprintWheelbase, a, b, static (text, v) => v.Definition.Axles.Length == 1 ? None(text) : Utf8.TryWrite(text, $"{v.Definition.AxleBase:F2} m", out var n) ? n : 0);
        Row(TextId.BlueprintTrack, a, b, static (text, v) => v.Definition.Axles[0].Track == 0f ? None(text) : Utf8.TryWrite(text, $"{v.Definition.Axles[0].Track:F2} m", out var n) ? n : 0);
        Row(TextId.BlueprintClearance, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Clearance * 100f:F0} cm", out var n) ? n : 0);
        Row(a.Definition.Tracks != null ? TextId.BlueprintBeltWidth : TextId.BlueprintPartTire, a, b, static (text, v) => v.Definition.Tracks is { } tracks ? Utf8.TryWrite(text, $"{tracks.BeltWidth * 100f:F0} cm", out var belt) ? belt : 0 : Utf8.TryWrite(text, $"Ø {v.Definition.Axles[0].Wheel.Radius * 200f:F0} cm", out var n) ? n : 0);
        Row(TextId.BlueprintMass, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Definition.Mass:0.#} kg", out var n) ? n : 0);

        Rows(TextId.BlueprintPartSuspension, a, b);
        if (a.Definition.Tracks != null || b?.Definition.Tracks != null)
        {
            Rows(TextId.BlueprintMaterial, a, b);
            Rows(TextId.BlueprintSteering, a, b);
        }

        if (a.Definition.Trailer == null || b is { Definition.Trailer: null })
        {
            Mechanics(a, b);
        }

        if (Tows(a) || (b != null && Tows(b)))
        {
            Header(TextId.TrailerHitch);
            Rows(TextId.TrailerHitch, a, b);
        }

        if (a.Definition.Cycle?.Pedals != null && (b == null || b.Definition.Cycle?.Pedals != null))
        {
            return; // Nothing to carry anything.
        }

        Header(TextId.BlueprintLayerStorage);
        if (a.Definition.Trailer == null || b is { Definition.Trailer: null })
        {
            Row(TextId.HudFuel, a, b, static (text, v) => !v.Definition.HasEngine ? None(text) : Utf8.TryWrite(text, $"{v.Definition.Fuel.Capacity:F0} L", out var n) ? n : 0);
        }

        if (a.Definition.HasCargo || b is { Definition.HasCargo: true })
        {
            Row(TextId.HudCargo, a, b, static (text, v) => !v.Definition.HasCargo ? None(text) : Utf8.TryWrite(text, $"{v.Definition.Cargo.MaxWeight:F0} kg", out var n) ? n : 0);
            Row(TextId.BlueprintVolume, a, b, static (text, v) => !v.Definition.HasCargo ? None(text) : Utf8.TryWrite(text, $"{v.Definition.Cargo.MaxVolume} L", out var n) ? n : 0);
        }

        if (a.Definition.Trailer?.Deck != null || b?.Definition.Trailer?.Deck != null)
        {
            Row(TextId.BlueprintMaxLoad, a, b, static (text, v) => v.Definition.Trailer?.Deck is not { } deck ? None(text) : Utf8.TryWrite(text, $"{deck.MaxWeight} kg", out var n) ? n : 0);
        }

        if (a.Definition.Winches.Length > 0 || b is { Definition.Winches.Length: > 0 })
        {
            Row(TextId.BlueprintPartWinch, a, b, static (text, v) => v.Definition.Winches is not [var winch, ..] ? None(text) : Utf8.TryWrite(text, $"{winch.Pull / 1000f:F0} kN · {winch.CableLength:F0} m", out var n) ? n : 0);
        }
    }

    private static bool Tows(VehicleBlueprint v) => v.Definition.Trailer != null || v.Definition.Hitches.Length > 0;

    private static int Words(Span<byte> text, TextId words)
    {
        var from = UiText.Text(words);
        from.CopyTo(text);
        return from.Length;
    }

    private static int None(Span<byte> text)
    {
        "–"u8.CopyTo(text);
        return "–"u8.Length;
    }

    /// <summary>What is told by words: one line per hitch or kind of spring, one vehicle after the other.</summary>
    private static void Rows(TextId label, VehicleBlueprint a, VehicleBlueprint? b)
    {
        Of(a, BlueprintColors.Line);
        if (b != null)
        {
            Of(b, BlueprintColors.Dimension);
        }

        void Of(VehicleBlueprint v, Vector4 color)
        {
            var d = v.Definition;
            if (label is TextId.BlueprintMaterial or TextId.BlueprintSteering)
            {
                if (d.Tracks is { } tracks)
                {
                    MenuWidgets.ValueRow(UiText.Text(label), UiText.Text(label == TextId.BlueprintMaterial ? UiNames.Material(tracks.Material) : UiNames.Steering(tracks.Steering)), ImGui.GetColorU32(color));
                }

                return;
            }

            if (label == TextId.BlueprintPartSuspension)
            {
                if (d.Axles[0].Suspension.Kind == SuspensionKind.Rigid)
                {
                    MenuWidgets.ValueRow(UiText.Text(label), UiText.Text(UiNames.Suspension(d, SuspensionKind.Rigid)), ImGui.GetColorU32(color));
                    return;
                }

                if (d.Cycle is { Frame: { SuspensionFork: false, RearShock: false } })
                {
                    return; // Its springs only stand for a frame that gives a little.
                }

                var last = (SpringKind)(-1);
                for (var a = 0; a < d.Axles.Length; a++)
                {
                    var axle = d.Axles[a];
                    if (axle.Suspension.Kind == SuspensionKind.WheelBogie && d.BogiePartner(a) < a)
                    {
                        continue; // With the first axle of the pair.
                    }

                    if (axle.Suspension.IsUnsprung)
                    {
                        MenuWidgets.ValueRow(UiText.Text(label), UiText.Text(UiNames.Suspension(d, axle.Suspension.Kind)), ImGui.GetColorU32(color));
                    }
                    else if (axle.Suspension.Spring != last)
                    {
                        last = axle.Suspension.Spring;
                        MenuWidgets.ValueRow(UiText.Text(label), UiText.Text(UiNames.Spring(last)), ImGui.GetColorU32(color));
                    }
                }

                return;
            }

            if (d.Trailer is { } trailer)
            {
                MenuWidgets.ValueRow(UiText.Text(label), UiText.Text(UiNames.Coupling(trailer.Coupling)), ImGui.GetColorU32(color));
            }

            foreach (var hitch in d.Hitches)
            {
                MenuWidgets.ValueRow(UiText.Text(label), UiText.Text(UiNames.Hitch(hitch.Kind)), ImGui.GetColorU32(color));
            }
        }
    }

    private static void Mechanics(VehicleBlueprint a, VehicleBlueprint? b)
    {
        Header(TextId.BlueprintMechanics);
        if (a.Definition.Cycle?.Pedals != null && (b == null || b.Definition.Cycle?.Pedals != null))
        {
            Row(TextId.BlueprintGears, a, b, static (text, v) => Utf8.TryWrite(text, $"{v.Definition.Cycle!.Pedals!.Gears.Length}", out var n) ? n : 0);
            return;
        }

        Row(TextId.BlueprintTorque, a, b, static (text, v) => !v.Definition.HasEngine ? None(text) : Utf8.TryWrite(text, $"{v.Definition.PeakTorque:F0} N·m", out var n) ? n : 0);
        Row(TextId.BlueprintRevs, a, b, static (text, v) => !v.Definition.HasEngine ? None(text) : Utf8.TryWrite(text, $"{v.Definition.Powertrain.IdleRpm:F0}–{v.Definition.Powertrain.MaxRpm:F0}", out var n) ? n : 0);
        Row(TextId.BlueprintGears, a, b, static (text, v) => v.Definition.Trailer != null ? None(text)
            : v.Definition.Powertrain.Hydrostatic != null ? Words(text, TextId.BlueprintHydrostatic) : Utf8.TryWrite(text, $"{v.Definition.Cycle?.Pedals?.Gears.Length ?? v.Definition.Powertrain.Gears.Length}", out var n) ? n : 0);
        Row(TextId.BlueprintDrive, a, b, static (text, v) => !v.Definition.HasEngine ? None(text)
            : v.Definition.Tracks != null ? Words(text, TextId.BlueprintTracked)
            : v.Definition.Cycle != null ? Utf8.TryWrite(text, $"{v.Definition.Axles.Length}×{v.DrivenWheels / 2}", out var single) ? single : 0 // Each wheel is simulated as two halves.
            : v.MaxDrivenWheels > v.DrivenWheels
            ? Utf8.TryWrite(text, $"{v.Definition.WheelCount}×{v.DrivenWheels}/{v.Definition.WheelCount}×{v.MaxDrivenWheels}", out var both) ? both : 0
            : Utf8.TryWrite(text, $"{v.Definition.WheelCount}×{v.DrivenWheels}", out var n) ? n : 0);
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
