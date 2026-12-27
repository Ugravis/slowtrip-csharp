namespace Slowtrip.Vehicles.Simulation;

/// <summary>Starting the engine: the starter turns it for a moment, longer on a heavy vehicle, then it catches or gives up.</summary>
public sealed partial class Vehicle
{
    private const float ShortestIgnition = 0.6f; // s, at LightMass and below...
    private const float LongestIgnition = 2f; // ...and at HeavyMass and above.
    private const float LightMass = 1300f; // kg
    private const float HeavyMass = 21500f;
    private const float GiveUpAt = 0.6f; // Share of the ignition where an engine that cannot run gets stuck...
    private const float StuckTime = 1.5f; // s, ...at least this long, and while the driver insists.
    private const float CrankRpm = 0.25f; // Engine speed on the starter, share of idle...
    private const float CatchRpm = 1.35f; // ...and as it catches, before it settles down to idle.

    private float _crankTime;
    private bool _pedalDown; // At the last step.

    /// <summary>The starter is turning the engine, which does not run yet.</summary>
    public bool Cranking { get; private set; }

    /// <summary>Seconds since the starter engaged; keeps its last value once it stops.</summary>
    public float IgnitionTime => _crankTime;

    /// <summary>How long the starter turns before the engine catches, s: from the empty mass, evenly over its orders of magnitude.</summary>
    public float IgnitionDuration
    {
        get
        {
            var heavy = MathF.Log(Definition.Mass / LightMass) / MathF.Log(HeavyMass / LightMass);
            return float.Lerp(ShortestIgnition, LongestIgnition, Math.Clamp(heavy, 0f, 1f));
        }
    }

    /// <summary>How far the ignition is, 0..1. Stops part of the way when the engine cannot run.</summary>
    public float IgnitionProgress => Math.Clamp(_crankTime / IgnitionDuration, 0f, CanRun ? 1f : GiveUpAt);

    /// <summary>The starter turns an engine that will not catch (see <see cref="CanRun"/>).</summary>
    public bool IgnitionStuck => Cranking && !CanRun && _crankTime >= GiveUpAt * IgnitionDuration;

    /// <summary>The engine can run: neither broken nor out of fuel.</summary>
    public bool CanRun => Definition.HasEngine && !FuelEmpty && !EngineBroken;

    /// <summary>The driver's switch: engages the starter, or stops the engine or the starter. Pressing a pedal engages it too.</summary>
    public void ToggleIgnition()
    {
        if (!Definition.HasEngine)
        {
            return;
        }

        if (EngineRunning || Cranking)
        {
            Cranking = false;
            StopEngine();
            Body.Wake();
            return;
        }

        if (StrappedTo == null)
        {
            Crank();
        }
    }

    private void Crank()
    {
        Cranking = true;
        Stalled = false;
        _crankTime = 0f;
    }

    /// <summary>Turns the starter. Also for a sleeping vehicle: it is parked when started.</summary>
    private void UpdateIgnition(float dt)
    {
        // Only as the pedal goes down: held, it neither undoes a stop nor insists on a dead engine.
        // Nor does one held to shift a dropped vehicle.
        var pedal = _controls.Drive != 0f || (_controls.Swing != 0f && Turret is { Working: true });
        if (pedal && !_pedalDown && !Dropping && !Frozen && !EngineRunning && !Cranking)
        {
            Crank();
        }

        _pedalDown = pedal;
        if (!Cranking)
        {
            return;
        }

        _crankTime += dt;
        _powertrain.EngineRpm = CrankRpm * Definition.Powertrain.IdleRpm;
        if (IgnitionStuck)
        {
            Cranking = Controls.Ignition || _crankTime < (GiveUpAt * IgnitionDuration) + StuckTime;
        }
        else if (IgnitionProgress >= 1f)
        {
            StartEngine();
            _powertrain.EngineRpm = CatchRpm * Definition.Powertrain.IdleRpm;
        }
    }

    private void StartEngine()
    {
        Cranking = false;
        Stalled = false;
        _powertrain.Running = true;
        _powertrain.Gear = Powertrain.GearFor(Definition.Powertrain, MathF.Max(ForwardSpeed, 0f) / _driveRadius, TransferRatio, TopGear); // It may be rolling.
        _powertrain.ShiftTimer = 0f;
        _powertrain.EngineRpm = Definition.Powertrain.IdleRpm;
        Body.Wake();
    }
}
