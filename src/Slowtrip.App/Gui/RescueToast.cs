using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles;

namespace Slowtrip.App.Gui;

/// <summary><see cref="Toast"/> that says the driven vehicle was brought back onto the map. Allocation-free.</summary>
public sealed class RescueToast
{
    private const float Time = 3f; // s

    private VehicleFleet? _fleet; // The one watched.
    private int _seen; // Its DriverRescues.
    private float _left;

    /// <summary>True once for each rescue of the driver, whose toast starts then.</summary>
    public bool Notice(VehicleFleet fleet)
    {
        var rescued = fleet == _fleet && fleet.DriverRescues != _seen;
        _left = rescued ? Time : fleet == _fleet ? _left : 0f;
        (_fleet, _seen) = (fleet, fleet.DriverRescues);
        return rescued;
    }

    /// <param name="top">Top of the toast, screen pixels.</param>
    /// <returns>Bottom of the toast; <paramref name="top"/> without one.</returns>
    public float Draw(float top)
    {
        _left = MathF.Max(_left - ImGui.GetIO().DeltaTime, 0f);
        return _left <= 0f ? top : Toast.Draw(LucideIcons.RotateCcw, UiText.Text(TextId.NoticeRescued), DamageNotice.RepairU32, DamageNotice.RepairEdgeU32, top, _left, Time);
    }
}
