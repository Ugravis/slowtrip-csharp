using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>Cranks and gears of a bipedals.</summary>
public struct PedalState
{
    /// <summary>Of the cranks, radians, growing forwards; kept within a turn or so.</summary>
    public float Angle;

    /// <summary>Turning speed of the cranks, rad/s; 0 while freewheeling.</summary>
    public float Speed;

    /// <summary>Index in <see cref="PedalDefinition.Gears"/>.</summary>
    public int Gear;

    /// <summary>Until the next shift, s.</summary>
    public float ShiftTimer;

    /// <summary>Of the cranks on their way to where the legs rest, rad/s: it drives nothing. See <see cref="PedalDrive.Rest"/>.</summary>
    public float RestSpeed;
}

/// <summary>
/// The rider's legs: a torque on the cranks, limited by strength when they turn slowly and by power when they turn fast, a freewheel, and
/// gears that shift by themselves to keep a comfortable cadence. Allocation-free.
/// </summary>
public static class PedalDrive
{
    public const float ShiftUpRpm = 92f;
    public const float ShiftDownRpm = 66f;

    private const float RpmToRad = MathF.PI / 30f;
    private const float FadeFromRpm = 110f; // Legs give less and less from there...
    private const float SpunOutRpm = 140f; // ...to nothing.
    private const float ShiftTime = 0.3f; // s between two shifts.
    private const float Efficiency = 0.96f;
    private const float SpinUp = 25f; // rad/s² of cranks catching up with the wheel, or stopping.
    private const float RestEase = 12f; // 1/s: cranks slow down as they get to where the legs rest...
    private const float RestPush = 200f; // ...starting smoothly, rad/s².
    private const float RestSlack = 0.05f; // rad

    /// <summary>One step. Returns the torque at the rear wheel, N·m.</summary>
    /// <param name="effort">0 (legs still) to 1.</param>
    /// <param name="wheelSpeed">Of the rear wheel, rad/s.</param>
    public static float Step(ref PedalState s, PedalDefinition pedals, float effort, bool sprint, float wheelSpeed, float dt)
    {
        var turning = MathF.Max(wheelSpeed, 0f);
        s.ShiftTimer = MathF.Max(s.ShiftTimer - dt, 0f);
        if (s.ShiftTimer <= 0f)
        {
            var rpm = turning / pedals.Gears[s.Gear] / RpmToRad;
            var step = rpm > ShiftUpRpm && s.Gear < pedals.Gears.Length - 1 ? 1 : rpm < ShiftDownRpm && s.Gear > 0 ? -1 : 0;
            s.Gear += step;
            s.ShiftTimer = step != 0 ? ShiftTime : 0f;
        }

        if (effort > 0f)
        {
            (s.Speed, s.RestSpeed) = (MathF.Max(s.Speed + s.RestSpeed, 0f), 0f);
        }

        var ratio = pedals.Gears[s.Gear];
        var engaged = turning / ratio;
        var wanted = effort > 0f ? engaged : 0f;
        s.Speed += Math.Clamp(wanted - s.Speed, -SpinUp * dt, SpinUp * dt);
        s.Angle += s.Speed * dt;
        if (effort <= 0f)
        {
            return 0f;
        }

        var power = sprint ? pedals.SprintPower : pedals.Power;
        var strength = sprint ? pedals.CrankTorque * 1.3f : pedals.CrankTorque;
        var fade = Math.Clamp((SpunOutRpm - (engaged / RpmToRad)) / (SpunOutRpm - FadeFromRpm), 0f, 1f);
        return effort * fade * MathF.Min(strength, power / MathF.Max(engaged, 0.1f)) * Efficiency / ratio;
    }

    /// <summary>One step off the pedals: brings the cranks to an angle. The freewheel lets them go backwards, or forwards no faster than the wheel: whichever is sooner.</summary>
    /// <param name="target">radians.</param>
    /// <param name="rate">rad/s, at most.</param>
    /// <param name="wheelSpeed"><inheritdoc cref="Step" path="/param[@name='wheelSpeed']"/></param>
    public static void Rest(ref PedalState s, PedalDefinition pedals, float target, float rate, float wheelSpeed, float dt)
    {
        (s.Speed, s.RestSpeed) = (0f, s.RestSpeed + s.Speed);
        var free = MathF.Max(wheelSpeed, 0f) / pedals.Gears[s.Gear];
        var way = MathF.IEEERemainder(target - s.Angle, MathF.Tau);
        way -= way > RestSlack && way * rate > (MathF.Tau - way) * free ? MathF.Tau : 0f;
        var wanted = Math.Clamp(way * RestEase, -rate, MathF.Min(rate, free));
        s.RestSpeed += Math.Clamp(wanted - s.RestSpeed, -RestPush * dt, RestPush * dt);
        s.Angle += s.RestSpeed * dt;
    }
}
