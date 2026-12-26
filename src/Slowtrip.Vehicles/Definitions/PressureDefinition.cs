using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>Pressures a tire takes, bar: its range, and one for each kind of ground. The defaults are those of a car.</summary>
public sealed record PressureDefinition
{
    public float Min { get; set; } = TirePressure.Min;

    public float Max { get; set; } = TirePressure.Max;

    /// <summary>The reference: every other value of the <see cref="TireDefinition"/> is given at this pressure.</summary>
    public float Road { get; set; } = TirePressure.Reference;

    public float Gravel { get; set; } = 1.8f;

    public float Mud { get; set; } = 1.3f;

    public float Rock { get; set; } = 1.1f;

    public float Sand { get; set; } = 0.9f;

    public float Of(TirePressurePreset preset) => preset switch
    {
        TirePressurePreset.Gravel => Gravel,
        TirePressurePreset.Mud => Mud,
        TirePressurePreset.Rock => Rock,
        TirePressurePreset.Sand => Sand,
        _ => Road,
    };

    /// <summary>0 from the road pressure up, 1 at the lowest.</summary>
    public float Softness(float pressure) => Math.Clamp((Road - pressure) / (Road - Min), 0f, 1f);
}
