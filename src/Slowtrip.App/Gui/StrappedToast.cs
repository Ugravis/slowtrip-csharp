using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary><see cref="Toast"/> that says why a strapped vehicle neither starts nor lets its parking brake go. Allocation-free.</summary>
public sealed class StrappedToast
{
    private const float Time = 2.5f; // s

    private Vehicle? _vehicle; // Who asked.
    private TextId _text;
    private float _left;

    /// <summary>The driver just asked for something it cannot do.</summary>
    public void Show(Vehicle vehicle, TextId text) => (_vehicle, _text, _left) = (vehicle, text, Time);

    /// <param name="top">Top of the toast, screen pixels.</param>
    /// <returns>Bottom of the toast; <paramref name="top"/> without one.</returns>
    public float Draw(Vehicle vehicle, float top)
    {
        _left = vehicle == _vehicle && vehicle.StrappedTo != null ? _left - ImGui.GetIO().DeltaTime : 0f;
        return _left <= 0f ? top : Toast.Draw(LucideIcons.TriangleAlert, UiText.Text(_text), DamageNotice.DamageU32, DamageNotice.DamageEdgeU32, top, _left, Time);
    }
}
