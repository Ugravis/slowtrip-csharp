using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// What an engine burns: its idle rate, plus fuel in proportion to the power it delivers. Speed, slopes, soft ground and
/// mass count through that power. The mechanical options engaged add a surcharge. Pure arithmetic: allocation-free.
/// </summary>
public static class FuelConsumption
{
    /// <summary>Fuel burns this many times faster than in the real engine, so that a tank is a matter of a play session.</summary>
    public const float Pace = 5f;

    // Surcharges, as shares of the consumption: they add up.
    public const float FourWheelDriveSurcharge = 0.35f;
    public const float DiffLockSurcharge = 0.25f;
    public const float LowRangeSurcharge = 0.30f;
    public const float SoftTiresSurcharge = 0.20f; // At the lowest pressure.

    /// <summary>Sum of the surcharges of the options engaged; that of the tires fades out linearly up to road pressure.</summary>
    public static float Surcharge(bool fourWheelDrive, bool diffLocked, bool lowRange, float tirePressure)
    {
        var softness = Math.Clamp((TirePressure.Reference - tirePressure) / (TirePressure.Reference - TirePressure.Min), 0f, 1f);
        return (fourWheelDrive ? FourWheelDriveSurcharge : 0f)
            + (diffLocked ? DiffLockSurcharge : 0f)
            + (lowRange ? LowRangeSurcharge : 0f)
            + (softness * SoftTiresSurcharge);
    }

    /// <summary>Crankshaft power, kW. <paramref name="load"/>: torque delivered, as a fraction of the peak.</summary>
    public static float Power(PowertrainDefinition engine, float rpm, float load) =>
        load * engine.MaxTorque * rpm * (MathF.Tau / 60f) / 1000f;

    /// <summary>
    /// Consumption of a running engine, litres per minute. None of <paramref name="surcharge"/> applies at idle; it comes
    /// in with the work, whole once that burns as much as idling does (a few kW).
    /// </summary>
    public static float Rate(FuelDefinition fuel, float power, float surcharge)
    {
        var work = MathF.Max(power, 0f) * fuel.PerKilowattHour;
        var working = MathF.Min(work / fuel.IdleRate, 1f);
        return (fuel.IdleRate + work) * (1f + (surcharge * working)) * (Pace / 60f);
    }
}
