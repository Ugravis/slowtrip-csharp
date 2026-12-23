using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Refueling;

/// <summary>What a fuel pump does to vehicles near it. Never runs out. Allocation-free.</summary>
public static class FuelPump
{
    /// <summary>Litres per second, five times a real pump (40 L/min): 15 s for a 50 L car.</summary>
    public const float Flow = 5f * 40f / 60f;

    /// <summary>Seconds to fill the largest tanks: they get a higher flow.</summary>
    public const float LongestFill = 20f;

    /// <summary>Litres per second into a vehicle holding <paramref name="capacity"/> litres.</summary>
    public static float FlowInto(float capacity) => MathF.Max(Flow, capacity / LongestFill);

    /// <summary>One step of filling. Makes up for what a running engine burns meanwhile.</summary>
    public static void Fill(Vehicle vehicle, float dt) =>
        vehicle.AddFuel((FlowInto(vehicle.Definition.Fuel.Capacity) + (vehicle.FuelRate / 60f)) * dt);
}
