using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>Engine and automatic gearbox state.</summary>
public struct PowertrainState
{
    public const int Reverse = -1;
    public const int Neutral = 0;

    public bool Running;

    /// <summary>-1 reverse, 0 neutral, 1..n forward.</summary>
    public int Gear;

    public float EngineRpm;

    /// <summary>Seconds left in the current shift (torque reduced meanwhile).</summary>
    public float ShiftTimer;

    /// <summary>Engine torque delivered, as a fraction of its peak (0..1): 0 off the throttle, in neutral or stopped.</summary>
    public float Load;
}

/// <summary>
/// Engine with a torque curve, torque converter and automatic gearbox. Output is the total drive
/// torque at the wheels; differentials split it. Allocation-free.
/// </summary>
public static class Powertrain
{
    private const float RadPerSecToRpm = 60f / (2f * MathF.PI);
    private const float ShiftDuration = 0.35f;
    private const float ShiftTorqueFactor = 0.3f;
    private const float ConverterCouplingRatio = 0.85f; // Speed ratio where multiplication ends.

    /// <summary>
    /// Gear ratio times transfer case ratio (<paramref name="transferRatio"/>: 1 in high range) times
    /// final drive, signed (negative in reverse); 0 in neutral.
    /// </summary>
    public static float TotalRatio(in PowertrainState s, PowertrainDefinition d, float transferRatio) => s.Gear switch
    {
        PowertrainState.Neutral => 0f,
        PowertrainState.Reverse => -d.ReverseGear * d.FinalDrive * transferRatio,
        _ => d.Gears[s.Gear - 1] * d.FinalDrive * transferRatio,
    };

    /// <summary>
    /// Advances the engine by <paramref name="dt"/>. <paramref name="wheelOmega"/>: mean spin of the
    /// driven wheels; <paramref name="transferRatio"/>: transfer case ratio, 1 in high range;
    /// <paramref name="topGear"/>: highest forward gear allowed (drops to it at once). Returns the total wheel torque; <paramref name="reflectedInertia"/> is the engine
    /// inertia seen at the wheels (all driven wheels together).
    /// </summary>
    public static float Step(ref PowertrainState s, PowertrainDefinition d, float throttle, float wheelOmega, float transferRatio, int topGear, float dt, out float reflectedInertia)
    {
        reflectedInertia = 0f;
        s.Load = 0f;
        if (!s.Running)
        {
            s.EngineRpm = MathF.Max(0f, s.EngineRpm - (dt * 1500f));
            return 0f;
        }

        topGear = Math.Clamp(topGear, 1, d.Gears.Length);
        s.Gear = Math.Min(s.Gear, topGear);
        var ratio = TotalRatio(s, d, transferRatio);
        var drivelineRpm = wheelOmega * ratio * RadPerSecToRpm; // Positive when the wheels turn the gear's way.
        AutoShift(ref s, d, throttle, drivelineRpm, topGear, dt);
        ratio = TotalRatio(s, d, transferRatio);
        drivelineRpm = wheelOmega * ratio * RadPerSecToRpm;

        // Converter: the engine revs freely up to stall speed, or is dragged by the wheels above it.
        var freeRpm = d.IdleRpm + (throttle * (d.StallRpm - d.IdleRpm));
        var targetRpm = Math.Clamp(MathF.Max(freeRpm, drivelineRpm), d.IdleRpm, d.MaxRpm * 1.05f);
        s.EngineRpm += (targetRpm - s.EngineRpm) * MathF.Min(1f, dt * 6f);
        if (ratio == 0f)
        {
            return 0f;
        }

        var speedRatio = Math.Clamp(drivelineRpm / MathF.Max(s.EngineRpm, 1f), 0f, 1f);
        var multiplication = Lerp(d.ConverterStallRatio, 1f, MathF.Min(speedRatio / ConverterCouplingRatio, 1f));

        // Throttle torque goes through the converter; overrun drag (converter locked, engine dragged by
        // the wheels) fades in as the throttle closes, so lifting off has no step. Near idle there is
        // neither drag nor creep: off the throttle, the vehicle does not pull.
        var engineTorque = throttle > 0f && s.EngineRpm < d.MaxRpm ? throttle * d.MaxTorque * TorqueCurve(s.EngineRpm, d) : 0f;
        var drag = drivelineRpm > d.IdleRpm * 1.3f ? (1f - throttle) * EngineBraking(drivelineRpm, d) : 0f;
        if (s.ShiftTimer > 0f)
        {
            engineTorque *= ShiftTorqueFactor;
            drag *= ShiftTorqueFactor;
        }

        s.Load = engineTorque / d.MaxTorque;
        reflectedInertia = speedRatio > 0.5f ? d.EngineInertia * ratio * ratio : 0f;
        return ((engineTorque * multiplication) - drag) * ratio * d.Efficiency;
    }

    /// <summary>Normalized torque (0..1) at <paramref name="rpm"/>: rises from idle, plateau, falls to the limiter.</summary>
    public static float TorqueCurve(float rpm, PowertrainDefinition d)
    {
        var plateauEnd = d.PeakTorqueRpm + ((d.MaxRpm - d.PeakTorqueRpm) * 0.45f);
        if (rpm < d.PeakTorqueRpm)
        {
            return Lerp(0.55f, 1f, Math.Clamp((rpm - d.IdleRpm) / (d.PeakTorqueRpm - d.IdleRpm), 0f, 1f));
        }

        return rpm < plateauEnd ? 1f : Lerp(1f, 0.7f, Math.Clamp((rpm - plateauEnd) / (d.MaxRpm - plateauEnd), 0f, 1f));
    }

    private static float EngineBraking(float rpm, PowertrainDefinition d) =>
        d.MaxTorque * (0.04f + (0.1f * MathF.Min(rpm / d.MaxRpm, 1.2f)));

    private static void AutoShift(ref PowertrainState s, PowertrainDefinition d, float throttle, float drivelineRpm, int topGear, float dt)
    {
        if (s.ShiftTimer > 0f)
        {
            s.ShiftTimer -= dt;
            return;
        }

        if (s.Gear < 1)
        {
            return;
        }

        // Early, gentle upshifts at light throttle; full rev range at full throttle.
        var upRpm = Lerp(d.IdleRpm + ((d.ShiftUpRpm - d.IdleRpm) * 0.65f), d.ShiftUpRpm, throttle);
        if (s.Gear < topGear && drivelineRpm > upRpm)
        {
            s.Gear++;
            s.ShiftTimer = ShiftDuration;
        }
        else if (s.Gear > 1 && drivelineRpm < d.ShiftDownRpm
            && drivelineRpm * d.Gears[s.Gear - 2] / d.Gears[s.Gear - 1] < upRpm * 0.9f)
        {
            // Only when the lower gear lands well below the upshift point: no hunting.
            s.Gear--;
            s.ShiftTimer = ShiftDuration;
        }
    }

    private static float Lerp(float a, float b, float t) => a + ((b - a) * t);
}
