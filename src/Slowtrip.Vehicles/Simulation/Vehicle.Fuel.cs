namespace Slowtrip.Vehicles.Simulation;

/// <summary>Fuel left, what the engine burns of it, and running dry.</summary>
public sealed partial class Vehicle
{
    private double _fuel; // Litres. Double: a step at idle burns less than a float resolves on a full tank.

    /// <summary>Fuel left, litres.</summary>
    public float Fuel => (float)_fuel;

    /// <summary>Fuel left, as a share of the capacity, 0..1.</summary>
    public float FuelLevel => (float)(_fuel / Definition.Fuel.Capacity);

    /// <summary>Out of fuel: the engine does not run, nor start.</summary>
    public bool FuelEmpty => _fuel <= 0.0;

    /// <summary>Consumption at the last step, litres per minute; 0 with the engine off.</summary>
    public float FuelRate { get; private set; }

    /// <summary>Sets the fuel left, litres, within the capacity.</summary>
    public void SetFuel(float litres) => _fuel = Math.Clamp(litres, 0f, Definition.Fuel.Capacity);

    /// <summary>Pours fuel in, up to the capacity. A stopped vehicle stays asleep.</summary>
    public void AddFuel(float litres) => _fuel = Math.Clamp(_fuel + litres, 0.0, Definition.Fuel.Capacity);

    /// <summary>Burns a step's worth. Also for a sleeping vehicle: its engine may be idling.</summary>
    private void BurnFuel(float dt)
    {
        if (!EngineRunning)
        {
            FuelRate = 0f;
            return;
        }

        var power = FuelConsumption.Power(Definition.Powertrain, EngineRpm, EngineLoad);
        var surcharge = FuelConsumption.Surcharge(FourWheelDrive, DiffLocked, LowRange, Definition.Tire.Pressure.Softness(TirePressure));
        FuelRate = FuelConsumption.Rate(Definition.Fuel, power, surcharge);
        _fuel = Math.Max(_fuel - (FuelRate * (double)dt / 60.0), 0.0);
        if (FuelEmpty)
        {
            StopEngine(); // The rest is as with any stopped engine: the pedals brake, nothing drives.
            FuelRate = 0f;
        }
    }
}
