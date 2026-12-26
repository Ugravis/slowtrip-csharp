using System.Numerics;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class RescueTests
{
    private const float Half = 1000f; // TestWorld's ground.
    private static readonly MapBounds Bounds = new(new Vector2(-Half), new Vector2(Half), 0f);

    private static VehicleFleet Create(TestWorld world, int count = 1)
    {
        var definition = TestWorld.Load("pickup_ifs");
        var footprint = new Vector2(definition.Chassis.Width, definition.Chassis.Length);
        var parking = ParkingLayout.Create([.. Enumerable.Repeat(footprint, count)], Vector2.Zero, 3f);
        var fleet = new VehicleFleet(world.World, [.. Enumerable.Repeat(definition, count)], parking, (_, _) => 0f) { Bounds = Bounds };
        fleet.Enter();
        return fleet;
    }

    private static void Run(VehicleFleet fleet, float seconds)
    {
        for (var i = 0; i < (int)MathF.Round(seconds / TestWorld.Step); i++)
        {
            fleet.Tick(TestWorld.Step);
        }
    }

    private static void AssertStandsAt(Vehicle vehicle, float x, float z, float tolerance = 1f)
    {
        Assert.InRange(vehicle.Body.Position.X, x - tolerance, x + tolerance);
        Assert.InRange(vehicle.Body.Position.Z, z - tolerance, z + tolerance);
        Assert.InRange(vehicle.Body.Position.Y, -0.3f, 0.3f);
        Assert.True(Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation).Y > 0.99f);
    }

    [Fact]
    public void Fallen_ComesBackWhereItLastStood_Undamaged()
    {
        using var world = new TestWorld();
        var fleet = Create(world);
        fleet.Place(fleet.Active, new Vector2(900f, 50f), Vector2.UnitX);
        Run(fleet, 1f);
        fleet.Active.Teleport(new Vector3(Half + 20f, 0f, 50f), fleet.Active.Body.Rotation);
        Run(fleet, 4f);

        AssertStandsAt(fleet.Active, 900f, 50f);
        Assert.Equal(1, fleet.DriverRescues);
        Assert.Equal(0f, fleet.Active.Damage);
    }

    [Fact]
    public void DrivenOverTheEdge_ComesBackInside()
    {
        using var world = new TestWorld();
        var fleet = Create(world);
        fleet.Place(fleet.Active, new Vector2(Half - 40f, 0f), Vector2.UnitX);
        fleet.Active.Body.SetVelocity(new Vector3(25f, 0f, 0f), Vector3.Zero);
        fleet.Active.Controls = new VehicleControls { Drive = 1f };
        for (var t = 0f; t < 8f && fleet.DriverRescues == 0; t += TestWorld.Step)
        {
            fleet.Tick(TestWorld.Step);
        }

        Assert.Equal(1, fleet.DriverRescues);
        fleet.Active.Controls = default;
        Run(fleet, 2f);
        Assert.InRange(fleet.Active.Body.Position.X, Half - 41f, Half - 9f);
        Assert.InRange(fleet.Active.Body.Position.Y, -0.3f, 0.3f);
    }

    [Fact]
    public void Fallen_WithoutASafePlace_ComesBackInsideTheNearestEdge()
    {
        using var world = new TestWorld();
        var fleet = Create(world);
        fleet.Active.Teleport(new Vector3(Half + 20f, -30f, 50f), Quaternion.Identity);
        Run(fleet, 3f);

        Assert.InRange(fleet.Active.Body.Position.X, Half - 20f, Half - 10f);
        Assert.InRange(fleet.Active.Body.Position.Y, -0.3f, 0.3f);
        Assert.True(Vector3.Transform(-Vector3.UnitZ, fleet.Active.Body.Rotation).X < -0.9f); // Facing the centre.
        Assert.Equal(0f, fleet.Active.Damage);
    }

    [Fact]
    public void Fallen_PlaceTakenSince_ComesBackBesideIt()
    {
        using var world = new TestWorld();
        var fleet = Create(world, 2);
        fleet.Place(fleet.Active, new Vector2(500f, 0f), Vector2.UnitX);
        Run(fleet, 1f);
        fleet.Active.Teleport(new Vector3(Half + 20f, 0f, 0f), Quaternion.Identity);
        fleet.Place(fleet.Vehicles[1], new Vector2(500f, 0f), Vector2.UnitX);
        Run(fleet, 5f);

        AssertStandsAt(fleet.Vehicles[1], 500f, 0f);
        Assert.InRange(Vector3.Distance(fleet.Active.Body.Position, fleet.Vehicles[1].Body.Position), 5f, 25f);
        Assert.InRange(fleet.Active.Body.Position.Y, -0.3f, 0.3f);
    }

    [Fact]
    public void Fallen_NobodyAtTheWheel_ComesBackWithoutTellingTheDriver()
    {
        using var world = new TestWorld();
        var fleet = Create(world, 2);
        var other = fleet.Vehicles[1];
        fleet.Place(other, new Vector2(500f, 0f), Vector2.UnitX);
        Run(fleet, 1f);
        other.Teleport(new Vector3(0f, 0f, -Half - 20f), Quaternion.Identity);
        Run(fleet, 4f);

        AssertStandsAt(other, 500f, 0f);
        Assert.Equal(0, fleet.DriverRescues);
    }

    [Fact]
    public void Recover_OffTheMap_ComesBackAtOnce()
    {
        using var world = new TestWorld();
        var fleet = Create(world);
        fleet.Place(fleet.Active, new Vector2(900f, 50f), Vector2.UnitX);
        Run(fleet, 1f);
        fleet.Active.Teleport(new Vector3(Half + 2f, 0f, 50f), Quaternion.Identity);
        fleet.Recover(fleet.Active);
        Run(fleet, 1f);

        AssertStandsAt(fleet.Active, 900f, 50f);
    }

    [Fact]
    public void Fallen_WithATrailer_ComeBackTogether()
    {
        using var world = new TestWorld();
        var fleet = TrailerTests.Create(world, "pickup_hd_coil_leaf", "trailer_compact", 0.1f, 0f);
        fleet.Bounds = Bounds;
        Run(fleet, 3f);
        Assert.True(fleet.ToggleTrailer());
        Run(fleet, 3f);
        var trailer = Assert.IsType<Vehicle>(fleet.Active.Trailer);
        fleet.Place(fleet.Active, new Vector2(900f, 0f), Vector2.UnitX);
        Run(fleet, 1f);
        fleet.Bounds = null; // Not seen on the way.
        fleet.Place(fleet.Active, new Vector2(Half + 40f, 0f), Vector2.UnitX);
        fleet.Bounds = Bounds;
        Run(fleet, 5f);

        Assert.Same(trailer, fleet.Active.Trailer);
        AssertStandsAt(fleet.Active, 900f, 0f);
        Assert.InRange(trailer.Body.Position.X, 885f, 900f);
        Assert.InRange(trailer.Body.Position.Y, -0.5f, 0.5f);
        Assert.Equal(1, fleet.DriverRescues);
    }

    [Fact]
    public void Rescue_AllocatesNothing()
    {
        using var world = new TestWorld();
        var fleet = Create(world, 2);
        Run(fleet, 1f);
        Allocations.AssertNone(() =>
        {
            fleet.Active.Teleport(new Vector3(Half + 20f, -30f, 0f), Quaternion.Identity);
            Run(fleet, 1f);
        });
        Assert.True(fleet.DriverRescues > 0);
    }
}
