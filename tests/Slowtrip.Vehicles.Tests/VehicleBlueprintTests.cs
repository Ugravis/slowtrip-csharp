using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class VehicleBlueprintTests
{
    private const uint AllLayers = (1u << VehicleBlueprint.LayerCount) - 1;

    public static TheoryData<string> Models => DrivetrainLayoutTests.Models;

    private static VehicleBlueprint Load(string model) => new(TestWorld.Load(model));

    private static int Find(VehicleBlueprint blueprint, BlueprintPartKind kind, int index = 0)
    {
        for (var i = 0; i < blueprint.Parts.Length; i++)
        {
            if (blueprint.Parts[i].Kind == kind && blueprint.Parts[i].Index == index)
            {
                return i;
            }
        }

        return -1;
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void EveryPartHasASizeAndAUnitAxisIfItTurns(string model)
    {
        foreach (var part in Load(model).Parts)
        {
            Assert.True(part.Volume > 0f, $"{part.Kind} {part.Index}");
            Assert.True(part.Axis == Vector3.Zero ? part.Ratio == 0f : MathF.Abs(part.Axis.Length() - 1f) < 1e-4f && part.Ratio > 0f, $"{part.Kind} {part.Index}");
        }
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void EveryLayerHasParts(string model)
    {
        var blueprint = Load(model);
        var layers = 0u;
        foreach (var part in blueprint.Parts)
        {
            layers |= 1u << (int)part.Layer;
        }

        var absent = blueprint.Definition.Interior != null ? 0u : 1u << (int)BlueprintLayer.Furnishing;
        Assert.Equal(AllLayers & ~absent, layers);
    }

    [Fact]
    public void OnlyTheBodyworkIsPointedAtAsAWhole()
    {
        for (var i = 0; i < VehicleBlueprint.KindCount; i++)
        {
            var kind = (BlueprintPartKind)i;
            var body = BlueprintPart.LayerOf(kind) == BlueprintLayer.Body;
            Assert.Equal(body ? VehicleBlueprint.MaskOf(BlueprintLayer.Body) : VehicleBlueprint.MaskOf(kind), VehicleBlueprint.PointedWith(kind));
        }
    }

    [Fact]
    public void EveryKindIsInExactlyOneLayer()
    {
        var kinds = 0UL;
        for (var i = 0; i < VehicleBlueprint.LayerCount; i++)
        {
            var layer = VehicleBlueprint.MaskOf((BlueprintLayer)i);
            Assert.NotEqual(0UL, layer);
            Assert.Equal(0UL, kinds & layer);
            kinds |= layer;
        }

        Assert.Equal(VehicleBlueprint.AllKinds, kinds);
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void KindsAndCountsFollowTheParts(string model)
    {
        var blueprint = Load(model);
        var total = 0;
        for (var i = 0; i < VehicleBlueprint.KindCount; i++)
        {
            var kind = (BlueprintPartKind)i;
            total += blueprint.CountOf(kind);
            Assert.Equal(blueprint.CountOf(kind) > 0, (blueprint.Kinds & VehicleBlueprint.MaskOf(kind)) != 0);
        }

        Assert.Equal(blueprint.Parts.Length, total);
        Assert.Equal(blueprint.Definition.WheelCount, blueprint.CountOf(BlueprintPartKind.Wheel));
        Assert.Equal(blueprint.Definition.WheelCount, blueprint.CountOf(BlueprintPartKind.Tire));
        Assert.Equal(1, blueprint.CountOf(BlueprintPartKind.FuelFiller));
        Assert.Equal(1, blueprint.CountOf(BlueprintPartKind.Seat));
        Assert.Equal(1, blueprint.CountOf(BlueprintPartKind.SteeringWheel));
        Assert.InRange(total, 1, 93); // HologramRenderer.MaxParts, with the floor and the beams.
        Assert.Equal(1, blueprint.CountOf(BlueprintPartKind.CenterOfMass));
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void TheFanTurnsAboutTheLengthOfTheVehicle(string model)
    {
        var blueprint = Load(model);
        var fan = blueprint.Parts[Find(blueprint, BlueprintPartKind.Fan)];
        Assert.Equal(Vector3.UnitZ, fan.Axis);
        Assert.True(fan.Ratio > 0f);
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void AShaftReachesEveryDrivableWheel(string model)
    {
        var blueprint = Load(model);
        var d = blueprint.Definition;
        for (var i = 0; i < d.WheelCount; i++)
        {
            Assert.Equal(d.HasDifferential(i / 2), Find(blueprint, BlueprintPartKind.HalfShaft, i) >= 0);
            if (d.HasDifferential(i / 2))
            {
                var shaft = blueprint.Shafts[blueprint.Layout.HalfShaft(i)];
                var hub = blueprint.Wheels[i].Center;
                var wheel = d.Axles[i / 2].Wheel;
                if (d.Axles[i / 2].Suspension.Kind == SuspensionKind.WheelBogie) // To the beam: its gears do the rest.
                {
                    hub = BogieShape.Pivot(d, i / 2) with { X = MathF.Sign(hub.X) * BogieShape.BeamOffset(d.Axles[i / 2]) };
                }

                Assert.True(MathF.Min(Vector3.Distance(shaft.Start, hub), Vector3.Distance(shaft.End, hub)) <= wheel.Width, $"wheel {i}");
            }
        }
    }

    [Fact]
    public void TheGoodsOfTheSuvStayInsideItsBody()
    {
        var d = Load("suv_compact").Definition;
        Assert.True(d.Cargo.Top < d.Chassis.BeltHeight);
        Assert.True(d.Cargo.Width < d.Chassis.Width);
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void OneWheelPerWheelAndOneDifferentialPerDrivableAxle(string model)
    {
        var blueprint = Load(model);
        var d = blueprint.Definition;
        for (var i = 0; i < d.WheelCount; i++)
        {
            Assert.True(Find(blueprint, BlueprintPartKind.Wheel, i) >= 0);
        }

        for (var a = 0; a < d.Axles.Length; a++)
        {
            Assert.Equal(d.HasDifferential(a), Find(blueprint, BlueprintPartKind.Differential, a) >= 0);
        }
    }

    [Fact]
    public void FourWheelDriveSendsPowerToTheFront()
    {
        var blueprint = Load("pickup_ifs"); // Rear-wheel drive until engaged.
        var front = blueprint.Parts[Find(blueprint, BlueprintPartKind.Wheel, 0)];
        var rear = blueprint.Parts[Find(blueprint, BlueprintPartKind.Wheel, 2)];
        Assert.False(blueprint.Carries(front, fourWheel: false));
        Assert.True(blueprint.Carries(front, fourWheel: true));
        Assert.True(blueprint.Carries(rear, fourWheel: false));
        Assert.Equal((2, 4), (blueprint.DrivenWheels, blueprint.MaxDrivenWheels));
    }

    [Fact]
    public void WithoutFourWheelDriveNothingChanges()
    {
        var blueprint = Load("race_gt3");
        foreach (var part in blueprint.Parts)
        {
            Assert.Equal(blueprint.Carries(part, false), blueprint.Carries(part, true));
        }
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void ClearanceIsBetweenTheGroundAndTheBody(string model)
    {
        var blueprint = Load(model);
        Assert.InRange(blueprint.Clearance, 0.03f, blueprint.Definition.Chassis.CollisionBottom);
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void PointingAtAWheelPicksTheNearestOne(string model)
    {
        var blueprint = Load(model);
        for (var i = 0; i < 2; i++) // Front left seen from the left, then front right from the right.
        {
            var side = i == 0 ? -1f : 1f;
            var part = blueprint.Parts[Find(blueprint, BlueprintPartKind.Wheel, i)];
            var rim = part.Center + new Vector3(0f, part.HalfExtents.Y * 0.7f, 0f);
            var picked = blueprint.Pick(rim + new Vector3(side * 20f, 0f, 0f), new Vector3(-side, 0f, 0f), VehicleBlueprint.MaskOf(BlueprintPartKind.Wheel) | VehicleBlueprint.MaskOf(BlueprintPartKind.Tire), 0f, blueprint.Definition.Chassis.CenterOfMass);
            Assert.True(blueprint.Parts[picked] is { Kind: BlueprintPartKind.Wheel or BlueprintPartKind.Tire } && blueprint.Parts[picked].Index == i);
        }
    }

    [Fact]
    public void PickingFollowsTheKindsShownAndTheExplodedView()
    {
        var blueprint = Load("pickup_ifs");
        var engine = blueprint.Parts[Find(blueprint, BlueprintPartKind.Engine)];
        var from = engine.Center + new Vector3(0f, 0f, -20f);
        var layer = VehicleBlueprint.MaskOf(BlueprintLayer.Engine);
        Assert.NotEqual(-1, blueprint.Pick(from, Vector3.UnitZ, layer, 0f, blueprint.Definition.Chassis.CenterOfMass));
        Assert.Equal(-1, blueprint.Pick(from, Vector3.UnitZ, 0u, 0f, blueprint.Definition.Chassis.CenterOfMass));
        Assert.Equal(-1, blueprint.Pick(from, Vector3.UnitZ, layer, 1f, blueprint.Definition.Chassis.CenterOfMass)); // Moved up.
        Assert.NotEqual(-1, blueprint.Pick(from + engine.Explode, Vector3.UnitZ, layer, 1f, blueprint.Definition.Chassis.CenterOfMass));
        Assert.Equal(-1, blueprint.Pick(from, -Vector3.UnitZ, VehicleBlueprint.AllKinds, 0f, blueprint.Definition.Chassis.CenterOfMass)); // Behind.
    }

    [Fact]
    public void PickingDoesNotAllocate()
    {
        var blueprint = Load("military_10x10");
        blueprint.Pick(new Vector3(0f, 1f, -20f), Vector3.UnitZ, VehicleBlueprint.AllKinds, 0.5f, blueprint.Definition.Chassis.CenterOfMass);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            blueprint.Pick(new Vector3(0f, 1f, -20f), Vector3.UnitZ, VehicleBlueprint.AllKinds, 0.5f, blueprint.Definition.Chassis.CenterOfMass);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
