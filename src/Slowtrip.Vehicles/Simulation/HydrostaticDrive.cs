using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// Engine, pump and two motors. The engine holds its working speed whatever the vehicle's; the pump's stroke sets the speed of the belts, the
/// pressure and the engine's power their push. Closing the stroke brakes. Shares <see cref="PowertrainState"/> with <see cref="Powertrain"/>. Allocation-free.
/// </summary>
public static class HydrostaticDrive
{
    private const float EngineResponse = 3f; // 1/s.
    private const float EngineFall = 1500f; // rpm/s, stopped.
    private const float ClosingRate = 1.6f; // The stroke closes this many times faster than it opens.
    private const float LoadDroop = 0.08f; // Share of its speed the engine loses at full load.
    private const float PumpLoad = 0.12f; // Share of the engine's torque the pumps take at full revs, whatever the vehicle does.
    private const float LeastSpeed = 0.1f; // m/s, for the push the power allows.

    /// <summary>Fastest the belts go, m/s.</summary>
    /// <param name="radius">Of the sprocket.</param>
    public static float TopSpeed(PowertrainDefinition d, float range, float radius) =>
        d.MaxRpm * (MathF.Tau / 60f) / (d.Gears[0] * d.FinalDrive * range) * radius;

    /// <summary>Moves the engine towards the speed that <paramref name="work"/>, 0..1, asks for, and the stroke towards <paramref name="asked"/>, -1..1.</summary>
    public static void Step(ref PowertrainState s, ref float stroke, PowertrainDefinition d, float asked, float work, float dt)
    {
        s.ShiftTimer = 0f;
        s.Launching = s.FuelCut = false;
        if (!s.Running)
        {
            s.EngineRpm = MathF.Max(0f, s.EngineRpm - (dt * EngineFall));
            s.Load = 0f;
            stroke = 0f;
            return;
        }

        var hydrostatic = d.Hydrostatic!;
        var target = d.IdleRpm + (((d.MaxRpm * hydrostatic.WorkRpm) - d.IdleRpm) * MathF.Min(work, 1f));
        target *= 1f - (LoadDroop * MathF.Min(s.Load, 1f) * work);
        s.EngineRpm += (target - s.EngineRpm) * MathF.Min(1f, dt * EngineResponse);
        var opening = MathF.Abs(asked) > MathF.Abs(stroke) && asked * stroke >= 0f;
        var rate = dt / hydrostatic.StrokeTime * (opening ? 1f : ClosingRate);
        stroke += Math.Clamp(asked - stroke, -rate, rate);
    }

    /// <summary>Most the two belts take from the engine, W: past it, the pump gives way rather than stall it.</summary>
    public static float Power(in PowertrainState s, PowertrainDefinition d) =>
        (1f - s.PowerLoss) * d.MaxTorque * Powertrain.TorqueCurve(s.EngineRpm, d) * s.EngineRpm * (MathF.Tau / 60f) * d.Efficiency;

    /// <summary>
    /// Most one motor pushes its belt, N: all the pressure gives to hold it back, the engine's power too to drive it. <paramref name="total"/>:
    /// how fast both belts run, one way or the other, m/s.
    /// </summary>
    public static float MostPush(PowertrainDefinition d, float range, float mostRange, float power, float speed, float target, float total)
    {
        var pressure = d.Hydrostatic!.Pull * 0.5f * range / mostRange;
        var braking = speed * (target - speed) < 0f;
        return braking ? pressure : MathF.Min(pressure, power / MathF.Max(total, LeastSpeed));
    }

    /// <summary>After the step: what the belts really took, as a share of the engine's peak torque.</summary>
    /// <param name="besides">What else the engine turns, as the same share.</param>
    public static void Measure(ref PowertrainState s, PowertrainDefinition d, float power, float besides = 0f)
    {
        var pumps = d.Hydrostatic != null ? PumpLoad * Math.Clamp((s.EngineRpm - d.IdleRpm) / (d.MaxRpm - d.IdleRpm), 0f, 1f) : 0f;
        s.Load = s.Running ? Math.Clamp(LoadOf(s, d, power) + pumps + besides, 0f, 1f) : 0f;
    }

    /// <summary>What it takes from the engine to give the belts <paramref name="power"/>, as a share of its peak torque.</summary>
    public static float LoadOf(in PowertrainState s, PowertrainDefinition d, float power) =>
        power / (d.Efficiency * MathF.Max(s.EngineRpm, d.IdleRpm) * (MathF.Tau / 60f) * d.MaxTorque);
}
