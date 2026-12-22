using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>Pressures the driver picks from, one per kind of ground.</summary>
public enum TirePressurePreset
{
    Road,
    Gravel,
    Mud,
    Rock,
    Sand,
}

/// <summary>
/// Inflation pressure and its effects on a tire, relative to <see cref="Reference"/> (road pressure,
/// at which every <see cref="TireDefinition"/> value is given). Pure arithmetic: allocation-free.
/// </summary>
public static class TirePressure
{
    public const float Min = 0.6f;
    public const float Max = 3.0f;
    public const float Reference = 2.4f;

    // Shares of TireDefinition.LowPressureGrip (given on rock) and LowPressureRolling (on hard ground).
    private const float HardGripShare = -0.25f;
    private const float SoilGripShare = 0.6f;
    private const float SandGripShare = 1.2f;
    private const float SoilRollingShare = 0.5f;
    private const float SandRollingShare = -0.12f;

    public static float PresetValue(TirePressurePreset preset) => preset switch
    {
        TirePressurePreset.Gravel => 1.8f,
        TirePressurePreset.Mud => 1.3f,
        TirePressurePreset.Rock => 1.1f,
        TirePressurePreset.Sand => 0.9f,
        _ => Reference,
    };

    /// <summary>Moves <paramref name="pressure"/> towards <paramref name="target"/> at the inflation system's rates.</summary>
    public static float Approach(float pressure, float target, TireDefinition tire, float dt) =>
        pressure > target
            ? MathF.Max(pressure - (tire.DeflateRate * dt), target)
            : MathF.Min(pressure + (tire.InflateRate * dt), target);

    /// <summary>
    /// Friction multiplier. Off the road a soft tire grips more (wider footprint, tread wrapped round the
    /// rock) and a hard one less; on hard ground road pressure is best: softer, the tread squirms.
    /// </summary>
    public static float GripFactor(TireDefinition tire, float pressure, SurfaceKind surface)
    {
        var share = surface switch
        {
            SurfaceKind.Hard => HardGripShare,
            SurfaceKind.Soil => SoilGripShare,
            SurfaceKind.Sand => SandGripShare,
            _ => 1f,
        };
        return 1f + Curve(pressure, tire.LowPressureGrip * share, tire.HighPressureGrip, squared: false);
    }

    /// <summary>Lateral stiffness multiplier: vaguer when soft, crisper when hard.</summary>
    public static float LateralFactor(TireDefinition tire, float pressure) =>
        1f + Curve(pressure, tire.LowPressureLateral, tire.HighPressureLateral, squared: false);

    /// <summary>
    /// Rolling resistance multiplier. On firm ground it climbs steeply as the tire softens (flexing
    /// carcass); on loose ground less so, and on sand a soft tire floats instead of digging in.
    /// </summary>
    public static float RollingFactor(TireDefinition tire, float pressure, SurfaceKind surface)
    {
        var share = surface switch
        {
            SurfaceKind.Soil => SoilRollingShare,
            SurfaceKind.Sand => SandRollingShare,
            _ => 1f,
        };
        return 1f + Curve(pressure, tire.LowPressureRolling * share, tire.HighPressureRolling, squared: true);
    }

    /// <summary>
    /// Vertical spring rate, N/m: the carcass share stays at any pressure, the air's share follows it.
    /// <paramref name="ratedStiffness"/> is the rate at the reference pressure.
    /// </summary>
    public static float Stiffness(TireDefinition tire, float ratedStiffness, float pressure) =>
        ratedStiffness * (tire.CarcassStiffness + ((1f - tire.CarcassStiffness) * MathF.Max(pressure, 0f) / Reference));

    /// <summary>0 at the reference pressure, <paramref name="low"/> at <see cref="Min"/>, <paramref name="high"/> at <see cref="Max"/>.</summary>
    private static float Curve(float pressure, float low, float high, bool squared)
    {
        if (pressure >= Reference)
        {
            return high * MathF.Min((pressure - Reference) / (Max - Reference), 1f);
        }

        var t = MathF.Min((Reference - pressure) / (Reference - Min), 1f);
        return low * (squared ? t * t : t);
    }
}
