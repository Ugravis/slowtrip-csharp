using Slowtrip.Render.Terrain;
using Slowtrip.Sim.Courses;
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

    public static TextId Station(StationId station) => station switch
    {
        StationId.MountainRoad => TextId.StationMountainRoad,
        StationId.SteppedRamp => TextId.StationSteppedRamp,
        StationId.ContinuousRamp => TextId.StationContinuousRamp,
        StationId.SideSlope => TextId.StationSideSlope,
        StationId.CrossAxle => TextId.StationCrossAxle,
        StationId.StepsAndStairs => TextId.StationStepsAndStairs,
        StationId.Ditches => TextId.StationDitches,
        StationId.LaneChange => TextId.StationLaneChange,
        StationId.Washboard => TextId.StationWashboard,
        StationId.RockGarden => TextId.StationRockGarden,
        StationId.ForestTrail => TextId.StationForestTrail,
        StationId.SpeedHumps => TextId.StationSpeedHumps,
        StationId.Jumps => TextId.StationJumps,
        StationId.RoughGround => TextId.StationRoughGround,
        StationId.HardGround => TextId.StationHardGround,
        StationId.SkidPad => TextId.StationSkidPad,
        _ => TextId.StationStraight,
    };
}
