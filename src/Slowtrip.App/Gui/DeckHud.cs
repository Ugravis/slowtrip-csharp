using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.App.Vehicles;
using Slowtrip.Vehicles;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Towing;

namespace Slowtrip.App.Gui;

/// <summary>
/// The storage of a trailer that carries vehicles, in its panel (<see cref="TrailerHud"/>): the weight strapped on it out of what it is made
/// for, each vehicle with its picture and weight, then the buttons for the ramps and the straps. Allocation-free.
/// </summary>
internal static class DeckHud
{
    private const float BarHeight = 8f;
    private const float IconSize = 15f;
    private const float ListScale = 0.86f;
    private const float ButtonScale = 0.8f; // Three on a row.
    private const float NeckButtonWidth = 24f;
    private const uint OverU32 = 0xFF4444EFu; // UiTheme.DangerHovered.
    private const uint LoadU32 = 0xFF1480F5u; // Of the goods in the vehicles (#F58014), ABGR.

    /// <returns>What was clicked: <see cref="TrailerHudActions.Ramps"/> or <see cref="TrailerHudActions.Straps"/>.</returns>
    public static TrailerHudActions Draw(VehicleFleet fleet, Vehicle trailer, VehicleCatalog catalog)
    {
        DrawLoads(trailer, catalog);
        MenuWidgets.Gap(6f);
        ImGui.PushFont(UiFonts.Regular, UiFonts.Size * ButtonScale);

        // One row: ramps and straps share what the small button for the neck, if any, leaves.
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var small = trailer.HasNeckRamps ? UiTheme.Scaled(NeckButtonWidth) + spacing : 0f;
        var width = MathF.Floor((ImGui.GetContentRegionAvail().X - small - spacing) * 0.5f);
        var clicked = TrailerHudActions.None;
        var down = trailer.Ramps is RampState.Deployed or RampState.Deploying;
        if (Button(LucideIcons.Ramp, TextId.DeckRamps, "K"u8, width, fleet.CanMoveRamps(trailer), down ? TextId.DeckStowRamps : TextId.DeckDeployRamps, TextId.DeckRampsBlocked))
        {
            clicked |= TrailerHudActions.Ramps;
        }

        ImGui.SameLine();
        var verdict = fleet.CanStrap(trailer);
        var release = verdict != StrapVerdict.Ready && trailer.Loads.Count > 0;
        if (Button(LucideIcons.Lasso, release ? TextId.DeckRelease : TextId.DeckTie, "J"u8, width, fleet.CanToggleStraps(trailer), release ? TextId.DeckUnstrap : TextId.DeckStrap, Reason(release ? StrapVerdict.Moving : verdict)))
        {
            clicked |= TrailerHudActions.Straps;
        }

        if (trailer.HasNeckRamps)
        {
            ImGui.SameLine();
            if (NeckButton(fleet.CanMoveNeckRamps(trailer), trailer.NeckRampsFolded))
            {
                clicked |= TrailerHudActions.NeckRamps;
            }
        }

        ImGui.PopFont();
        return clicked;
    }

    /// <summary>Why nothing can be strapped.</summary>
    public static TextId Reason(StrapVerdict verdict) => verdict switch
    {
        StrapVerdict.Moving => TextId.DeckMoving,
        StrapVerdict.NotWhole => TextId.DeckNotWhole,
        _ => TextId.DeckNothing,
    };

    private static void DrawLoads(Vehicle trailer, VehicleCatalog catalog)
    {
        Span<byte> buf = stackalloc byte[48];
        var most = trailer.Definition.Trailer!.Deck!.MaxWeight;
        var weight = trailer.LoadsMass;
        Utf8.TryWrite(buf, $"{weight:F0} / {most} kg", out var n);
        var over = weight > most; // Allowed: the driver bears the consequences.
        MenuWidgets.ValueRow(UiText.Text(TextId.DeckLoad), buf[..n], over ? OverU32 : 0u);

        var width = UiTheme.Scaled(UiTheme.HudPanelWidth);
        var bar = new Vector2(width, MathF.Round(UiTheme.Scaled(BarHeight)));
        var min = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, min + bar, UiTheme.FrameU32, bar.Y * 0.5f);
        if (weight > 0f)
        {
            draw.AddRectFilled(min, min + new Vector2(MathF.Max(MathF.Round(width * MathF.Min(weight / most, 1f)), bar.Y), bar.Y), over ? OverU32 : LoadU32, bar.Y * 0.5f);
        }

        ImGui.Dummy(bar);
        ImGui.PushFont(UiFonts.Regular, UiFonts.Size * ListScale);
        ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDim);
        if (trailer.Loads.Count == 0)
        {
            ImGui.TextUnformatted(UiText.Text(TextId.DeckEmpty));
        }

        var left = ImGui.GetCursorPosX();
        for (var i = 0; i < trailer.Loads.Count; i++)
        {
            var load = trailer.Loads[i];
            VehicleIcon.Draw(load.Definition.Category, UiTheme.Scaled(IconSize), ImGui.GetFrameHeight());
            Utf8.TryWrite(buf, $"{load.Mass:F0} kg\0", out n);
            ReadOnlySpan<byte> kilos = buf[..(n - 1)];
            var end = left + width - InteractionPrompt.TextSize(kilos).X;
            UiWidgets.TruncatedText(UiText.Text(catalog.NameOf(load.Definition)), end - ImGui.GetCursorPosX() - UiTheme.Scaled(6f), UiTheme.TextDimU32);
            ImGui.SameLine();
            ImGui.SetCursorPosX(end);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(kilos);
        }

        ImGui.PopStyleColor();
        ImGui.PopFont();
    }

    /// <summary>What it does on hover. Greyed, with the reason, when it cannot be done now.</summary>
    private static bool Button(ReadOnlySpan<byte> icon, TextId text, ReadOnlySpan<byte> key, float width, bool possible, TextId hint, TextId reason)
    {
        Span<byte> buf = stackalloc byte[64];
        Utf8.TryWrite(buf, $"{icon} {UiText.Text(text)} ({key})\0", out var n);
        ImGui.BeginDisabled(!possible);
        var clicked = UiWidgets.PrimaryButton(buf[..n], width);
        ImGui.EndDisabled();
        UiWidgets.Tooltip(UiText.Text(possible ? hint : reason), ImGuiHoveredFlags.AllowWhenDisabled);
        return clicked;
    }

    /// <summary>Secondary: grey, only its picture.</summary>
    private static bool NeckButton(bool possible, bool folded)
    {
        Span<byte> buf = stackalloc byte[16];
        Utf8.TryWrite(buf, $"{LucideIcons.Ramp}##neck\0", out var n);
        ImGui.BeginDisabled(!possible);
        var clicked = ImGui.Button(buf[..n], new Vector2(UiTheme.Scaled(NeckButtonWidth), 0f));
        ImGui.EndDisabled();
        UiWidgets.Tooltip(UiText.Text(!possible ? TextId.DeckNeckBlocked : folded ? TextId.DeckLowerNeckRamps : TextId.DeckFoldNeckRamps), ImGuiHoveredFlags.AllowWhenDisabled);
        return clicked;
    }
}
