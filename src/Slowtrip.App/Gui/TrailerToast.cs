using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>
/// <see cref="Toast"/> while a trailer is attached or detached, neither being instant: its bottom edge fills up, then it says it is
/// done for a moment. Nothing more when it is given up. Allocation-free.
/// </summary>
public sealed class TrailerToast
{
    private const float DoneTime = 1f; // s it stays once done.

    private Vehicle? _vehicle; // Whose trailer it follows.
    private bool _working;
    private bool _attached; // What was done, while it says so.
    private float _left; // Seconds it stays, once done.

    /// <param name="top">Top of the toast, screen pixels.</param>
    /// <returns>Bottom of the toast; <paramref name="top"/> without one.</returns>
    public float Draw(VehicleFleet fleet, float top)
    {
        var vehicle = fleet.Active;
        var attaching = fleet.AttachingTrailer;
        var detaching = fleet.DetachingTrailer;
        if (_vehicle != vehicle)
        {
            _vehicle = vehicle;
            _working = false;
            _left = 0f;
        }

        if (attaching || detaching)
        {
            _working = true;
            _attached = attaching;
            _left = 0f;
            return Draw(attaching ? TextId.TrailerAttaching : TextId.TrailerDetaching, top, fleet.TrailerProgress, 1f);
        }

        _left = _working && _attached == (vehicle.Trailer != null) ? DoneTime : MathF.Max(_left - ImGui.GetIO().DeltaTime, 0f);
        _working = false;
        return _left <= 0f ? top : Draw(_attached ? TextId.TrailerAttached : TextId.TrailerDetached, top, 1f, _left / Toast.FadeTime);
    }

    private float Draw(TextId text, float top, float fill, float alpha) =>
        Toast.Draw(_attached ? LucideIcons.Link : LucideIcons.Unlink, UiText.Text(text), DamageNotice.RepairU32, DamageNotice.RepairEdgeU32, top, fill, 1f, alpha);
}
