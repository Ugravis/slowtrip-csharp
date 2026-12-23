using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.Render.Vehicles;

/// <summary>Stand-ins for the driver's seat and steering wheel, where <see cref="DriverDefinition"/> puts them. Allocation-free.</summary>
public static class CockpitMesh
{
    private const float SeatHalfWidth = 0.25f;
    private const float CushionDrop = 0.1f; // Hip joints to the top of the cushion.
    private const float CushionHalfThickness = 0.05f;
    private const float CushionAhead = 0.36f; // Of the hips, and behind them.
    private const float CushionBehind = 0.14f;
    private const float CushionHalfLength = (CushionAhead + CushionBehind) * 0.5f;
    private const float BackHalfThickness = 0.045f;
    private const float BackBottom = -0.02f; // Along the back, from the hips.
    private const float BackTop = SeatedBody.TorsoLength + 0.12f;
    private const float LeastBase = 0.03f; // Lower, the cushion lies on the floor.

    private const float BolsterHalfWidth = 0.03f; // Bucket: sides of the cushion and of the backrest...
    private const float CushionBolsterRise = 0.09f; // ...above the cushion...
    private const float BackBolsterReach = 0.14f; // ...and ahead of the backrest.

    private const int RimSegments = 24;
    private const int RimSides = 6;
    private const int HubSegments = 10;
    private const float HubRadius = 0.045f;
    private const float HubHalfDepth = 0.025f;
    private const float SpokeHalfWidth = 0.015f;
    private const float SpokeHalfThickness = 0.006f;
    private const float ColumnRadius = 0.022f;
    private const float ColumnLength = 0.32f;

    private static readonly Vector3 SeatColor = new(0.227f, 0.247f, 0.275f);
    private static readonly Vector3 WheelColor = new(0.169f, 0.18f, 0.2f);

    /// <summary>At most: cushion, backrest, base and the four sides of a bucket.</summary>
    public static int SeatVertexCount => 7 * PropMeshBuilder.BoxVertexCount;

    /// <summary>At most: rim, hub, three spokes and column.</summary>
    public static int SteeringWheelVertexCount =>
        PropMeshBuilder.TubeVertexCount(RimSegments + 2, RimSides) + PropMeshBuilder.CylinderVertexCount(HubSegments)
        + (3 * PropMeshBuilder.BoxVertexCount) + PropMeshBuilder.RodVertexCount(RimSides);

    /// <summary>Cushion, backrest leaning with the driver, and the base down to the floor. A bucket adds raised sides.</summary>
    public static void AddSeat(ref PropMeshBuilder solid, DriverDefinition driver, in Matrix4x4 world)
    {
        var bucket = driver.Seat == SeatShape.Bucket;
        var hip = driver.Hip;
        var cushion = hip + new Vector3(0f, -CushionDrop - CushionHalfThickness, (CushionBehind - CushionAhead) * 0.5f);
        solid.AddBox(Matrix4x4.CreateTranslation(cushion) * world, new Vector3(SeatHalfWidth, CushionHalfThickness, CushionHalfLength), SeatColor);

        var baseHalf = (cushion.Y - CushionHalfThickness - driver.FloorHeight) * 0.5f;
        if (baseHalf * 2f > LeastBase)
        {
            var center = new Vector3(cushion.X, driver.FloorHeight + baseHalf, cushion.Z + 0.04f);
            solid.AddBox(Matrix4x4.CreateTranslation(center) * world, new Vector3(SeatHalfWidth * 0.8f, baseHalf, CushionHalfLength * 0.7f), SeatColor);
        }

        // A frame leaning with the back: Y up it, Z behind.
        var lean = Matrix4x4.CreateRotationX(driver.Recline * (MathF.PI / 180f)) * Matrix4x4.CreateTranslation(hip) * world;
        const float Behind = SeatedMannequinMesh.TorsoHalfDepth + BackHalfThickness;
        const float BackMiddle = (BackTop + BackBottom) * 0.5f;
        const float BackHalf = (BackTop - BackBottom) * 0.5f;
        solid.AddBox(Matrix4x4.CreateTranslation(0f, BackMiddle, Behind) * lean, new Vector3(SeatHalfWidth, BackHalf, BackHalfThickness), SeatColor);
        if (!bucket)
        {
            return;
        }

        for (var side = -1f; side <= 1f; side += 2f)
        {
            var x = side * (SeatHalfWidth + BolsterHalfWidth);
            var low = cushion + new Vector3(x, CushionBolsterRise * 0.5f, 0f);
            solid.AddBox(Matrix4x4.CreateTranslation(low) * world, new Vector3(BolsterHalfWidth, CushionHalfThickness + (CushionBolsterRise * 0.5f), CushionHalfLength), SeatColor);
            var high = Matrix4x4.CreateTranslation(x, BackMiddle, Behind - (BackBolsterReach * 0.5f));
            solid.AddBox(high * lean, new Vector3(BolsterHalfWidth, BackHalf, BackHalfThickness + (BackBolsterReach * 0.5f)), SeatColor);
        }
    }

    /// <param name="angle">Turn of the wheel, radians; positive clockwise for the driver.</param>
    public static void AddSteeringWheel(ref PropMeshBuilder solid, DriverDefinition driver, float angle, in Matrix4x4 world)
    {
        var wheel = driver.Wheel;
        var column = SteeringGrip.WheelToVehicle(driver) * world;
        var turned = Matrix4x4.CreateRotationZ(-angle) * column;

        // One segment over the first: the ends of the tube do not meet squarely.
        Span<Vector3> rim = stackalloc Vector3[RimSegments + 2];
        for (var i = 0; i < rim.Length; i++)
        {
            rim[i] = Vector3.Transform(SteeringGrip.Rim(wheel, MathF.Tau * i / RimSegments), turned);
        }

        solid.AddTube(rim, wheel.Thickness * 0.5f, RimSides, WheelColor);
        solid.AddCylinder(Matrix4x4.CreateRotationY(MathF.PI * 0.5f) * turned, HubRadius, HubHalfDepth, HubSegments, WheelColor, WheelColor, WheelColor);

        // At three and nine o'clock, and at six on a round wheel.
        var half = (wheel.Radius - HubRadius) * 0.5f;
        var spokes = wheel.Shape == SteeringWheelShape.Round ? 3 : 2;
        for (var i = 0; i < spokes; i++)
        {
            var turn = i == 2 ? -MathF.PI * 0.5f : i * MathF.PI;
            var spoke = Matrix4x4.CreateTranslation(HubRadius + half, 0f, 0f) * Matrix4x4.CreateRotationZ(turn);
            solid.AddBox(spoke * turned, new Vector3(half, SpokeHalfWidth, SpokeHalfThickness), WheelColor);
        }

        solid.AddRod(Vector3.Transform(Vector3.Zero, column), Vector3.Transform(new Vector3(0f, 0f, -ColumnLength), column), ColumnRadius, RimSides, WheelColor);
    }
}
