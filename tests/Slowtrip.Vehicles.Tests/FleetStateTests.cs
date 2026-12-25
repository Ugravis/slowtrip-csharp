using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class FleetStateTests
{
    [Theory]
    [InlineData("rigid_6x4")]
    [InlineData("tractor_4x2")]
    [InlineData("pickup_ifs")]
    public void Parked_TheBodyIsCentredInItsSlot(string id)
    {
        using var world = new TestWorld();
        var d = TestWorld.Load(id);
        var parking = Parking.ParkingLayout.Create([new Vector2(d.Chassis.Width, d.Chassis.Length)], new Vector2(20f, 30f), 0.5f);
        var vehicle = new VehicleFleet(world.World, [d], parking, (_, _) => 0f).Active;
        var middle = vehicle.Body.Position + Vector3.Transform(new Vector3(0f, 0f, -d.Chassis.BodyForward), vehicle.Body.Rotation);
        Assert.Equal(20f, middle.X, 1e-3f);
        Assert.Equal(30f, middle.Z, 1e-3f);
    }

    private static VehicleFleet CreateFleet(TestWorld world, int count)
    {
        var definition = TestWorld.Load("pickup_ifs");
        var definitions = new VehicleDefinition[count];
        var footprints = new Vector2[count];
        for (var i = 0; i < count; i++)
        {
            definitions[i] = definition;
            footprints[i] = new Vector2(definition.Chassis.Width, definition.Chassis.Length);
        }

        var parking = ParkingLayout.Create(footprints, Vector2.Zero, margin: 0.5f);
        return new VehicleFleet(world.World, definitions, parking, (_, _) => 0f);
    }

    private static void Run(TestWorld world, VehicleFleet fleet, float seconds)
    {
        var steps = (int)MathF.Round(seconds / TestWorld.Step);
        for (var i = 0; i < steps; i++)
        {
            fleet.Tick(TestWorld.Step);
        }
    }

    [Fact]
    public void Headlights_OverBudget_SwitchOffTheOldest()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, 3);
        fleet.MaxLitVehicles = 2;
        var v = fleet.Vehicles;

        fleet.SetHeadlights(v[0], true);
        fleet.SetHeadlights(v[1], true);
        fleet.SetHeadlights(v[2], true);

        Assert.False(v[0].HeadlightsOn);
        Assert.True(v[1].HeadlightsOn);
        Assert.True(v[2].HeadlightsOn);
        Assert.Equal(2, fleet.LitCount);
    }

    [Fact]
    public void Headlights_SwitchedOnAgain_BecomeTheNewest()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, 3);
        fleet.MaxLitVehicles = 2;
        var v = fleet.Vehicles;

        fleet.SetHeadlights(v[0], true);
        fleet.SetHeadlights(v[1], true);
        fleet.ToggleHeadlights(v[0]);
        fleet.ToggleHeadlights(v[0]); // Now newer than v[1].
        fleet.SetHeadlights(v[2], true);

        Assert.True(v[0].HeadlightsOn);
        Assert.False(v[1].HeadlightsOn);
        Assert.True(v[2].HeadlightsOn);
    }

    [Fact]
    public void Leave_FreezesWithHandbrakeOnEngineOffLightsKept()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, 2);
        fleet.Enter();
        var vehicle = fleet.Active;
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        fleet.SetHeadlights(vehicle, true);
        Assert.False(vehicle.Frozen);

        fleet.Leave();

        Assert.True(vehicle.Frozen);
        Assert.True(vehicle.HandbrakeEngaged);
        Assert.False(vehicle.EngineRunning);
        Assert.True(vehicle.HeadlightsOn);
    }

    [Fact]
    public void Select_WhileDriving_FreezesThePreviousAndUnfreezesTheNext()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, 2);
        fleet.Enter();
        var first = fleet.Active;

        fleet.SelectNext(1);

        Assert.True(first.Frozen);
        Assert.False(fleet.Active.Frozen);
    }

    [Fact]
    public void FrozenVehicles_FallAsleepAndStayPut()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, 2);
        Run(world, fleet, 4f);

        foreach (var vehicle in fleet.Vehicles)
        {
            Assert.True(vehicle.AtRest);
            vehicle.Interpolate(0f, out var a, out _, new WheelPose[vehicle.Definition.WheelCount]);
            vehicle.Interpolate(1f, out var b, out _, new WheelPose[vehicle.Definition.WheelCount]);
            Assert.Equal(a, b);
        }
    }

    [Fact]
    public void Reset_RestoresTheInitialState()
    {
        using var world = new TestWorld();
        var fleet = CreateFleet(world, 2);
        fleet.Enter();
        fleet.Active.ToggleEngine();
        fleet.SetHeadlights(fleet.Active, true);
        fleet.SelectNext(1);

        fleet.Reset(0);

        Assert.Equal(0, fleet.ActiveIndex);
        Assert.False(fleet.Active.Frozen); // Still driving.
        Assert.True(fleet.Vehicles[1].Frozen);
        Assert.Equal(0, fleet.LitCount);
        foreach (var vehicle in fleet.Vehicles)
        {
            Assert.False(vehicle.EngineRunning);
            Assert.True(vehicle.HandbrakeEngaged);
        }
    }
}
