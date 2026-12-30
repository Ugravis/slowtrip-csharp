using System.Numerics;
using Slowtrip.Sim.Cargo;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class BeaconTests
{
    [Theory]
    [InlineData("loader_articulated")]
    [InlineData("harvester_8w")]
    [InlineData("forwarder_8w")]
    [InlineData("bulldozer")]
    [InlineData("crawler_carrier")]
    [InlineData("crawler_carrier_bogie")]
    public void Machine_IsLitWithItsEngine_UntilSwitchedOff(string id)
    {
        using var world = new TestWorld();
        var vehicle = Parked(world, id);
        Assert.True(vehicle.BeaconOn);
        Assert.False(vehicle.BeaconLit);

        StartEngine(world, vehicle);
        Assert.True(vehicle.BeaconLit);

        vehicle.ToggleBeacon();
        world.Run(vehicle, 0.5f);
        Assert.False(vehicle.BeaconLit);

        vehicle.ToggleBeacon();
        vehicle.ToggleIgnition();
        world.Run(vehicle, 0.5f);
        Assert.False(vehicle.BeaconLit);

        vehicle.ToggleBeacon();
        vehicle.ResetState(vehicle.Body.Position, vehicle.Body.Rotation);
        Assert.True(vehicle.BeaconOn);
    }

    [Fact]
    public void Excavator_FollowsItsWorkMode_AndTheSwitchInBetween()
    {
        using var world = new TestWorld();
        var vehicle = Parked(world, "excavator_medium");
        vehicle.Unfreeze(); // Without a driver, it leaves work mode.
        StartEngine(world, vehicle);
        Assert.False(vehicle.BeaconLit);

        vehicle.Turret!.Toggle();
        world.Run(vehicle, 0.1f);
        Assert.True(vehicle.BeaconLit);
        vehicle.ToggleBeacon();
        world.Run(vehicle, 0.1f);
        Assert.False(vehicle.BeaconLit);

        vehicle.Turret.Toggle();
        vehicle.ToggleBeacon();
        world.Run(vehicle, 0.1f);
        Assert.False(vehicle.BeaconLit); // Out of work mode.
        vehicle.ToggleBeacon();
        world.Run(vehicle, 0.1f);
        Assert.True(vehicle.BeaconLit);
    }

    [Fact]
    public void Tractor_IsLitAsAnExceptionalConvoyOnly()
    {
        using var world = new TestWorld();
        var vehicle = Parked(world, "tractor_6x4");
        StartEngine(world, vehicle);
        Assert.False(vehicle.IsExceptionalConvoy || vehicle.BeaconLit);
        vehicle.ToggleBeacon();
        world.Run(vehicle, 0.1f);
        Assert.True(vehicle.BeaconLit);
    }

    [Fact]
    public void Overload_MakesAnExceptionalConvoy_WhileItLasts()
    {
        using var world = new TestWorld();
        var definition = TestWorld.Load("rigid_6x4");
        definition = definition with { Lights = definition.Lights with { Beacon = TestWorld.Load("tractor_6x4").Lights.Beacon } };
        var vehicle = world.Spawn(definition);
        StartEngine(world, vehicle);
        Assert.False(vehicle.BeaconLit);

        const CargoKind Goods = default;
        vehicle.Cargo.Contents[Goods] = (int)(20000f / CargoCatalog.Of(Goods).Weight);
        world.Run(vehicle, 0.1f);
        Assert.True(vehicle.IsExceptionalConvoy && vehicle.BeaconLit, $"{vehicle.TotalMass} kg");
        vehicle.Cargo.Contents.Clear();
        world.Run(vehicle, 0.1f);
        Assert.False(vehicle.IsExceptionalConvoy || vehicle.BeaconLit);
    }

    /// <summary>What is loaded comes off the margin; below zero, the convoy is exceptional.</summary>
    [Fact]
    public void ConvoyMargin_IsWhatIsLeftToLoad()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("rigid_6x4"));
        var empty = vehicle.ConvoyMargin;
        Assert.Equal(26000f - vehicle.TotalMass, empty, 1f);

        const CargoKind Goods = default;
        vehicle.Cargo.Contents[Goods] = (int)(20000f / CargoCatalog.Of(Goods).Weight);
        var goods = vehicle.Cargo.Contents.Weight;
        world.Run(vehicle, 0.1f);
        Assert.Equal(empty - goods, vehicle.ConvoyMargin, 1f);
        Assert.True(vehicle.ConvoyMargin < 0f && vehicle.IsExceptionalConvoy);
    }

    [Theory]
    [InlineData(2, 0, 19000f)]
    [InlineData(3, 0, 26000f)]
    [InlineData(5, 0, 32000f)]
    [InlineData(2, 2, 38000f)]
    [InlineData(3, 2, 44000f)]
    [InlineData(3, 3, 44000f)]
    public void RoadLimits_DependOnTheAxles(int axles, int trailerAxles, float mass) =>
        Assert.Equal(mass, RoadLimits.MaxMass(axles, trailerAxles));

    [Theory]
    [InlineData("tractor_6x4")]
    [InlineData("loader_articulated")]
    [InlineData("harvester_8w")]
    [InlineData("forwarder_8w")]
    [InlineData("bulldozer")]
    [InlineData("excavator_medium")]
    [InlineData("crawler_carrier")]
    [InlineData("crawler_carrier_bogie")]
    public void Beacon_StandsOnTheRoofOfTheCab(string id)
    {
        const float Radius = 0.085f;
        var d = TestWorld.Load(id);
        var c = d.Chassis;
        var at = d.Lights.Beacon!;
        Assert.Equal(c.Height, at.Height);
        Assert.True(MathF.Abs(at.Offset - c.CabOffset) + Radius <= d.CabHalfWidth);
        Assert.True(MathF.Abs(at.Forward - c.BodyForward - c.CabForward) + Radius <= c.CabLength * 0.5f);
        foreach (var point in d.Engine.Exhaust!.Path)
        {
            Assert.True(Vector2.Distance(new Vector2(point.Offset, point.Forward), new Vector2(at.Offset, at.Forward)) > 0.25f);
        }
    }

    [Fact]
    public void WorkModeTrigger_WithoutSuchATurret_IsRefused()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Vehicles", "tractor_6x4.json"));
        Assert.Throws<InvalidDataException>(() => VehicleDefinitionLoader.Parse(
            System.Text.Encoding.UTF8.GetBytes(json.Replace("\"ExceptionalConvoy\"", "\"WorkMode\"", StringComparison.Ordinal))));
    }

    private static Vehicle Parked(TestWorld world, string id)
    {
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 0.5f);
        return vehicle;
    }

    private static void StartEngine(TestWorld world, Vehicle vehicle)
    {
        vehicle.ToggleIgnition();
        world.Run(vehicle, vehicle.IgnitionDuration + 0.2f);
        Assert.True(vehicle.EngineRunning);
    }
}
