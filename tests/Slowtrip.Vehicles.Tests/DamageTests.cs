using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public sealed class DamageTests
{
    private const float WallZ = -60f;

    [Theory]
    [InlineData("race_gt3", 600f)]
    [InlineData("pickup_hd_coil_leaf", 1000f)]
    [InlineData("truck_6x6", 1500f)]
    [InlineData("military_10x10", 2000f)]
    public void Durability_IsTheVehiclesOwn(string id, float points) => Assert.Equal(points, TestWorld.Load(id).Durability);

    /// <summary>However a hit is spread over the steps, it costs the same; a steady push costs nothing.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void Meter_CostsAHitOnce(int steps)
    {
        var meter = new ImpactMeter();
        var cost = 0f;
        for (var i = 0; i < 60; i++)
        {
            cost += meter.Step(i < steps ? (5f / steps) + (ImpactMeter.Fade * TestWorld.Step) : 0f, 1f, 10f, TestWorld.Step);
        }

        Assert.Equal(160f, cost, precision: 2); // 10 * (5 - 1)².
        for (var i = 0; i < 600; i++)
        {
            Assert.Equal(0f, meter.Step(9.81f * TestWorld.Step, 0f, 10f, TestWorld.Step));
        }
    }

    [Fact]
    public void Wall_CostsMoreTheFaster_NothingAtWalkingPace()
    {
        Assert.Equal(0f, Crash(1.4f));
        Assert.InRange(Crash(3f), 1f, 25f);
        Assert.InRange(Crash(6f), 30f, 90f);
        Assert.InRange(Crash(9f), 130f, 230f);
    }

    /// <summary>300 points at 1000, twice that for each 1000 more, whatever parts one impact reaches.</summary>
    [Theory]
    [InlineData("race_gt3", 227f)]
    [InlineData("pickup_hd_coil_leaf", 300f)]
    [InlineData("truck_6x6", 424f)]
    [InlineData("military_10x10", 600f)]
    public void Impact_IsCapped(string id, float most)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        vehicle.Teleport(new Vector3(0f, 40f, 0f), Quaternion.Identity);
        for (var i = 0; i < 10 * 120 && vehicle.ImpactDamage == 0f; i++)
        {
            world.Run(vehicle, TestWorld.Step);
        }

        world.Run(vehicle, 0.2f);
        Assert.Equal(most, vehicle.ImpactDamage, 1f);
    }

    /// <summary>Settling, driving and braking hard on flat ground, then lying on the roof.</summary>
    [Theory]
    [InlineData("pickup_hd_coil_leaf")]
    [InlineData("military_10x10")]
    [InlineData("race_gt3")]
    public void Driving_OnFlatGround_CostsNothing(string id)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        vehicle.Controls = new VehicleControls { Drive = 1f, Steer = 0.3f };
        world.Run(vehicle, 6f);
        vehicle.Controls = new VehicleControls { Drive = -1f };
        world.Run(vehicle, 2f);
        Assert.Equal(0f, vehicle.TotalDamageTaken);

        vehicle.Teleport(new Vector3(0f, vehicle.Definition.Chassis.OverallHeight + 0.1f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI));
        world.Run(vehicle, 5f);
        Assert.Equal(0f, vehicle.TotalDamageTaken);
    }

    [Fact]
    public void Falling_BottomsOut_AndRecoveringIsFree()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_hd_coil_leaf"));
        vehicle.Teleport(new Vector3(0f, 1.5f, 0f), Quaternion.Identity);
        world.Run(vehicle, 3f);
        Assert.Equal(0f, vehicle.Damage);

        vehicle.Teleport(new Vector3(0f, 14f, 0f), Quaternion.Identity); // Lands after 1.7 s.
        world.Run(vehicle, 4f);
        Assert.True(vehicle.Damage > 20f, $"{vehicle.Damage:F0} points.");
    }

    /// <summary>Only the static world costs points.</summary>
    [Fact]
    public void HittingAnotherVehicle_CostsNeitherAnything()
    {
        using var world = new TestWorld();
        var driven = Start(world, "truck_6x6");
        var parked = new Vehicle(TestWorld.Load("pickup_hd_coil_leaf"), world.World, new Vector3(0f, 0.05f, -40f), Quaternion.Identity);
        var steps = (int)(8f / TestWorld.Step);
        for (var i = 0; i < steps; i++)
        {
            driven.Controls = new VehicleControls { Drive = driven.ForwardSpeed < 9f ? 1f : 0f };
            driven.Step(world.World, TestWorld.Step);
            parked.Step(world.World, TestWorld.Step);
            world.World.Step(TestWorld.Step);
            driven.EndStep();
            parked.EndStep();
        }

        Assert.True(parked.Body.Position.Z < -41f, "Never hit.");
        Assert.Equal(0f, driven.Damage);
        Assert.Equal(0f, parked.Damage);
    }

    /// <summary>A cone against the bumper does not cushion a wall.</summary>
    [Fact]
    public void LightProp_CostsNothing_AndDoesNotHideAWall()
    {
        Assert.Equal(0f, Crash(9f, wall: false, prop: true));
        Assert.InRange(Crash(9f, prop: true), 130f, 230f);
    }

    /// <summary>However close to the end: from 998 too, one point is left.</summary>
    [Theory]
    [InlineData(970f)]
    [InlineData(998f)]
    [InlineData(998.9f)]
    public void FatalHit_LeavesALastChance_TheNextOneBreaksTheEngine(float damage)
    {
        using var world = new TestWorld();
        AddWall(world);
        var vehicle = Start(world, "pickup_hd_coil_leaf");
        DriveIntoWall(world, vehicle, 8f, damageBefore: damage); // Not sooner: it would stall on the way.
        Assert.Equal(999f, vehicle.Damage);
        Assert.False(vehicle.EngineBroken);

        vehicle.ResetState(new Vector3(0f, 0.05f, 0f), Quaternion.Identity);
        world.Run(vehicle, 2f);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        DriveIntoWall(world, vehicle, 8f, damageBefore: 999f);
        Assert.True(vehicle.EngineBroken);
        Assert.False(vehicle.EngineRunning);
        vehicle.ToggleEngine();
        Assert.False(vehicle.EngineRunning);

        vehicle.Repair();
        Assert.Equal(0f, vehicle.Damage);
        vehicle.ToggleEngine();
        Assert.True(vehicle.EngineRunning);
    }

    [Fact]
    public void WornEngine_Stalls_MoreAndMore_AndRestarts()
    {
        Assert.Equal(0, Stalls(0.79f));
        var worn = Stalls(0.8f);
        var last = Stalls(0.99f);
        Assert.InRange(worn, 10, 22); // Every 40 s on average, over 10 min.
        Assert.InRange(last, 45, 80); // Every 10 s.

        static int Stalls(float level)
        {
            using var world = new TestWorld();
            var vehicle = world.Spawn(TestWorld.Load("pickup_ifs"));
            vehicle.SetDamage(level * vehicle.Definition.Durability);
            vehicle.ToggleEngine();
            var stalls = 0;
            for (var i = 0; i < 6000; i++)
            {
                vehicle.SetFuel(50f);
                vehicle.Step(world.World, 0.1f); // The engine only: no physics step.
                if (vehicle.Stalled)
                {
                    stalls++;
                    vehicle.ToggleEngine();
                    Assert.True(vehicle.EngineRunning);
                    Assert.False(vehicle.Stalled);
                }
            }

            return stalls;
        }
    }

    [Fact]
    public void WornEngine_IsWeaker()
    {
        var intact = SpeedAfter(0f);
        var worn = SpeedAfter(0.8f);
        var last = SpeedAfter(0.99f);
        Assert.True(worn < 0.97f * intact, $"{worn:F1} against {intact:F1} m/s.");
        Assert.True(last < 0.85f * worn, $"{last:F1} against {worn:F1} m/s.");

        static float SpeedAfter(float level)
        {
            using var world = new TestWorld();
            var vehicle = Start(world, "truck_6x6");
            vehicle.SetDamage(level * vehicle.Definition.Durability);
            vehicle.Controls = new VehicleControls { Drive = 1f };
            world.Run(vehicle, 4.5f); // Before the soonest stall.
            Assert.True(vehicle.EngineRunning);
            return vehicle.ForwardSpeed;
        }
    }

    [Fact]
    public void SetDamage_StaysWithinTheDurability_AndResetRepairs()
    {
        using var world = new TestWorld();
        var vehicle = Start(world, "pickup_ifs");
        vehicle.SetDamage(1e6f);
        Assert.Equal(1f, vehicle.DamageLevel);
        Assert.False(vehicle.EngineRunning);
        vehicle.ResetState(Vector3.Zero, Quaternion.Identity);
        Assert.Equal(0f, vehicle.Damage);
    }

    [Fact]
    public void Measuring_AllocatesNothing()
    {
        using var world = new TestWorld();
        var vehicle = Start(world, "pickup_ifs");
        vehicle.SetDamage(800f);
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 1f);
        Allocations.AssertNone(() => world.Run(vehicle, 1f));
    }

    private static Vehicle Start(TestWorld world, string id)
    {
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 2f);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        return vehicle;
    }

    /// <param name="prop">With a 7 kg box standing right before the wall.</param>
    private static float Crash(float speed, bool wall = true, bool prop = false)
    {
        using var world = new TestWorld();
        if (wall)
        {
            AddWall(world);
        }

        var vehicle = Start(world, "pickup_hd_coil_leaf");
        if (prop)
        {
            var box = new DynamicBodyDesc([new ColliderBox(Vector3.Zero, new Vector3(0.2f, 0.35f, 0.2f))], [], Vector3.Zero, 7f, new Vector3(0.4f, 0.7f, 0.4f), 0.5f);
            _ = new PropBodies(world.World, box, [new Vector3(0f, 0.36f, WallZ + 0.4f)]);
        }

        if (wall)
        {
            DriveIntoWall(world, vehicle, speed);
            return vehicle.Damage;
        }

        for (var i = 0; i < 12 * 120; i++)
        {
            vehicle.Controls = new VehicleControls { Drive = vehicle.ForwardSpeed < speed ? 1f : 0f };
            world.Run(vehicle, TestWorld.Step);
        }

        Assert.True(vehicle.Body.Position.Z < WallZ - 5f, "Never reached the prop.");
        return vehicle.Damage;
    }

    /// <summary>Until a second after the vehicle is stopped by the wall.</summary>
    private static void DriveIntoWall(TestWorld world, Vehicle vehicle, float speed, float damageBefore = 0f)
    {
        var fastest = 0f;
        for (var i = 0; i < 60 * 120 && (fastest < 0.9f * speed || vehicle.ForwardSpeed > 0.3f); i++)
        {
            vehicle.Controls = new VehicleControls { Drive = vehicle.ForwardSpeed < speed ? 1f : 0f };
            world.Run(vehicle, TestWorld.Step);
            if (fastest < 0.9f * speed && vehicle.ForwardSpeed >= 0.9f * speed)
            {
                vehicle.SetDamage(damageBefore);
            }

            fastest = MathF.Max(fastest, vehicle.ForwardSpeed);
        }

        Assert.True(fastest >= 0.9f * speed, "Never got to speed.");
        vehicle.Controls = VehicleControls.None;
        world.Run(vehicle, 1f);
    }

    private static void AddWall(TestWorld world) => world.World.AddStaticMesh(
        [new(-20f, 0f, WallZ), new(20f, 0f, WallZ), new(-20f, 5f, WallZ), new(20f, 5f, WallZ)], [0, 1, 3, 0, 3, 2]);
}
