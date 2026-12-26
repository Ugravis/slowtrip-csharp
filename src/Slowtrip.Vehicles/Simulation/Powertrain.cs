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

    /// <summary>Share of the torque a damaged engine has lost, 0..1.</summary>
    public float PowerLoss;

    /// <summary>Extra torque asked for, as a share of the usual one (<see cref="BoostDefinition"/>): the load then goes past 1.</summary>
    public float Boost;

    /// <summary>The clutch has just closed on an engine revving above the driveline: its flywheel gives its extra spin to the wheels.</summary>
    public bool Launching;

    /// <summary>Clutch open, the rev limiter is cutting the fuel: the revs fall back before it lets them climb again.</summary>
    public bool FuelCut;

    /// <summary>Wheel torque that slope, drag and rolling take, N·m, smoothed: what a gear must beat to hold the speed.</summary>
    public float Resistance;

    internal float WheelTorque; // Of the last step, with the inertia it had to turn.
    internal float Inertia;
    internal float RoadOmega;
}

/// <summary>
/// Engine with a torque curve, torque converter and automatic gearbox. Output is the total drive
/// torque at the wheels; differentials split it. Allocation-free.
/// </summary>
public static class Powertrain
{
    private const float RadPerSecToRpm = 60f / (2f * MathF.PI);
    private const float EngineResponse = 6f; // 1/s, how fast the engine speed follows its target.
    private const float ShiftTorqueFactor = 0.3f;
    private const float FreeRevOvershoot = 1.1f; // Full throttle, clutch open: revs head past the limiter, which bounces them...
    private const float FuelCutAt = 0.97f; // ...between these shares of MaxRpm...
    private const float FuelBackAt = 0.87f;
    private const float FuelCutFall = 0.8f; // ...falling by this share of MaxRpm per second.
    private const float LimiterFade = 0.05f; // In gear, torque fades to nothing over this last share of MaxRpm: a hard cut would chatter.
    private const float RoadSlip = 1.1f; // Wheels turning up to this much faster than the road still count as gripping.
    private const float LaunchEndRpm = 50f; // Launch over once the engine is this close to its coupled speed.
    private const float ConverterCouplingRatio = 0.85f; // Speed ratio where multiplication ends.
    private const float DownshiftMargin = 0.9f; // Down only when the lower gear lands below this share of its upshift point: no hunting.
    private const float ResistanceResponse = 5f; // 1/s, smoothing of the estimated resistance.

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

    /// <summary>Lowest forward gear, up to <paramref name="topGear"/>, that does not rev past the upshift point at this wheel spin.</summary>
    public static int GearFor(PowertrainDefinition d, float roadOmega, float transferRatio, int topGear)
    {
        var gear = 1;
        while (gear < topGear && roadOmega * d.Gears[gear - 1] * d.FinalDrive * transferRatio * RadPerSecToRpm > d.ShiftUpRpm)
        {
            gear++;
        }

        return gear;
    }

    /// <summary>
    /// Advances the engine by <paramref name="dt"/>. <paramref name="wheelOmega"/>: mean spin of the
    /// driven wheels; <paramref name="roadOmega"/>: the spin they would have rolling without slip;
    /// <paramref name="loadInertia"/>: the vehicle's mass as an inertia at the wheels, kg·m²;
    /// <paramref name="transferRatio"/>: transfer case ratio, 1 in high range;
    /// <paramref name="topGear"/>: highest forward gear allowed (drops to it at once);
    /// <paramref name="clutchOpen"/>: the engine revs freely, up to the limiter, and drives nothing.
    /// Returns the total wheel torque; <paramref name="reflectedInertia"/> is the engine inertia seen at
    /// the wheels (all driven wheels together).
    /// </summary>
    public static float Step(ref PowertrainState s, PowertrainDefinition d, float throttle, float wheelOmega, float roadOmega, float loadInertia, float transferRatio, int topGear, bool clutchOpen, float dt, out float reflectedInertia)
    {
        reflectedInertia = 0f;
        s.Load = 0f;
        var resistance = s.WheelTorque - ((loadInertia + s.Inertia) * (roadOmega - s.RoadOmega) / dt);
        s.Resistance += (resistance - s.Resistance) * MathF.Min(1f, dt * ResistanceResponse);
        s.RoadOmega = roadOmega;
        if (!s.Running)
        {
            s.WheelTorque = 0f;
            s.Inertia = 0f;
            s.EngineRpm = MathF.Max(0f, s.EngineRpm - (dt * 1500f));
            s.Launching = false;
            s.FuelCut = false;
            return 0f;
        }

        topGear = Math.Clamp(topGear, 1, d.Gears.Length);
        s.Gear = Math.Min(s.Gear, topGear);
        var ratio = TotalRatio(s, d, transferRatio);
        var drivelineRpm = wheelOmega * ratio * RadPerSecToRpm; // Positive when the wheels turn the gear's way.
        AutoShift(ref s, d, throttle, drivelineRpm, roadOmega * ratio * RadPerSecToRpm, loadInertia, ratio, topGear, dt);
        s.WheelTorque = 0f;
        s.Inertia = 0f;
        ratio = TotalRatio(s, d, transferRatio);
        drivelineRpm = wheelOmega * ratio * RadPerSecToRpm;

        if (clutchOpen)
        {
            FreeRev(ref s, d, throttle, dt);
            s.Launching = true;
            return 0f;
        }

        s.FuelCut = false;

        // Converter: the engine revs freely up to stall speed, or is dragged by the wheels above it.
        var freeRpm = d.IdleRpm + (throttle * (d.StallRpm - d.IdleRpm));
        var targetRpm = Math.Clamp(MathF.Max(freeRpm, drivelineRpm), d.IdleRpm, d.MaxRpm * 1.05f);
        var rpmChange = (targetRpm - s.EngineRpm) * MathF.Min(1f, dt * EngineResponse);
        s.EngineRpm += rpmChange;
        s.Launching &= s.EngineRpm - targetRpm > LaunchEndRpm;
        if (ratio == 0f)
        {
            return 0f;
        }

        var speedRatio = Math.Clamp(drivelineRpm / MathF.Max(s.EngineRpm, 1f), 0f, 1f);
        var multiplication = Lerp(d.ConverterStallRatio, 1f, MathF.Min(speedRatio / ConverterCouplingRatio, 1f));

        // Throttle torque goes through the converter; overrun drag (converter locked, engine dragged by
        // the wheels) fades in as the throttle closes, so lifting off has no step. Near idle there is
        // neither drag nor creep: off the throttle, the vehicle does not pull.
        var limiter = Math.Clamp((d.MaxRpm - s.EngineRpm) / (LimiterFade * d.MaxRpm), 0f, 1f);
        var engineTorque = throttle * limiter * (1f - s.PowerLoss) * (1f + s.Boost) * d.MaxTorque * TorqueCurve(s.EngineRpm, d);
        var drag = drivelineRpm > d.IdleRpm * 1.3f ? (1f - throttle) * EngineBraking(drivelineRpm, d) : 0f;
        if (s.ShiftTimer > 0f)
        {
            engineTorque *= ShiftTorqueFactor;
            drag *= ShiftTorqueFactor;
        }

        s.Load = engineTorque / d.MaxTorque;
        var flywheel = s.Launching ? d.EngineInertia * -rpmChange / (RadPerSecToRpm * dt) : 0f;
        reflectedInertia = speedRatio > 0.5f ? d.EngineInertia * ratio * ratio : 0f;
        s.Inertia = reflectedInertia;
        s.WheelTorque = ((engineTorque * multiplication) + flywheel - drag) * ratio * d.Efficiency;
        return s.WheelTorque;
    }

    /// <summary>Clutch open: the engine only spins itself up (its load) and bounces off the rev limiter at full throttle.</summary>
    private static void FreeRev(ref PowertrainState s, PowertrainDefinition d, float throttle, float dt)
    {
        s.FuelCut = throttle > 0f && s.EngineRpm > (s.FuelCut ? FuelBackAt : FuelCutAt) * d.MaxRpm;
        if (s.FuelCut)
        {
            s.EngineRpm -= FuelCutFall * d.MaxRpm * dt;
            return;
        }

        var target = d.IdleRpm + (throttle * ((FreeRevOvershoot * d.MaxRpm) - d.IdleRpm));
        var change = (target - s.EngineRpm) * MathF.Min(1f, dt * EngineResponse);
        s.EngineRpm += change;
        if (throttle > 0f)
        {
            var torque = (d.EngineInertia * change / (RadPerSecToRpm * dt)) + EngineBraking(s.EngineRpm, d);
            s.Load = Math.Clamp(torque / d.MaxTorque, 0f, 1f);
        }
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

    private static void AutoShift(ref PowertrainState s, PowertrainDefinition d, float throttle, float drivelineRpm, float roadRpm, float loadInertia, float ratio, int topGear, float dt)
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

        // Early, gentle upshifts at light throttle; full rev range at full throttle. With the wheels
        // spinning, only once the road speed can hold the next gear: otherwise it would drop straight back.
        var upRpm = Lerp(d.IdleRpm + ((d.ShiftUpRpm - d.IdleRpm) * 0.65f), d.ShiftUpRpm, throttle);
        if (s.Gear < topGear && drivelineRpm > upRpm
            && (roadRpm * RoadSlip > upRpm || roadRpm * d.Gears[s.Gear] / d.Gears[s.Gear - 1] > d.ShiftDownRpm)
            && NextGearHolds(s, d, MathF.Min(drivelineRpm, roadRpm * RoadSlip), upRpm, loadInertia, ratio))
        {
            s.Gear++;
            s.ShiftTimer = d.ShiftDuration;
        }
        else if (s.Gear > 1 && drivelineRpm < d.ShiftDownRpm
            && drivelineRpm * d.Gears[s.Gear - 2] / d.Gears[s.Gear - 1] < upRpm * DownshiftMargin)
        {
            s.Gear--;
            s.ShiftTimer = d.ShiftDuration;
        }
    }

    /// <summary>
    /// After the speed lost while the torque is cut for the shift, the next gear would not drop straight back
    /// (see <see cref="AutoShift"/>) and can beat the resistance: up a steep slope, the gearbox stays where it pulls.
    /// </summary>
    private static bool NextGearHolds(in PowertrainState s, PowertrainDefinition d, float wheelRpm, float upRpm, float loadInertia, float ratio)
    {
        var step = d.Gears[s.Gear] / d.Gears[s.Gear - 1];
        ratio *= step;
        var rpm = wheelRpm * step;
        var pull = (1f - s.PowerLoss) * (1f + s.Boost) * d.MaxTorque * ratio * d.Efficiency;
        var missing = MathF.Max(0f, s.Resistance - (ShiftTorqueFactor * TorqueCurve(rpm, d) * pull));
        rpm -= missing * d.ShiftDuration / (loadInertia + (d.EngineInertia * ratio * ratio)) * ratio * RadPerSecToRpm;
        return (rpm > d.ShiftDownRpm || rpm / step > upRpm * DownshiftMargin) && TorqueCurve(rpm, d) * pull > s.Resistance;
    }

    private static float Lerp(float a, float b, float t) => a + ((b - a) * t);
}
