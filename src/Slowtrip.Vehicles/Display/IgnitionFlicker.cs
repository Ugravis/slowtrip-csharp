using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Display;

/// <summary>
/// The crackle of everything that lights up while the starter turns: one function of the ignition, so the engine and
/// the HUD flicker together. Deterministic, allocation-free.
/// </summary>
public static class IgnitionFlicker
{
    private const float ChangesPerSecond = 30f;

    /// <summary>Light of <paramref name="vehicle"/>'s ignition now, 0 (off) to 1. At its wildest while stuck.</summary>
    public static float Level(Vehicle vehicle) => At(vehicle.IgnitionStuck ? 1f : vehicle.IgnitionProgress, vehicle.IgnitionTime);

    /// <summary>
    /// Light at <paramref name="progress"/> (0..1) of the ignition, <paramref name="time"/> seconds into it: brighter and
    /// brighter, with cuts more frequent and deeper towards the end.
    /// </summary>
    public static float At(float progress, float time)
    {
        var steady = float.Lerp(0.45f, 1f, progress);
        var hash = Hash((uint)(time * ChangesPerSecond));
        var cut = (hash & 0xFFFF) / 65535f < float.Lerp(0.2f, 0.55f, progress);
        var depth = float.Lerp(0.25f, 0.95f, progress) * float.Lerp(0.6f, 1f, (hash >> 16) / 65535f);
        return cut ? steady * (1f - depth) : steady;
    }

    private static uint Hash(uint x)
    {
        x = (x ^ 0x9E3779B9u) * 0x85EBCA6Bu;
        x = (x ^ (x >> 13)) * 0xC2B2AE35u;
        return x ^ (x >> 16);
    }
}
