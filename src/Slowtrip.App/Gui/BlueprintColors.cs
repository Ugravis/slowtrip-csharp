using System.Numerics;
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

    public static Vector3 Of(BlueprintLayer layer) => layer switch
    {
        BlueprintLayer.Body => new(0.45f, 0.72f, 1f),
        BlueprintLayer.Frame => new(0.50f, 0.58f, 0.70f),
        BlueprintLayer.Engine => new(0.36f, 0.90f, 0.48f),
        BlueprintLayer.Drivetrain => new(0.15f, 0.80f, 1f),
        BlueprintLayer.RunningGear => new(0.62f, 0.56f, 1f),
        BlueprintLayer.Storage => new(1f, 0.72f, 0.20f),
        _ => new(1f, 0.42f, 0.42f),
    };

    public static Vector3 Of(BlueprintPartKind kind) => kind switch
    {
        BlueprintPartKind.Radiator => new(0.45f, 0.85f, 0.85f),
        BlueprintPartKind.Battery => new(0.70f, 0.95f, 0.35f),
        BlueprintPartKind.Exhaust => new(0.62f, 0.66f, 0.42f),
        BlueprintPartKind.TransferCase or BlueprintPartKind.Differential => new(0.25f, 0.60f, 1f),
        BlueprintPartKind.FuelTank => new(1f, 0.52f, 0.20f),
        BlueprintPartKind.Headlamps => new(1f, 0.95f, 0.75f),
        _ => Of(BlueprintPart.LayerOf(kind)),
    };

    /// <summary>Large boxes stay clear, so that what is inside shows.</summary>
    public static float FaceOpacity(BlueprintPartKind kind) => kind switch
    {
        BlueprintPartKind.Body or BlueprintPartKind.Cab => 0.035f,
        BlueprintPartKind.EngineBay or BlueprintPartKind.Cargo => 0.02f,
        BlueprintPartKind.Wheel => 0.05f,
        BlueprintPartKind.Frame => 0.10f,
        BlueprintPartKind.Suspension => 0.10f,
        BlueprintPartKind.FuelTank or BlueprintPartKind.Radiator => 0.16f,
        _ => 0.26f,
    };
}
