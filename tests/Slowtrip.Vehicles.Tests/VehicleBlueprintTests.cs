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

        var frame = 1u << (int)BlueprintLayer.Frame;
        Assert.Equal(blueprint.Definition.Chassis.LadderFrame ? AllLayers : AllLayers & ~frame, layers);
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
    public void PointingAtAWheelPicksIt(string model)
    {
        var blueprint = Load(model);
        var index = Find(blueprint, BlueprintPartKind.Wheel, 1); // Front right, seen from the right.
        var part = blueprint.Parts[index];
        var rim = part.Center + new Vector3(0f, part.HalfExtents.Y * 0.7f, 0f);
        var picked = blueprint.Pick(rim + new Vector3(20f, 0f, 0f), -Vector3.UnitX, 1u << (int)BlueprintLayer.RunningGear, 0f);
        Assert.Equal(BlueprintPartKind.Wheel, blueprint.Parts[picked].Kind);
    }

    [Fact]
    public void PickingFollowsLayersAndTheExplodedView()
    {
        var blueprint = Load("pickup_ifs");
        var engine = blueprint.Parts[Find(blueprint, BlueprintPartKind.Engine)];
        var from = engine.Center + new Vector3(0f, 0f, -20f);
        var layer = 1u << (int)BlueprintLayer.Engine;
        Assert.NotEqual(-1, blueprint.Pick(from, Vector3.UnitZ, layer, 0f));
        Assert.Equal(-1, blueprint.Pick(from, Vector3.UnitZ, 0u, 0f));
        Assert.Equal(-1, blueprint.Pick(from, Vector3.UnitZ, layer, 1f)); // Moved up.
        Assert.NotEqual(-1, blueprint.Pick(from + engine.Explode, Vector3.UnitZ, layer, 1f));
        Assert.Equal(-1, blueprint.Pick(from, -Vector3.UnitZ, AllLayers, 0f)); // Behind.
    }

    [Fact]
    public void PickingDoesNotAllocate()
    {
        var blueprint = Load("military_10x10");
        blueprint.Pick(new Vector3(0f, 1f, -20f), Vector3.UnitZ, AllLayers, 0.5f);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            blueprint.Pick(new Vector3(0f, 1f, -20f), Vector3.UnitZ, AllLayers, 0.5f);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
