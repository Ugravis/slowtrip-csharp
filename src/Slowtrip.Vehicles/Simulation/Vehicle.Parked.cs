namespace Slowtrip.Vehicles.Simulation;

/// <summary>Whether the vehicle still stands as its last reset left it, so that the next one has nothing to move.</summary>
public sealed partial class Vehicle
{
    private enum ParkedState
    {
        /// <summary>Created or reset, not at rest yet.</summary>
        Settling,

        /// <summary>At rest since, and never disturbed.</summary>
        Untouched,

        /// <summary>Driven, moved, or woken by something.</summary>
        Disturbed,
    }

    private ParkedState _parked;
    private int _parkedCargo; // Version of its goods once settled.

    /// <summary>
    /// At rest where <see cref="ResetState"/> (or its creation) put it, and nothing has touched it since: resetting it again
    /// would only make it settle once more, to the same pose.
    /// </summary>
    internal bool IsUntouched =>
        _parked == ParkedState.Untouched && AtRest && StrappedTo == null && _loads.Count == 0 && Trailer == null && TowedBy == null && TowBar == null
        && Cargo.Contents.Version == _parkedCargo && _damage == 0f && TirePressure == _tirePressureTarget
        && (_deck == null || (Ramps == RampState.Stowed && !NeckRampsFolded));

    /// <summary>The reset of an <see cref="IsUntouched"/> vehicle: what can be used without waking it.</summary>
    internal void ResetFittings()
    {
        Interior?.Reset();
        HeadlightsOn = false;
        ResetBeacon();
    }

    /// <summary>Once per step, with the count of rest snapshots up to date.</summary>
    private void WatchParked()
    {
        if (_parked == ParkedState.Settling && AtRest)
        {
            _parked = ParkedState.Untouched;
            _parkedCargo = Cargo.Contents.Version;
        }
        else if (_parked == ParkedState.Untouched && Body.IsActive)
        {
            _parked = ParkedState.Disturbed;
        }
    }
}
