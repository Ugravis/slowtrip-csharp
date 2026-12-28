using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Render.Vehicles;

/// <summary>Dev look of what holds a cab level (<see cref="LevelingDefinition"/>): a fixed foot and two rams under a plate, and the ring the cab turns on. Allocation-free.</summary>
internal static class CabMountMesh
{
    private const int Sides = 10;
    private const int RingSegments = 24;
    private const float FootRadius = 0.07f;
    private const float Margin = 0.1f; // Of the plate past what holds it.
    private const float Gap = 0.005f; // No two faces at the same place.

    private static readonly Vector3 FootColor = new(0.30f, 0.31f, 0.34f);
    private static readonly Vector3 PlateColor = new(0.40f, 0.42f, 0.46f);
    private static readonly Vector3 RingColor = new(0.30f, 0.32f, 0.36f);
    private static readonly Vector3 BarrelColor = new(0.20f, 0.22f, 0.26f);
    private static readonly Vector3 RodColor = new(0.86f, 0.88f, 0.92f);

    /// <summary>The plate, the foot it pivots on and the ring on it.</summary>
    /// <param name="frame">Of the frame it stands on.</param>
    /// <param name="plate">Of what is kept level.</param>
    public static void AddPlate(ref PropMeshBuilder solid, VehicleDefinition d, LevelingDefinition mount, in Matrix4x4 frame, in Matrix4x4 plate)
    {
        var pivot = mount.Pivot;
        solid.AddRod(Vector3.Transform(pivot with { Y = mount.Base }, frame), Vector3.Transform(pivot, frame), FootRadius, Sides, FootColor);

        var half = new Vector3(mount.RamOffset + Margin, LevelingDefinition.PlateThickness * 0.5f, (MathF.Abs(mount.PivotForward - mount.RamForward) * 0.5f) + Margin);
        var middle = (mount.PivotForward + mount.RamForward) * 0.5f;
        solid.AddBox(Matrix4x4.CreateTranslation(0f, mount.Plate - half.Y, -middle) * plate, half, PlateColor);

        var height = (d.Chassis.CollisionBottom - mount.Plate - Gap) * 0.5f;
        var ring = Matrix4x4.CreateTranslation(0f, mount.Plate + height, -d.Turret!.Forward);
        solid.AddCylinder(Matrix4x4.CreateRotationZ(MathF.PI * 0.5f) * ring * plate, half.X, height, RingSegments, RingColor, RingColor, RingColor);
    }

    /// <param name="side">0 left, 1 right.</param>
    public static void AddRam(ref PropMeshBuilder solid, LevelingDefinition mount, int side, in Matrix4x4 frame, in Matrix4x4 plate)
    {
        var (foot, top) = mount.Ram(side);
        foot = Vector3.Transform(foot, frame);
        top = Vector3.Transform(top, plate);
        var mouth = Vector3.Lerp(foot, top, 0.5f);
        solid.AddRod(foot, mouth, LevelingDefinition.RamRadius, Sides, BarrelColor);
        solid.AddRod(mouth, top, LevelingDefinition.RamRadius * 0.6f, Sides, RodColor);
    }
}
