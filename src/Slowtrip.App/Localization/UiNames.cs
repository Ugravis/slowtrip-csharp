using Slowtrip.App.Gui;
using Slowtrip.Render.Terrain;
using Slowtrip.Sim.Anchors;
using Slowtrip.Sim.Cargo;
using Slowtrip.Sim.Courses;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using LayerKind = Slowtrip.Vehicles.Display.BlueprintLayer;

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

    public static TextId Anchor(AnchorKind anchor) => anchor switch
    {
        AnchorKind.Bollard => TextId.AnchorBollard,
        AnchorKind.Rock => TextId.AnchorRock,
        AnchorKind.Stump => TextId.AnchorStump,
        _ => TextId.AnchorTree,
    };

    public static TextId Cargo(CargoKind kind) => kind switch
    {
        CargoKind.FoodCrate => TextId.CargoFoodCrate,
        CargoKind.WaterCan => TextId.CargoWaterCan,
        CargoKind.GasBottle => TextId.CargoGasBottle,
        CargoKind.Bedding => TextId.CargoBedding,
        CargoKind.Tent => TextId.CargoTent,
        CargoKind.Generator => TextId.CargoGenerator,
        CargoKind.SupplyPallet => TextId.CargoSupplyPallet,
        CargoKind.SpareParts => TextId.CargoSpareParts,
        CargoKind.RockSamples => TextId.CargoRockSamples,
        _ => TextId.CargoFuel,
    };

    public static TextId Hitch(HitchKind hitch) => hitch switch
    {
        HitchKind.Ball => TextId.HitchBall,
        HitchKind.Hook => TextId.HitchHook,
        HitchKind.Combined => TextId.HitchCombined,
        HitchKind.UnderslungHook => TextId.HitchUnderslungHook,
        HitchKind.Gooseneck => TextId.HitchGooseneck,
        HitchKind.LowFifthWheel => TextId.HitchLowFifthWheel,
        HitchKind.HighFifthWheel => TextId.HitchHighFifthWheel,
        HitchKind.StandardFifthWheel => TextId.HitchStandardFifthWheel,
        HitchKind.LowStandardFifthWheel => TextId.HitchLowStandardFifthWheel,
        _ => TextId.HitchStandardHighFifthWheel,
    };

    /// <summary>Named after the hitch made for it.</summary>
    public static TextId Coupling(CouplingKind coupling) => coupling switch
    {
        CouplingKind.Ball => TextId.HitchBall,
        CouplingKind.Hook or CouplingKind.LowDrawbar => TextId.HitchHook,
        CouplingKind.Gooseneck => TextId.HitchGooseneck,
        CouplingKind.LowKingpin => TextId.HitchLowFifthWheel,
        CouplingKind.StandardKingpin => TextId.HitchStandardFifthWheel,
        _ => TextId.HitchHighFifthWheel,
    };

    public static TextId Spring(SpringKind spring) => spring switch
    {
        SpringKind.Leaf => TextId.BlueprintLeaf,
        SpringKind.Air => TextId.BlueprintAir,
        SpringKind.RubberTorsion => TextId.BlueprintRubber,
        SpringKind.TorsionBar => TextId.BlueprintTorsionBar,
        _ => TextId.BlueprintCoil,
    };

    /// <summary>How the wheels of an axle are held; on tracks, also what holds them all.</summary>
    public static TextId Suspension(VehicleDefinition d, SuspensionKind kind) => kind switch
    {
        SuspensionKind.Independent => TextId.BlueprintIndependent,
        SuspensionKind.SolidAxle => TextId.BlueprintSolidAxle,
        SuspensionKind.FixedAxle => TextId.BlueprintFixedAxle,
        SuspensionKind.OscillatingAxle => TextId.BlueprintOscillatingAxle,
        SuspensionKind.WheelBogie => TextId.BlueprintWheelBogie,
        SuspensionKind.TrackBogie => TextId.BlueprintRockingBeam,
        SuspensionKind.Rigid => d.Tracks?.Frames != null ? TextId.BlueprintTrackFrames : TextId.BlueprintRigid,
        _ => TextId.BlueprintBogie,
    };

    public static TextId Steering(TrackSteering steering) => steering switch
    {
        TrackSteering.ClutchBrake => TextId.BlueprintClutchBrake,
        TrackSteering.Differential => TextId.BlueprintDoubleDifferential,
        _ => TextId.BlueprintCounterRotation,
    };

    public static TextId Material(TrackMaterial material) => material switch
    {
        TrackMaterial.Steel => TextId.BlueprintSteel,
        TrackMaterial.SteelPads => TextId.BlueprintSteelPads,
        _ => TextId.BlueprintRubberBelt,
    };

    public static TextId BlueprintLayer(LayerKind layer) => layer switch
    {
        LayerKind.Body => TextId.BlueprintLayerBody,
        LayerKind.Frame => TextId.BlueprintLayerFrame,
        LayerKind.Engine => TextId.BlueprintLayerEngine,
        LayerKind.Drivetrain => TextId.BlueprintLayerDrivetrain,
        LayerKind.RunningGear => TextId.BlueprintLayerRunningGear,
        LayerKind.Storage => TextId.BlueprintLayerStorage,
        LayerKind.Balance => TextId.BlueprintCenterOfMass,
        LayerKind.Furnishing => TextId.BlueprintFurnishing,
        _ => TextId.BlueprintLayerEquipment,
    };

    /// <summary>Of a part of <paramref name="d"/>: some have a name of their own on tracks.</summary>
    public static TextId BlueprintPart(VehicleDefinition d, BlueprintPartKind part) => part switch
    {
        BlueprintPartKind.Wheel when d.Tracks != null => TextId.BlueprintPartRoadWheel,
        BlueprintPartKind.Frame when d.Tracks != null => TextId.BlueprintPartHull,
        BlueprintPartKind.Gearbox when d.Powertrain.Hydrostatic != null => TextId.BlueprintPartPump,
        _ => BlueprintPart(part),
    };

    private static TextId BlueprintPart(BlueprintPartKind part) => part switch
    {
        BlueprintPartKind.Body => TextId.BlueprintPartBody,
        BlueprintPartKind.Cab => TextId.BlueprintPartCab,
        BlueprintPartKind.Frame => TextId.BlueprintPartFrame,
        BlueprintPartKind.EngineBay => TextId.BlueprintPartEngineBay,
        BlueprintPartKind.Engine => TextId.BlueprintPartEngine,
        BlueprintPartKind.Radiator => TextId.BlueprintPartRadiator,
        BlueprintPartKind.Fan => TextId.BlueprintPartFan,
        BlueprintPartKind.Battery => TextId.BlueprintPartBattery,
        BlueprintPartKind.Exhaust => TextId.BlueprintPartExhaust,
        BlueprintPartKind.Gearbox => TextId.BlueprintPartGearbox,
        BlueprintPartKind.TransferCase => TextId.BlueprintPartTransferCase,
        BlueprintPartKind.InputShaft => TextId.BlueprintPartInputShaft,
        BlueprintPartKind.Propshaft => TextId.BlueprintPartPropshaft,
        BlueprintPartKind.HalfShaft => TextId.BlueprintPartHalfShaft,
        BlueprintPartKind.Differential => TextId.BlueprintPartDifferential,
        BlueprintPartKind.AxleBeam => TextId.BlueprintPartAxleBeam,
        BlueprintPartKind.Suspension => TextId.BlueprintPartSuspension,
        BlueprintPartKind.Wheel => TextId.BlueprintPartWheel,
        BlueprintPartKind.Tire => TextId.BlueprintPartTire,
        BlueprintPartKind.FuelFiller => TextId.BlueprintPartFuelFiller,
        BlueprintPartKind.FuelTank => TextId.BlueprintPartFuelTank,
        BlueprintPartKind.Cargo => TextId.BlueprintPartCargo,
        BlueprintPartKind.Headlamps => TextId.BlueprintPartHeadlamps,
        BlueprintPartKind.TailLamps => TextId.BlueprintPartTailLamps,
        BlueprintPartKind.Winch => TextId.BlueprintPartWinch,
        BlueprintPartKind.Seat => TextId.BlueprintPartSeat,
        BlueprintPartKind.SteeringWheel => TextId.BlueprintPartSteeringWheel,
        BlueprintPartKind.CenterOfMass => TextId.BlueprintCenterOfMass,
        BlueprintPartKind.Door => TextId.BlueprintPartDoor,
        BlueprintPartKind.Hitch => TextId.TrailerHitch,
        BlueprintPartKind.Coupler => TextId.BlueprintPartCoupler,
        BlueprintPartKind.Drawbar => TextId.BlueprintPartDrawbar,
        BlueprintPartKind.LandingLegs => TextId.BlueprintPartLandingLegs,
        BlueprintPartKind.Deck => TextId.BlueprintPartDeck,
        BlueprintPartKind.Ramp => TextId.DeckRamps,
        BlueprintPartKind.Fork => TextId.BlueprintPartFork,
        BlueprintPartKind.Handlebar => TextId.BlueprintPartHandlebar,
        BlueprintPartKind.Cranks => TextId.BlueprintPartCranks,
        BlueprintPartKind.Chain => TextId.BlueprintPartChain,
        BlueprintPartKind.Track => TextId.BlueprintPartTrack,
        BlueprintPartKind.TrackShafts => TextId.BlueprintPartTrackShafts,
        BlueprintPartKind.SteeringUnit => TextId.BlueprintPartSteeringUnit,
        BlueprintPartKind.FinalDrives => TextId.BlueprintPartFinalDrives,
        BlueprintPartKind.DriveMotors => TextId.BlueprintPartDriveMotors,
        BlueprintPartKind.Hoses => TextId.BlueprintPartHoses,
        BlueprintPartKind.OilTank => TextId.BlueprintPartOilTank,
        BlueprintPartKind.Turret => TextId.BlueprintPartTurret,
        BlueprintPartKind.Tipper => TextId.BlueprintPartTipper,
        BlueprintPartKind.Ram => TextId.BlueprintPartRam,
        BlueprintPartKind.Tailgate => TextId.BlueprintPartTailgate,
        BlueprintPartKind.HingedFrame => TextId.BlueprintPartHingedFrame,
        BlueprintPartKind.HingedBody => TextId.BlueprintPartHingedBody,
        BlueprintPartKind.TrackWheel => TextId.BlueprintPartTrackWheel,
        BlueprintPartKind.Bed => TextId.BlueprintPartBed,
        BlueprintPartKind.Kitchen => TextId.BlueprintPartKitchen,
        BlueprintPartKind.Shower => TextId.BlueprintPartShower,
        BlueprintPartKind.Table => TextId.BlueprintPartTable,
        BlueprintPartKind.Bench => TextId.BlueprintPartBench,
        BlueprintPartKind.Cabinet => TextId.BlueprintPartCabinet,
        BlueprintPartKind.Lamp => TextId.BlueprintPartLamp,
        _ => TextId.BlueprintPartTowPoint,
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
        StationId.Winching => TextId.StationWinching,
        _ => TextId.StationStraight,
    };

    /// <summary>For those that are told by a word: weights and numbers of axles need none.</summary>
    internal static TextId BlueprintTrait(BlueprintTraits trait) => trait switch
    {
        BlueprintTraits.Car => TextId.BlueprintCar,
        BlueprintTraits.OffRoad => TextId.BlueprintOffRoad,
        BlueprintTraits.Truck => TextId.BlueprintTruck,
        BlueprintTraits.TwoWheel => TextId.BlueprintTwoWheel,
        BlueprintTraits.FourWheel => TextId.HudFourWheelDrive,
        BlueprintTraits.DiffLock => TextId.HudDiffLock,
        BlueprintTraits.LowRange => TextId.HudLowRange,
        BlueprintTraits.Independent => TextId.BlueprintIndependent,
        BlueprintTraits.SolidAxle => TextId.BlueprintSolidAxle,
        BlueprintTraits.Bogie => TextId.BlueprintBogie,
        BlueprintTraits.Longitudinal => TextId.BlueprintLongitudinal,
        BlueprintTraits.Transverse => TextId.BlueprintTransverse,
        BlueprintTraits.Mid => TextId.BlueprintMid,
        BlueprintTraits.Unibody => TextId.BlueprintUnibody,
        BlueprintTraits.Ladder => TextId.BlueprintPartFrame,
        BlueprintTraits.Winch => TextId.BlueprintPartWinch,
        BlueprintTraits.RearSteer => TextId.HudRearSteer,
        BlueprintTraits.Van => TextId.BlueprintVan,
        BlueprintTraits.Tracked => TextId.BlueprintTracked,
        BlueprintTraits.Unsprung => TextId.BlueprintRigid,
        BlueprintTraits.Tractor => TextId.BlueprintTractor,
        BlueprintTraits.Cycle => TextId.BlueprintCycles,
        BlueprintTraits.Trailer => TextId.HudTrailer,
        BlueprintTraits.Hitch => TextId.TrailerHitch,
        BlueprintTraits.Furnished => TextId.BlueprintFurnishing,
        BlueprintTraits.Carrier => TextId.BlueprintCarrier,
        _ => throw new ArgumentOutOfRangeException(nameof(trait)),
    };
}
