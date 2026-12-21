using System.Numerics;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class VehicleDynamicsTests
{
    public static TheoryData<string> Vehicles => ["pickup_ifs", "pickup_hd_ifs_coil", "pickup_hd_ifs_leaf", "pickup_hd_coil", "pickup_hd_leaf"];

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Parked_OnFlatGround_SettlesAtRideHeightAndCarriesItsWeight(string id)
    {
        using var world = new TestWorld();
        var definition = TestWorld.Load(id);
        var vehicle = world.Spawn(definition);
        world.Run(vehicle, 4f);

        Assert.InRange(vehicle.Body.Position.Y, -0.04f, 0.04f); // Origin at nominal ride height.
        Assert.True(vehicle.Body.LinearVelocity.Length() < 0.02f);
        var load = 0f;
        foreach (var w in vehicle.Wheels)
        {
            Assert.True(w.InContact);
            load += w.Load;
        }

        Assert.Equal(definition.Mass * 9.81f, load, tolerance: definition.Mass * 9.81f * 0.03f);
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Handbrake_OnSteepSlope_HoldsTheVehicle(string id)
    {
        using var world = new TestWorld(slopeDegrees: 20f);
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 1.5f);
        var settled = vehicle.Body.Position;
        world.Run(vehicle, 5f);

        Assert.True(Vector3.Distance(settled, vehicle.Body.Position) < 0.03f, $"Slid {Vector3.Distance(settled, vehicle.Body.Position):F3} m.");
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void FullThrottle_OnFlatGround_AcceleratesThroughTheGearsAndStaysUpright(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 1f);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 10f);

        var kmh = vehicle.ForwardSpeed * 3.6f;
        Assert.InRange(kmh, 60f, 140f); // A loaded diesel pickup: roughly 0-100 km/h in 10-13 s.
        Assert.True(vehicle.Gear >= 3, $"Gear {vehicle.Gear}.");
        Assert.True(Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation).Y > 0.98f);
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void ReverseAxis_AtRest_BacksUp(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 1f);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = -1f };
        world.Run(vehicle, 3f);

        Assert.Equal(-1, vehicle.Gear);
        Assert.True(vehicle.ForwardSpeed < -2f, $"Speed {vehicle.ForwardSpeed:F2} m/s.");
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void SteerRight_WhileDriving_TurnsRight(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 1f);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = 0.6f, Steer = 1f };
        world.Run(vehicle, 4f);

        // Started facing -Z: a right turn swings the heading towards +X.
        var heading = Vector3.Transform(-Vector3.UnitZ, vehicle.Body.Rotation);
        Assert.True(heading.X > 0.5f, $"Heading {heading}.");
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Handbrake_Engaged_KeepsTheVehicleParkedUnderThrottle(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        vehicle.ToggleEngine(); // Handbrake still on.
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 4f);

        Assert.True(MathF.Abs(vehicle.Body.Position.Z) < 0.05f, $"Moved {vehicle.Body.Position.Z:F2} m.");
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void ThrottleReleased_OnFlatGround_ComesToRestAndStays(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        while (vehicle.ForwardSpeed < 20f / 3.6f)
        {
            world.Run(vehicle, 0.1f);
        }

        vehicle.Controls = VehicleControls.None;
        world.Run(vehicle, 20f);
        var stopped = vehicle.Body.Position;
        world.Run(vehicle, 3f);

        Assert.True(MathF.Abs(vehicle.ForwardSpeed) < 0.05f, $"Still at {vehicle.ForwardSpeed:F2} m/s.");
        Assert.True(Vector3.Distance(stopped, vehicle.Body.Position) < 0.02f, "Crept after stopping.");
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Handbrake_PulledWhileDrivingStraight_StopsWithoutSpinning(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        while (vehicle.ForwardSpeed < 50f / 3.6f)
        {
            world.Run(vehicle, 0.1f);
        }

        vehicle.Controls = VehicleControls.None;
        vehicle.ToggleHandbrake();
        world.Run(vehicle, 6f);

        var heading = Vector3.Transform(-Vector3.UnitZ, vehicle.Body.Rotation);
        var yawDegrees = MathF.Atan2(heading.X, -heading.Z) * 180f / MathF.PI;
        Assert.True(MathF.Abs(yawDegrees) < 15f, $"Yawed {yawDegrees:F1} deg.");
        Assert.True(vehicle.Body.LinearVelocity.Length() < 0.3f, $"Still at {vehicle.Body.LinearVelocity.Length():F2} m/s.");
    }

    [Fact]
    public void Recover_OverturnedVehicle_DropsUprightAndLandsOnItsWheels()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_ifs"));
        vehicle.Teleport(new Vector3(3f, 1.5f, 2f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 2.8f) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.7f));
        world.Run(vehicle, 2f);

        var parking = Slowtrip.Vehicles.Parking.ParkingLayout.Create([new Vector2(2f, 5f)], Vector2.Zero, 0.5f);
        var fleet = new VehicleFleet(world.World, [], parking, (_, _) => 0f);
        fleet.Recover(vehicle);
        Assert.Equal(VehicleFleet.RecoverHeight, vehicle.Body.Position.Y, precision: 3);
        world.Run(vehicle, 3f);

        Assert.True(Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation).Y > 0.99f);
        foreach (var w in vehicle.Wheels)
        {
            Assert.True(w.InContact);
        }
    }

    [Fact]
    public void Stepping_AfterWarmUp_AllocatesNothing()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_hd_leaf"));
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = 1f, Steer = 0.5f };
        world.Run(vehicle, 1f);

        var before = GC.GetAllocatedBytesForCurrentThread();
        world.Run(vehicle, 2f);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
