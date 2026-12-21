using System.Numerics;

namespace Slowtrip.Render.Vehicles;

/// <summary>
/// Continuous colour ramp for a tire's load, relative to its share of the vehicle's weight: blue when
/// unloaded, green at the nominal load, then amber and red as it doubles. Shared by the wheels in the
/// scene and the HUD, so both read the same. Allocation-free.
/// </summary>
public static class WheelLoadColors
{
    private static readonly Vector3 Unloaded = new(0.26f, 0.52f, 0.96f);
    private static readonly Vector3 Hanging = new(0.55f, 0.56f, 0.58f); // Off the ground: suspension at full droop.
    private static readonly Vector3 Nominal = new(0.30f, 0.72f, 0.36f);
    private static readonly Vector3 Heavy = new(0.96f, 0.68f, 0.10f);
    private static readonly Vector3 Overloaded = new(0.86f, 0.16f, 0.15f);

    private const float HeavyRatio = 1.5f;
    private const float OverloadedRatio = 2.2f;

    /// <summary>
    /// Colour (linear 0..1 RGB) for <paramref name="load"/> against <paramref name="nominal"/>, both in N;
    /// grey when the wheel does not touch the ground.
    /// </summary>
    public static Vector3 Evaluate(float load, float nominal, bool inContact)
    {
        if (!inContact)
        {
            return Hanging;
        }

        var ratio = nominal > 0f ? MathF.Max(load, 0f) / nominal : 0f;
        if (ratio <= 1f)
        {
            return Vector3.Lerp(Unloaded, Nominal, ratio);
        }

        if (ratio <= HeavyRatio)
        {
            return Vector3.Lerp(Nominal, Heavy, (ratio - 1f) / (HeavyRatio - 1f));
        }

        return Vector3.Lerp(Heavy, Overloaded, MathF.Min((ratio - HeavyRatio) / (OverloadedRatio - HeavyRatio), 1f));
    }
}
