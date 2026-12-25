using System.Numerics;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class VehicleDynamicsTests
{
    /// <summary>Every vehicle shipped.</summary>
    public static TheoryData<string> Vehicles => ["race_gt3", "suv_compact", "pickup_ifs", "pickup_hd_ifs_leaf", "pickup_hd_coil_leaf", "truck_6x6", "military_10x10", "tractor_4x2", "tractor_6x4", "tractor_low", "rigid_6x4", "van_cargo", "van_camper_4x4"];

    /// <summary>Those with driveline options.</summary>
    public static TheoryData<string> OffRoaders => ["pickup_ifs", "pickup_hd_ifs_leaf", "pickup_hd_coil_leaf", "truck_6x6", "military_10x10"];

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
    public void Handbrake_LoadedNoseDownOnSteepSlope_HoldsTheVehicle(string id)
    {
        using var world = new TestWorld(slopeDegrees: 35f);
        var vehicle = SpawnNoseDown(world, id);
        world.Run(vehicle, 1.5f);
        var settled = vehicle.Body.Position;
        world.Run(vehicle, 5f);

        Assert.True(Vector3.Distance(settled, vehicle.Body.Position) < 0.05f, $"Slid {Vector3.Distance(settled, vehicle.Body.Position):F3} m.");
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Handbrake_PulledWhileRollingDownASlope_StopsAndHoldsTheVehicle(string id)
    {
        using var world = new TestWorld(slopeDegrees: 25f);
        var vehicle = SpawnNoseDown(world, id);
        vehicle.ToggleHandbrake();
        world.Run(vehicle, 0.6f);
        Assert.True(vehicle.ForwardSpeed > 1f);
        vehicle.ToggleHandbrake();
        world.Run(vehicle, 5f);
        var stopped = vehicle.Body.Position;
        world.Run(vehicle, 4f);

        Assert.True(Vector3.Distance(stopped, vehicle.Body.Position) < 0.05f, $"Slid {Vector3.Distance(stopped, vehicle.Body.Position):F3} m.");
    }

    /// <summary>Full of goods, facing down the slope.</summary>
    private static Vehicle SpawnNoseDown(TestWorld world, string id)
    {
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, world.Slope) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        var vehicle = new Vehicle(TestWorld.Load(id), world.World, new Vector3(0f, 0.05f, 0f), rotation);
        vehicle.Cargo.FillTo(1f);
        return vehicle;
    }

    [Theory]
    [InlineData("race_gt3", 170f, 220f)]
    [InlineData("suv_compact", 80f, 130f)]
    [InlineData("pickup_ifs", 60f, 140f)] // A loaded diesel pickup: roughly 0-100 km/h in 10-13 s.
    [InlineData("pickup_hd_ifs_leaf", 60f, 140f)]
    [InlineData("pickup_hd_coil_leaf", 60f, 140f)]
    [InlineData("truck_6x6", 40f, 65f)]
    [InlineData("military_10x10", 40f, 65f)]
    public void FullThrottle_OnFlatGround_AcceleratesThroughTheGearsAndStaysUpright(string id, float slowest, float fastest)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 1f);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 10f);

        var kmh = vehicle.ForwardSpeed * 3.6f;
        Assert.InRange(kmh, slowest, fastest);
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
        world.Run(vehicle, vehicle.Definition.Axles.Length > 2 ? 3f : 2f); // Any longer and it has made a U-turn.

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
    public void Handbrake_Engaged_EngineBouncesOffTheLimiterThenSettlesAtIdle(string id)
    {
        using var world = new TestWorld();
        var definition = TestWorld.Load(id);
        var vehicle = world.Spawn(definition);
        vehicle.ToggleEngine(); // Handbrake still on.
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 3f);
        float low = float.MaxValue, high = 0f, load = 0f;
        for (var i = 0; i < 120; i++)
        {
            world.Run(vehicle, TestWorld.Step);
            low = MathF.Min(low, vehicle.EngineRpm / definition.Powertrain.MaxRpm);
            high = MathF.Max(high, vehicle.EngineRpm / definition.Powertrain.MaxRpm);
            load = MathF.Max(load, vehicle.EngineLoad);
        }

        Assert.InRange(low, 0.84f, 0.9f);
        Assert.InRange(high, 0.94f, 0.99f);
        Assert.InRange(load, 0.1f, 0.6f); // Only its own inertia and friction to overcome.

        vehicle.Controls = VehicleControls.None;
        world.Run(vehicle, 5f);
        Assert.Equal(definition.Powertrain.IdleRpm, vehicle.EngineRpm, tolerance: 2f);
        Assert.False(vehicle.Body.IsActive); // Back to costing nothing.
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Handbrake_ReleasedWhileRevving_LaunchesHarderThanFromIdle(string id)
    {
        foreach (var drive in (ReadOnlySpan<float>)[1f, -1f])
        {
            var idle = Launch(id, drive, revSeconds: 0f);
            var revved = Launch(id, drive, revSeconds: 2f);
            var gain = id switch { "military_10x10" => 1.25f, "tractor_4x2" or "tractor_6x4" or "tractor_low" or "rigid_6x4" or "van_camper_4x4" => 1.2f, _ => 1.35f }; // Heavy: the flywheel weighs less in the launch.
            Assert.True(revved > idle * gain, $"Drive {drive}: {revved:F2} m/s revved, {idle:F2} m/s from idle.");
        }
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Launch_FullThrottle_ShiftsUpWithoutHunting(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        vehicle.ToggleEngine();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 2f);
        vehicle.ToggleHandbrake();
        var gear = vehicle.Gear;
        for (var t = 0f; t < 8f; t += 0.05f)
        {
            world.Run(vehicle, 0.05f);
            Assert.True(vehicle.Gear >= gear, $"Dropped from {gear} to {vehicle.Gear} at {t:F2} s.");
            gear = vehicle.Gear;
            Assert.True(t < 3f || gear >= 2, $"Still in gear {gear} at {t:F2} s.");
        }

        Assert.True(gear >= 3, $"Gear {gear}.");
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Reverse_FlatOutAtTheLimiter_KeepsASteadyLoad(string id)
    {
        using var world = new TestWorld();
        var vehicle = StartDriving(world, id, 1f);
        vehicle.Controls = new VehicleControls { Drive = -1f };
        world.Run(vehicle, 6f); // One gear only: wheels spinning, then rolling, at the limiter.
        var last = vehicle.EngineLoad;
        for (var i = 0; i < 1200; i++)
        {
            world.Run(vehicle, TestWorld.Step);
            Assert.True(MathF.Abs(vehicle.EngineLoad - last) < 0.1f, $"Load jumped from {last:F2} to {vehicle.EngineLoad:F2}.");
            last = vehicle.EngineLoad;
        }
    }

    /// <summary>Speed one second after releasing the handbrake, the pedal held for <paramref name="revSeconds"/> before.</summary>
    private static float Launch(string id, float drive, float revSeconds)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 1f);
        vehicle.ToggleEngine();
        vehicle.Controls = new VehicleControls { Drive = drive };
        world.Run(vehicle, revSeconds);
        vehicle.ToggleHandbrake();
        world.Run(vehicle, 1f);
        Assert.Equal(MathF.Sign(drive), MathF.Sign(vehicle.ForwardSpeed));
        return MathF.Abs(vehicle.ForwardSpeed);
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

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void OffThePedals_ComesToRestWithoutAJolt(string id)
    {
        using var world = new TestWorld();
        var vehicle = StartDriving(world, id, 10f / 3.6f);
        vehicle.Controls = VehicleControls.None;

        var last = vehicle.ForwardSpeed;
        var peak = 0f;
        for (var t = 0f; t < 18f; t += 0.1f)
        {
            world.Run(vehicle, 0.1f);
            peak = MathF.Max(peak, last - vehicle.ForwardSpeed);
            last = vehicle.ForwardSpeed;
        }

        Assert.True(peak / 0.1f < 1.2f, $"Braked at {peak / 0.1f:F2} m/s2.");
        Assert.True(MathF.Abs(vehicle.ForwardSpeed) < 0.02f, $"Still at {vehicle.ForwardSpeed:F2} m/s.");
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Handbrake_PulledAtSpeed_BrakesEveryAxle(string id)
    {
        using var world = new TestWorld();
        var vehicle = StartDriving(world, id, 50f / 3.6f);
        vehicle.Controls = VehicleControls.None;
        var start = vehicle.Body.Position;
        vehicle.ToggleHandbrake();
        world.Run(vehicle, 5f);

        var distance = Vector3.Distance(start, vehicle.Body.Position);
        Assert.True(distance < 22f, $"Stopped in {distance:F1} m.");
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

    [Theory]
    [InlineData(1f, 0f)]
    [InlineData(0f, 1f)]
    [InlineData(-1f, -1f)]
    public void Drop_KeysHeld_ShiftsALittleThenStaysPut(float drive, float steer)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_ifs"));
        vehicle.Unfreeze();
        vehicle.Drop(new Vector3(0f, VehicleFleet.RecoverHeight, 0f), Quaternion.Identity);
        vehicle.Controls = new VehicleControls { Drive = drive, Steer = steer };
        world.Run(vehicle, 0.2f);
        Assert.True(vehicle.Dropping);
        world.Run(vehicle, 2f);

        Assert.False(vehicle.Dropping);
        Assert.False(vehicle.EngineRunning || vehicle.Cranking, "Shifting it started the engine.");
        var position = vehicle.Body.Position;
        var shift = new Vector2(position.X, -position.Z);
        Assert.InRange(shift.Length(), 0.5f, 1.8f);
        Assert.True(Vector2.Dot(Vector2.Normalize(shift), Vector2.Normalize(new Vector2(steer, drive))) > 0.98f, $"Went to {shift}.");
        Assert.True(vehicle.Body.LinearVelocity.Length() < 0.1f);
        Assert.Equal(0f, vehicle.Damage);
    }

    /// <summary>Settled, engine running, handbrake off, accelerated to <paramref name="speed"/> m/s.</summary>
    private static Vehicle StartDriving(TestWorld world, string id, float speed)
    {
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 1f);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        while (vehicle.ForwardSpeed < speed)
        {
            world.Run(vehicle, 0.05f);
        }

        return vehicle;
    }

    [Fact]
    public void Stepping_AfterWarmUp_AllocatesNothing()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_hd_coil_leaf"));
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = 1f, Steer = 0.5f };
        world.Run(vehicle, 1f);

        Allocations.AssertNone(() => world.Run(vehicle, 2f));
    }
}
