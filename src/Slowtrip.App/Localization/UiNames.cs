using Slowtrip.Render.Terrain;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.App.Localization;

/// <summary>Text keys of game enums shown in the UI: Sim and Render hold no display text.</summary>
public static class UiNames
{
    public static TextId Biome(Biome biome) => biome switch
    {
        Sim.Terrain.Biome.Plains => TextId.BiomePlains,
        Sim.Terrain.Biome.Hills => TextId.BiomeHills,
        Sim.Terrain.Biome.Mountains => TextId.BiomeMountains,
        _ => TextId.BiomeLake,
    };

    public static TextId ViewMode(TerrainViewMode mode) => mode switch
    {
        TerrainViewMode.Biomes => TextId.ViewBiomes,
        TerrainViewMode.Altitude => TextId.ViewAltitude,
        TerrainViewMode.Slope => TextId.ViewSlope,
        _ => TextId.ViewNormal,
    };
}
