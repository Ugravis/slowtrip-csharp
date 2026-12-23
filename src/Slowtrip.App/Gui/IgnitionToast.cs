using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>
/// <see cref="Toast"/> at the wheel while the starter turns: its bottom edge fills up, crackling with the engine
/// itself (<see cref="IgnitionFlicker"/>). Red for a broken engine, amber without fuel: it then stays, stuck, until the
/// starter lets go. Allocation-free.
/// </summary>
public sealed class IgnitionToast
{
    private const float StartedTime = 0.8f; // s it stays once the engine runs.
    private const float WeakestLight = 0.45f; // Of the edge as it crackles: it dims, and keeps its colour.

    private Vehicle? _vehicle; // Whose ignition it follows.
    private bool _wasCranking;
    private float _left; // Seconds it stays, the engine running.

    /// <param name="top">Top of the toast, screen pixels.</param>
    /// <returns>Bottom of the toast; <paramref name="top"/> without one.</returns>
    public float Draw(Vehicle vehicle, float top)
    {
        Follow(vehicle, ImGui.GetIO().DeltaTime);
        if (!vehicle.Cranking)
        {
            return _left <= 0f ? top
                : Toast.Draw(LucideIcons.Engine, UiText.Text(TextId.IgnitionStarted), DamageNotice.RepairU32, DamageNotice.RepairEdgeU32, top, 1f, 1f, _left / Toast.FadeTime);
        }

        var (color, edge) = vehicle.EngineBroken ? (DamageNotice.DamageU32, DamageNotice.DamageEdgeU32)
            : vehicle.FuelEmpty ? (DamageNotice.StalledU32, DamageNotice.StalledEdgeU32)
            : (DamageNotice.RepairU32, DamageNotice.RepairEdgeU32);
        var text = UiText.Text(!vehicle.IgnitionStuck ? TextId.IgnitionStarting
            : vehicle.EngineBroken ? TextId.HudEngineBroken
            : TextId.HudFuelEmpty);
        var progress = vehicle.IgnitionProgress;
        progress = progress * progress * (3f - (2f * progress)); // Ease in, ease out.
        var light = float.Lerp(WeakestLight, 1f, IgnitionFlicker.Level(vehicle));
        return Toast.Draw(LucideIcons.Engine, text, color, edge, top, progress, light, 1f);
    }

    /// <summary>Only an engine that just caught keeps it for a moment.</summary>
    private void Follow(Vehicle vehicle, float dt)
    {
        var caught = _vehicle == vehicle && _wasCranking && vehicle.EngineRunning;
        _left = caught ? StartedTime
            : _vehicle == vehicle && vehicle.EngineRunning ? MathF.Max(_left - dt, 0f)
            : 0f;
        _vehicle = vehicle;
        _wasCranking = vehicle.Cranking;
    }
}
