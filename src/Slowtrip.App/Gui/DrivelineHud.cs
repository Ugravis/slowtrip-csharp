using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>
/// Driveline options, left column under the telemetry: four-wheel drive, differential locks, low
/// range, rear steering, tracks over the bogies, one checkbox each, and the angle of a tipping bed: only those the vehicle has, and no panel without any. While the transfer case waits
/// to engage (the vehicle brakes down to the shift speed), the low-range row blinks in the warning colour; the
/// rear steering row stays in it while the speed holds the rear axles straight. Allocation-free.
/// </summary>
public static class DrivelineHud
{
    private const float BlinkHz = 3f;
    private const float RowGap = 1f; // Unscaled.
    private const float RowPadding = 1f; // Unscaled.

    private const uint PendingU32 = 0xFF0B9EF5u; // UiTheme.Warning (#F59E0B), ABGR.

    /// <summary>Draws the panel in the left column (<see cref="HudPanel.BeginColumn"/>); returns the boxes clicked.</summary>
    public static DrivelineHudActions Draw(Vehicle vehicle)
    {
        var actions = DrivelineHudActions.None;
        var fitted = vehicle.Definition.Driveline;
        if (!fitted.FourWheelDrive && !fitted.DiffLocks && fitted.LowRangeRatio <= 0f && fitted.RearSteer == null && vehicle.Turret == null && vehicle.Tipper == null && vehicle.Articulation == null)
        {
            return actions;
        }

        if (HudPanel.Begin("hud-driveline"u8, TextId.HudDriveline))
        {
            // Tight rows: the boxes sit one under the other with almost no gap.
            var style = ImGui.GetStyle();
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(style.ItemSpacing.X, UiTheme.Scaled(RowGap)));
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(style.FramePadding.X, UiTheme.Scaled(RowPadding)));
            var value = vehicle.FourWheelDrive;
            actions |= fitted.FourWheelDrive && UiWidgets.Checkbox(UiText.Label(TextId.HudFourWheelDrive), ref value, true)
                ? DrivelineHudActions.FourWheelDrive : 0;

            value = vehicle.DiffLocked;
            actions |= fitted.DiffLocks && UiWidgets.Checkbox(UiText.Label(TextId.HudDiffLock), ref value, true)
                ? DrivelineHudActions.DiffLock : 0;

            value = vehicle.LowRangeRequested;
            var blinkOn = (ImGui.GetTime() * BlinkHz * 2.0 % 2.0) < 1.0;
            actions |= fitted.LowRangeRatio > 0f && UiWidgets.Checkbox(UiText.Label(TextId.HudLowRange), ref value, true, vehicle.LowRangePending && blinkOn ? PendingU32 : 0u)
                ? DrivelineHudActions.LowRange : 0;

            value = vehicle.RearSteer;
            actions |= fitted.RearSteer != null && UiWidgets.Checkbox(UiText.Label(TextId.HudRearSteer), ref value, true, vehicle.RearSteerSuspended ? PendingU32 : 0u)
                ? DrivelineHudActions.RearSteer : 0;

            if (vehicle.Turret is { } turret)
            {
                var works = turret.Definition.Mode == TurretMode.Work;
                value = works ? turret.Working : turret.Locked;
                actions |= UiWidgets.Checkbox(UiText.Label(works ? TextId.HudWorkMode : TextId.HudTurretLock), ref value, true) ? DrivelineHudActions.Turret : 0;
            }

            if (vehicle.BogieTracks is { } tracks) // Greyed as it rolls; blinks while they go on or off.
            {
                value = tracks.Wanted;
                actions |= UiWidgets.Checkbox(UiText.Label(TextId.HudBogieTracks), ref value, vehicle.CanFitTracks, tracks.Moving && blinkOn ? PendingU32 : 0u) ? DrivelineHudActions.BogieTracks : 0;
            }

            if (vehicle.Tipper is { } tipper)
            {
                Span<byte> text = stackalloc byte[16];
                Utf8.TryWrite(text, $"{tipper.Angle * (180f / MathF.PI):F0}°", out var written);
                ConditionHud.Row(UiText.Text(TextId.HudTipper), text[..written], dim: tipper.Lowered);
            }

            if (vehicle.Articulation is { } articulation) // Standing, it stays folded: worth telling.
            {
                Span<byte> text = stackalloc byte[16];
                var angle = MathF.Round(articulation.Angle * (180f / MathF.PI));
                Utf8.TryWrite(text, $"{angle:+0;-0;0}°", out var written);
                ConditionHud.Row(UiText.Text(TextId.HudArticulation), text[..written], dim: angle == 0f);
                if (articulation.Definition.MaxRoll > 0f)
                {
                    var roll = MathF.Round(articulation.Roll * (180f / MathF.PI));
                    text.Clear(); // It may be shorter.
                    Utf8.TryWrite(text, $"{roll:+0;-0;0}°", out written);
                    ConditionHud.Row(UiText.Text(TextId.HudFrameRoll), text[..written], dim: roll == 0f);
                }
            }

            ImGui.PopStyleVar(2);
        }

        HudPanel.End();
        return actions;
    }
}

/// <summary>Driveline boxes clicked this frame.</summary>
[Flags]
public enum DrivelineHudActions
{
    None = 0,
    FourWheelDrive = 1,
    DiffLock = 2,
    LowRange = 4,
    RearSteer = 8,
    Turret = 16,
    BogieTracks = 32,
}
