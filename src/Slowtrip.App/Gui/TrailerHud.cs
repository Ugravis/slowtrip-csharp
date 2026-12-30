using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.App.Vehicles;
using Slowtrip.Vehicles;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>What was clicked in the <see cref="TrailerHud"/>, to apply like its key.</summary>
[Flags]
public enum TrailerHudActions
{
    None = 0,

    /// <summary>Attach or detach (G).</summary>
    Trailer = 1,

    /// <summary>Ramps down or away (K).</summary>
    Ramps = 2,

    /// <summary>Strap or unstrap (J).</summary>
    Straps = 4,

    /// <summary>Ramps up to the neck folded or put back: no key.</summary>
    NeckRamps = 8,
}

/// <summary>
/// Last in the left column, for vehicles that can tow: the trailer attached, what it weighs and carries, and a button to let it
/// go; without one, what the vehicle can tow with, and a button to attach the trailer in reach. Greyed when it cannot be
/// done now. Allocation-free.
/// </summary>
public static class TrailerHud
{
    private const float Gravity = 9.81f; // The load on the hitch reads in kg.

    /// <summary>Draws the panel in the left column (<see cref="HudPanel.BeginColumn"/>).</summary>
    /// <param name="vehicle">The one the column is about: the driven one, or for an instant the one just left.</param>
    public static TrailerHudActions Draw(VehicleFleet fleet, Vehicle vehicle, VehicleCatalog catalog)
    {
        if (vehicle.Definition.Hitches.Length == 0)
        {
            return TrailerHudActions.None;
        }

        var clicked = TrailerHudActions.None;
        if (HudPanel.Begin("hud-trailer"u8, TextId.HudTrailer))
        {
            clicked = vehicle.Trailer is { } trailer ? DrawAttached(fleet, vehicle, trailer, catalog) : DrawAlone(fleet, vehicle, catalog) ? TrailerHudActions.Trailer : TrailerHudActions.None;
        }

        HudPanel.End();
        return vehicle == fleet.Active ? clicked : TrailerHudActions.None;
    }

    private static TrailerHudActions DrawAttached(VehicleFleet fleet, Vehicle lead, Vehicle trailer, VehicleCatalog catalog)
    {
        Span<byte> buf = stackalloc byte[48];
        DrawName(trailer, catalog);
        MenuWidgets.ValueRow(UiText.Text(TextId.TrailerHitch), UiText.Text(UiNames.Coupling(trailer.Definition.Trailer!.Coupling)));
        DrawWeight(trailer, buf);
        Utf8.TryWrite(buf, $"{trailer.CouplerLoad / Gravity:F0} kg", out var n);
        MenuWidgets.ValueRow(UiText.Text(TextId.TrailerHitchLoad), buf[..n]);

        MenuWidgets.Separator();
        var clicked = TrailerHudActions.None;
        if (trailer.HasDeck)
        {
            clicked = DeckHud.Draw(fleet, lead, trailer, catalog);
        }
        else if (trailer.Definition.HasCargo)
        {
            CargoHud.DrawHold(trailer.Cargo);
        }
        else
        {
            DrawDim(TextId.TrailerNoCargo);
        }

        MenuWidgets.Gap(6f);
        var possible = fleet.CanDetachTrailer;
        ImGui.BeginDisabled(!possible);
        clicked |= UiWidgets.DangerOutlineButton(ButtonLabel(LucideIcons.Unlink, TextId.TrailerDetach, buf)) ? TrailerHudActions.Trailer : TrailerHudActions.None;
        ImGui.EndDisabled();
        if (!possible)
        {
            UiWidgets.Tooltip(UiText.Text(TextId.TrailerStopFirst), ImGuiHoveredFlags.AllowWhenDisabled);
        }

        return clicked;
    }

    private static bool DrawAlone(VehicleFleet fleet, Vehicle vehicle, VehicleCatalog catalog)
    {
        Span<byte> buf = stackalloc byte[48];
        foreach (var hitch in vehicle.Definition.Hitches)
        {
            MenuWidgets.ValueRow(UiText.Text(hitch.Kind.IsLifted() ? TextId.TrailerFifthWheel : TextId.TrailerHitch), UiText.Text(UiNames.Hitch(hitch.Kind)));
        }

        var driven = vehicle == fleet.Active;
        var nearby = driven ? fleet.TrailerNearby : null;
        var blocked = driven && nearby == null ? fleet.TrailerBlocked : null;
        var incompatible = driven && nearby == null && blocked == null ? fleet.TrailerIncompatible : null;
        // Two lines whatever is near: the column would jump as a trailer comes and goes.
        if (nearby != null)
        {
            DrawShortName(nearby, catalog);
            DrawWeight(nearby, buf);
        }
        else if (blocked != null)
        {
            DrawShortName(blocked, catalog);
            ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.Warning);
            ImGui.TextUnformatted(UiText.Text(TextId.TrailerBedLoaded));
            ImGui.PopStyleColor();
        }
        else if (incompatible != null)
        {
            DrawShortName(incompatible, catalog);
            MenuWidgets.ValueRow(UiText.Text(TextId.TrailerNeedsHitch), UiText.Text(UiNames.Coupling(incompatible.Definition.Trailer!.Coupling)), ImGui.GetColorU32(UiTheme.Warning));
        }
        else
        {
            DrawDim(fleet.AttachingTrailer && driven ? TextId.TrailerAttaching : TextId.TrailerNone);
            ImGui.Dummy(new Vector2(0f, ImGui.GetTextLineHeight()));
        }

        var possible = fleet.TrailerInReach != null;
        ImGui.BeginDisabled(!possible);
        var clicked = UiWidgets.PrimaryButton(ButtonLabel(LucideIcons.Link, TextId.TrailerAttach, buf));
        ImGui.EndDisabled();
        if (!possible)
        {
            UiWidgets.Tooltip(UiText.Text(nearby != null ? TextId.TrailerStopFirst : blocked != null ? TextId.TrailerBedLoaded : incompatible != null ? TextId.TrailerIncompatible : TextId.TrailerTooFar), ImGuiHoveredFlags.AllowWhenDisabled);
        }

        return clicked;
    }

    /// <summary>On one line: without the hitch it needs, in brackets.</summary>
    private static unsafe void DrawShortName(Vehicle trailer, VehicleCatalog catalog)
    {
        var name = UiText.Text(catalog.NameOf(trailer.Definition));
        var bracket = name.IndexOf(" ("u8);
        fixed (byte* p = name)
        {
            ImGui.TextUnformatted(p, p + (bracket > 0 ? bracket : name.Length));
        }
    }

    private static void DrawName(Vehicle trailer, VehicleCatalog catalog)
    {
        ImGui.PushFont(UiFonts.Bold, 0f);
        ImGui.PushTextWrapPos(0f);
        ImGui.TextUnformatted(UiText.Text(catalog.NameOf(trailer.Definition)));
        ImGui.PopTextWrapPos();
        ImGui.PopFont();
    }

    /// <summary>With its goods.</summary>
    private static void DrawWeight(Vehicle trailer, Span<byte> buf)
    {
        Utf8.TryWrite(buf, $"{trailer.Mass:F0} kg", out var n);
        MenuWidgets.ValueRow(UiText.Text(TextId.TrailerWeight), buf[..n]);
    }

    private static void DrawDim(TextId text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDim);
        ImGui.TextUnformatted(UiText.Text(text));
        ImGui.PopStyleColor();
    }

    private static ReadOnlySpan<byte> ButtonLabel(ReadOnlySpan<byte> icon, TextId text, Span<byte> buf)
    {
        Utf8.TryWrite(buf, $"{icon} {UiText.Text(text)} (G)\0", out var n);
        return buf[..n];
    }
}
