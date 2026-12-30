using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>The rotating beacon: a switch that the driver flips, and that the vehicle flips when what calls for it starts or ends.</summary>
public sealed partial class Vehicle
{
    private bool _beaconCalled; // At the last step.

    /// <summary>Its switch. Stays as it is when the engine stops.</summary>
    public bool BeaconOn { get; private set; }

    /// <summary>It turns: switched on, with the engine running.</summary>
    public bool BeaconLit => BeaconOn && EngineRunning;

    /// <summary>Heavier than the road allows, trailer and loads included.</summary>
    public bool IsExceptionalConvoy => !IsTrailer && ConvoyMargin < 0f;

    /// <summary>What it may still take, trailer included, before it is an exceptional convoy, kg; negative once it is one. Of what drives, not of a trailer.</summary>
    public float ConvoyMargin => RoadLimits.MaxMass(Definition.Axles.Length, Trailer?.Definition.Axles.Length ?? 0) - TotalMass;

    /// <summary>The driver's switch; does nothing when not fitted.</summary>
    public void ToggleBeacon()
    {
        if (Definition.Lights.Beacon != null)
        {
            BeaconOn = !BeaconOn;
        }
    }

    private void ResetBeacon()
    {
        BeaconOn = _beaconCalled = false;
        UpdateBeacon();
    }

    /// <summary>Follows its trigger, only as that changes: in between, the driver has the last word.</summary>
    private void UpdateBeacon()
    {
        if (Definition.Lights.Beacon is not { } beacon)
        {
            return;
        }

        var called = beacon.Trigger switch
        {
            BeaconTrigger.WorkMode => Turret is { Working: true },
            BeaconTrigger.ExceptionalConvoy => IsExceptionalConvoy,
            _ => true,
        };
        if (called != _beaconCalled)
        {
            BeaconOn = _beaconCalled = called;
        }
    }
}
