namespace Slowtrip.App.Localization;

/// <summary>Key of every UI string; the texts live in Assets/Locales/&lt;code&gt;.json, one entry per name.</summary>
public enum TextId
{
    /// <summary>Name of the language, in that language: shown in the language selector.</summary>
    LanguageName,

    DevPanelTitle,

    SectionInterface,
    Language,

    SectionView,
    ViewMode,
    ViewNormal,
    ViewBiomes,
    ViewAltitude,
    ViewSlope,
    ContourLines,
    ContourInterval,
    MajorContourEvery,
    ContoursEvery,
    ThickEvery,

    SectionMap,
    MapLayout,
    Chunks,
    Cells,
    MapSize,
    Cell,
    Seed,
    GeneratedIn,
    AutoRegenerate,
    Random,
    RandomSeed,
    Defaults,
    Regenerate,

    SectionRelief,
    MountainRelief,
    DetailWavelength,
    DetailOctaves,
    GridJitter,

    SectionBiomes,
    RegionSize,
    Warp,
    BlendWidth,
    SectionThresholds,
    ThresholdHills,
    ThresholdMountains,
    ThresholdLakes,
    SectionHeights,
    WaterLevel,
    PlainsHeight,
    PlainsRelief,
    HillsHeight,
    HillsRelief,
    MountainsFoot,
    LakeDepth,
    BankWidth,
    TreeLine,
    FlatGroundBonus,
    SnowLine,

    BiomePlains,
    BiomeHills,
    BiomeMountains,
    BiomeLake,

    SectionDebug,
    ShowChunks,
    ShowColliders,
    ShowTerrainColliders,
    ShowCenterOfMass,

    SectionCamera,
    CameraSpeed,
    Ground,
    Biome,

    QuickMap,
    QuickCamera,
    CameraPlayer,
    CameraFly,
    CameraMap,
    InteractDrive,
    FitMap,
    MapWorld,
    MapLab,

    ChunksMap,
    ChunksOf,
    OutsideMap,
    Chunk,
    Version,
    AboveGround,

    // Vehicle names: keyed by VehicleDefinition.NameKey.
    VehiclePickupIfs,
    VehiclePickupSolid,

    HudEngine,
    HudHandbrake,
    HudHeadlights,
}
