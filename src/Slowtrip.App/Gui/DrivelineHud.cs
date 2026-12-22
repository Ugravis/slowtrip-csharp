using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>
/// Driveline options, left column under the telemetry: four-wheel drive, differential locks, low
/// range, rear steering, one checkbox each. Options the vehicle lacks are greyed out. While the transfer case waits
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
        if (HudPanel.Begin("hud-driveline"u8, TextId.HudDriveline))
        {
            // Tight rows: the boxes sit one under the other with almost no gap.
            var style = ImGui.GetStyle();
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(style.ItemSpacing.X, UiTheme.Scaled(RowGap)));
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(style.FramePadding.X, UiTheme.Scaled(RowPadding)));
            var fitted = vehicle.Definition.Driveline;
            var value = vehicle.FourWheelDrive;
            actions |= UiWidgets.Checkbox(UiText.Label(TextId.HudFourWheelDrive), ref value, fitted.FourWheelDrive)
                ? DrivelineHudActions.FourWheelDrive : 0;

            value = vehicle.DiffLocked;
            actions |= UiWidgets.Checkbox(UiText.Label(TextId.HudDiffLock), ref value, fitted.DiffLocks)
                ? DrivelineHudActions.DiffLock : 0;

            value = vehicle.LowRangeRequested;
            var blinkOn = (ImGui.GetTime() * BlinkHz * 2.0 % 2.0) < 1.0;
            actions |= UiWidgets.Checkbox(UiText.Label(TextId.HudLowRange), ref value, fitted.LowRangeRatio > 0f, vehicle.LowRangePending && blinkOn ? PendingU32 : 0u)
                ? DrivelineHudActions.LowRange : 0;

            value = vehicle.RearSteer;
            actions |= UiWidgets.Checkbox(UiText.Label(TextId.HudRearSteer), ref value, fitted.RearSteer != null, vehicle.RearSteerSuspended ? PendingU32 : 0u)
                ? DrivelineHudActions.RearSteer : 0;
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
}
