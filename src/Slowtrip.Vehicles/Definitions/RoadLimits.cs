namespace Slowtrip.Vehicles.Definitions;

/// <summary>
/// Heaviest a vehicle may be on the road without being an exceptional convoy, kg: French highway code, article R312-4,
/// after directive 96/53/EC. On five axles or more, 40 t across borders: these are the 44 t of transport within France.
/// </summary>
public static class RoadLimits
{
    /// <param name="axles">Of the vehicle that drives.</param>
    /// <param name="trailerAxles">Of its trailer; 0 without one.</param>
    public static float MaxMass(int axles, int trailerAxles) => trailerAxles > 0
        ? axles + trailerAxles > 4 ? 44000f : 38000f
        : axles switch
        {
            <= 2 => 19000f,
            3 => 26000f,
            _ => 32000f,
        };
}
