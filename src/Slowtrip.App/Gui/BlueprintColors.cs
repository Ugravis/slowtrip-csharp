using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.App.Gui;

/// <summary>Palette of the blueprints: one hue per layer, varied a little between its parts.</summary>
public static class BlueprintColors
{
    /// <summary>Panels over the hologram: navy, a step above its background.</summary>
    public static readonly Vector4 Panel = new(0.035f, 0.075f, 0.14f, 0.88f);

    public static readonly Vector3 Floor = new(0.16f, 0.42f, 0.75f);

    /// <summary>Dimension lines and their values.</summary>
    public static readonly Vector4 Dimension = new(1f, 0.80f, 0.42f, 1f);

    public static readonly Vector4 Line = new(0.45f, 0.78f, 1f, 1f);

    public static readonly Vector3 HeadBeam = new(1f, 0.93f, 0.72f);
    public static readonly Vector3 TailBeam = new(1f, 0.10f, 0.08f);

    /// <summary>Out of the exhausts, in the film.</summary>
    public static readonly Vector3 Smoke = new(0.62f, 0.74f, 0.88f);

    /// <summary>A vehicle only there to show how another one is used.</summary>
    public static readonly Vector3 Secondary = new(0.45f, 0.55f, 0.68f);

    /// <summary>Broken engine, locked differential.</summary>
    public static readonly Vector3 Alert = new(1f, 0.22f, 0.18f);

    public static Vector3 Of(BlueprintLayer layer) => layer switch
    {
        BlueprintLayer.Body => new(0.45f, 0.72f, 1f),
        BlueprintLayer.Frame => new(0.50f, 0.58f, 0.70f),
        BlueprintLayer.Engine => new(0.36f, 0.90f, 0.48f),
        BlueprintLayer.Drivetrain => new(0.15f, 0.80f, 1f),
        BlueprintLayer.RunningGear => new(0.62f, 0.56f, 1f),
        BlueprintLayer.Storage => new(1f, 0.72f, 0.20f),
        BlueprintLayer.Balance => MannequinMesh.DefaultColor, // As in the game.
        BlueprintLayer.Furnishing => new(0.98f, 0.62f, 0.90f),
        _ => new(1f, 0.42f, 0.42f),
    };

    public static Vector3 Of(BlueprintPartKind kind) => kind switch
    {
        BlueprintPartKind.Radiator => new(0.45f, 0.85f, 0.85f),
        BlueprintPartKind.Battery => new(0.70f, 0.95f, 0.35f),
        BlueprintPartKind.Fan => new(0.80f, 0.95f, 1f),
        BlueprintPartKind.Exhaust => new(0.42f, 0.47f, 0.52f),
        BlueprintPartKind.TransferCase or BlueprintPartKind.Differential => new(0.25f, 0.60f, 1f),
        BlueprintPartKind.FuelTank or BlueprintPartKind.FuelFiller => new(1f, 0.52f, 0.20f),
        BlueprintPartKind.Hitch or BlueprintPartKind.Coupler => new(1f, 0.58f, 0.36f),
        BlueprintPartKind.Drawbar or BlueprintPartKind.HingedFrame => new(0.62f, 0.70f, 0.82f),
        BlueprintPartKind.LandingLegs => new(0.95f, 0.50f, 0.55f),
        BlueprintPartKind.Ramp => new(1f, 0.82f, 0.45f),
        BlueprintPartKind.Chain => new(0.25f, 0.60f, 1f),
        BlueprintPartKind.AxleBeam => new(0.74f, 0.70f, 1f),
        BlueprintPartKind.Track => new(0.52f, 0.50f, 0.78f),
        BlueprintPartKind.SteeringUnit or BlueprintPartKind.DriveMotors => new(0.25f, 0.60f, 1f),
        BlueprintPartKind.Hoses => new(0.30f, 0.55f, 1f),
        BlueprintPartKind.OilTank => new(0.85f, 0.68f, 0.30f),
        BlueprintPartKind.Turret => new(0.62f, 0.84f, 0.55f),
        BlueprintPartKind.Ram => new(0.95f, 0.76f, 0.16f),
        BlueprintPartKind.Tailgate => new(0.45f, 0.85f, 0.85f),
        BlueprintPartKind.Headlamps => new(1f, 0.95f, 0.75f),
        BlueprintPartKind.Seat => new(1f, 0.50f, 0.66f),
        BlueprintPartKind.Handlebar or BlueprintPartKind.SteeringWheel => new(1f, 0.66f, 0.78f),
        _ => Of(BlueprintPart.LayerOf(kind)),
    };

    /// <summary>Holds other parts: never hides them.</summary>
    public static bool IsShell(BlueprintPartKind kind) =>
        kind is BlueprintPartKind.Body or BlueprintPartKind.Cab or BlueprintPartKind.Door or BlueprintPartKind.EngineBay or BlueprintPartKind.Cargo or BlueprintPartKind.Tipper or BlueprintPartKind.HingedBody;

    /// <summary>Large boxes stay clear, so that what is inside shows.</summary>
    public static float FaceOpacity(BlueprintPartKind kind) => kind switch
    {
        BlueprintPartKind.Body or BlueprintPartKind.Cab or BlueprintPartKind.Turret or BlueprintPartKind.Tipper or BlueprintPartKind.HingedBody => 0.035f,
        BlueprintPartKind.EngineBay or BlueprintPartKind.Cargo => 0.02f,
        BlueprintPartKind.Wheel or BlueprintPartKind.TrackWheel or BlueprintPartKind.Tire or BlueprintPartKind.Track => 0.05f,
        BlueprintPartKind.Frame or BlueprintPartKind.HingedFrame or BlueprintPartKind.Drawbar or BlueprintPartKind.Fork or BlueprintPartKind.Handlebar or BlueprintPartKind.Cranks or BlueprintPartKind.Chain => 0.10f,
        BlueprintPartKind.Deck => 0.04f,
        BlueprintPartKind.Ramp => 0.10f,
        BlueprintPartKind.CenterOfMass => 0.45f,
        BlueprintPartKind.Suspension => 0.12f, // Stacked leaves add up.
        BlueprintPartKind.Door or BlueprintPartKind.Tailgate => 0.05f,
        >= BlueprintPartKind.Bed => 0.09f,
        BlueprintPartKind.AxleBeam or BlueprintPartKind.Seat => 0.12f,
        BlueprintPartKind.FuelTank or BlueprintPartKind.Radiator or BlueprintPartKind.OilTank => 0.16f,
        _ => 0.26f,
    };
}
