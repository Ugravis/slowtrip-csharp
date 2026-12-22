using System.Numerics;
using System.Text;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>What the trucks and the race car bring: the bogie, loads over many axles, rear steering, downforce.</summary>
public class MultiAxleTests
{
    private const float Degrees = 180f / MathF.PI;

    [Theory]
    [MemberData(nameof(VehicleDynamicsTests.Vehicles), MemberType = typeof(VehicleDynamicsTests))]
    public void Parked_OnFlatGround_StandsLevelOnItsStaticLoads(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 5f);

        vehicle.Attitude(out var pitch, out var roll);
        Assert.InRange(pitch * Degrees, -0.4f, 0.4f);
        Assert.InRange(roll * Degrees, -0.1f, 0.1f);
        Assert.False(vehicle.Body.IsActive);
        for (var i = 0; i < vehicle.Wheels.Length; i++)
        {
            Assert.InRange(vehicle.Wheels[i].Load / vehicle.Layout[i].StaticLoad, 0.93f, 1.07f);
        }
    }

    /// <summary>The 10x10 rides above the race car's body: its wheels alone meet the car, and must push it, not run through it.</summary>
    [Theory]
    [InlineData("military_10x10", 2.6f)]
    [InlineData("truck_6x6", 2.4f)]
    public void DrivingOverAParkedCarsBonnet_WheelsPushIt(string id, float bonnet)
    {
        using var world = new TestWorld();
        var truck = world.Spawn(TestWorld.Load(id));
        var car = new Vehicle(TestWorld.Load("race_gt3"), world.World, new Vector3(bonnet, 0.05f, -14f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f));
        Run(world, truck, car, 2f);
        var parked = car.Body.Position;
        truck.ToggleEngine();
        truck.ToggleHandbrake();
        var deepest = 0f;
        for (var i = 0; i < 120 * 8; i++)
        {
            truck.Controls = new VehicleControls { Drive = truck.ForwardSpeed < 3f ? 0.6f : 0f };
            Run(world, truck, car, TestWorld.Step);
            deepest = MathF.Max(deepest, WheelDepth(truck, car));
        }

        Assert.True(Vector3.Distance(parked, car.Body.Position) > 1f, "The car was not pushed.");
        Assert.True(deepest < 0.12f, $"A wheel went {deepest:F2} m into the car.");
    }

    /// <summary>Trucks lean out of a turn like any other vehicle, a few degrees at the limit.</summary>
    [Theory]
    [InlineData("truck_6x6")]
    [InlineData("military_10x10")]
    [InlineData("pickup_hd_coil_leaf")]
    public void HardTurn_LeansOutwards(string id)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        Drive(world, vehicle, 40f, steer: 0f, seconds: 12f);
        Drive(world, vehicle, 40f, steer: 1f, seconds: 6f);

        vehicle.Attitude(out _, out var roll);
        Assert.InRange(-roll * Degrees, 2f, 6f);
    }

    /// <summary>Up a steep slope in low range, the gearbox settles in a gear that holds instead of shifting back and forth.</summary>
    [Theory]
    [MemberData(nameof(VehicleDynamicsTests.OffRoaders), MemberType = typeof(VehicleDynamicsTests))]
    public void LowRange_SteepClimb_DoesNotHunt(string id)
    {
        foreach (var slope in (ReadOnlySpan<float>)[30f, 35f, 40f])
        {
            using var world = new TestWorld(slope);
            var vehicle = world.Spawn(TestWorld.Load(id));
            world.Run(vehicle, 1.5f);
            vehicle.ToggleFourWheelDrive();
            vehicle.ToggleDiffLock();
            vehicle.ToggleLowRange();
            vehicle.ToggleEngine();
            vehicle.ToggleHandbrake();
            vehicle.Controls = new VehicleControls { Drive = 1f };
            world.Run(vehicle, 8f);
            var downshifts = 0;
            var gear = vehicle.Gear;
            for (var i = 0; i < 120 * 6; i++)
            {
                world.Run(vehicle, TestWorld.Step);
                downshifts += vehicle.Gear < gear ? 1 : 0;
                gear = vehicle.Gear;
            }

            Assert.True(downshifts <= 1, $"{downshifts} downshifts at {slope} degrees.");
            Assert.True(vehicle.ForwardSpeed > 1.5f, $"{vehicle.ForwardSpeed:F1} m/s at {slope} degrees.");
        }
    }

    [Theory]
    [MemberData(nameof(VehicleDynamicsTests.OffRoaders), MemberType = typeof(VehicleDynamicsTests))]
    public void LowRange_EngagedAtRest_StartsInFirst(string id)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        vehicle.ToggleLowRange();
        world.Run(vehicle, 0.1f);

        Assert.Equal(1, vehicle.Gear);
    }

    [Fact]
    public void WheelBoxes_LeaveTheGroundToTheWheels()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("military_10x10"));
        world.Run(vehicle, 3f);
        vehicle.TirePressureTarget = TirePressure.Min; // Sinks on its tires: wheel boxes below the ground.
        world.Run(vehicle, 20f);

        var carried = 0f;
        foreach (ref readonly var w in vehicle.Wheels)
        {
            carried += w.Load;
        }

        Assert.InRange(carried / (vehicle.Definition.Mass * 9.81f), 0.97f, 1.03f);
    }

    /// <summary>One axle of the tandem up on a block: the bogie still shares the load, two separate axles do not.</summary>
    [Fact]
    public void Bogie_OneAxleRaised_KeepsBothAxlesLoaded()
    {
        var bogie = TestWorld.Load("truck_6x6");
        var separate = bogie with
        {
            Axles = Array.ConvertAll(bogie.Axles, a => a.Suspension.Kind == SuspensionKind.Bogie
                ? a with { Suspension = a.Suspension with { Kind = SuspensionKind.SolidAxle } }
                : a),
        };
        foreach (var raised in (ReadOnlySpan<int>)[1, 2])
        {
            var shared = RaisedAxleShare(bogie, raised);
            var alone = RaisedAxleShare(separate, raised);
            Assert.InRange(shared, 0.45f, 0.55f);
            Assert.True(alone > 0.6f, $"Separate axles: {alone:P0} on the raised one.");
        }
    }

    /// <summary>A trench under one axle of the tandem: it hangs on its stop, the vehicle rests on the others, still.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Bogie_OneAxleOverATrench_HangsAndSettles(int axle)
    {
        var definition = TestWorld.Load("truck_6x6");
        var z = -definition.Axles[axle].Forward;
        using var world = new TestWorld(0f, [new GroundHole(-3f, 3f, z - 0.65f, z + 0.65f)]);
        var vehicle = world.Spawn(definition);
        world.Run(vehicle, 6f);
        var before = vehicle.Body.Position;
        world.Run(vehicle, 2f);

        Assert.True(Vector3.Distance(before, vehicle.Body.Position) < 0.002f, "Still moving.");
        Assert.False(vehicle.Wheels[axle * 2].InContact);
        var other = axle == 1 ? 2 : 1;
        Assert.True(vehicle.Wheels[axle * 2].Compression < vehicle.Wheels[other * 2].Compression - 0.1f);
        Assert.True(Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation).Y > 0.98f);
    }

    /// <summary>Dropped, both axles in the air then landing: no chatter of the coupled springs.</summary>
    [Fact]
    public void Bogie_Dropped_LandsAndSleeps()
    {
        using var world = new TestWorld();
        var vehicle = new Vehicle(TestWorld.Load("truck_6x6"), world.World, new Vector3(0f, 1f, 0f), Quaternion.Identity);
        world.Run(vehicle, 0.3f);
        foreach (ref readonly var w in vehicle.Wheels[2..])
        {
            Assert.False(w.InContact);
            Assert.Equal(0f, w.Load);
        }

        world.Run(vehicle, 8f);
        Assert.False(vehicle.Body.IsActive);
        Assert.InRange(vehicle.Body.Position.Y, -0.04f, 0.04f);
    }

    [Fact]
    public void RearSteer_AtLowSpeed_TurnsTighter()
    {
        var on = TurnRadius(rearSteer: true);
        var off = TurnRadius(rearSteer: false);
        Assert.True(on < 0.78f * off, $"{on:F1} m with it, {off:F1} m without.");
    }

    [Fact]
    public void RearSteer_OnByDefault_CounterSteersThenCutsOutWithSpeed()
    {
        using var world = new TestWorld();
        var vehicle = Start(world, "military_10x10");
        Assert.True(vehicle.RearSteer);
        Drive(world, vehicle, 10f, steer: 1f, seconds: 6f);
        Assert.True(vehicle.Wheels[0].Steer > 0.3f);
        Assert.True(vehicle.Wheels[8].Steer < -0.2f, $"Rearmost at {vehicle.Wheels[8].Steer * Degrees:F1}°.");
        Assert.True(vehicle.Wheels[8].Steer < vehicle.Wheels[6].Steer && vehicle.Wheels[6].Steer < vehicle.Wheels[4].Steer);
        Assert.False(vehicle.RearSteerSuspended);

        Drive(world, vehicle, 40f, steer: 0f, seconds: 12f);
        Drive(world, vehicle, 40f, steer: 1f, seconds: 1f);
        Assert.True(vehicle.RearSteer && vehicle.RearSteerSuspended);
        Assert.True(vehicle.Wheels[0].Steer > 0.01f);
        foreach (ref readonly var w in vehicle.Wheels[4..])
        {
            Assert.Equal(0f, w.Steer);
        }
    }

    [Fact]
    public void Downforce_AtSpeed_LoadsTheTires()
    {
        using var world = new TestWorld();
        var vehicle = Start(world, "race_gt3");
        Drive(world, vehicle, 180f, steer: 0f, seconds: 16f);
        var load = 0f;
        foreach (ref readonly var w in vehicle.Wheels)
        {
            load += w.Load;
        }

        var weight = vehicle.Definition.Mass * 9.81f;
        Assert.True(load > 1.25f * weight, $"{load / weight:F2} times its weight at {vehicle.ForwardSpeed * 3.6f:F0} km/h.");
    }

    [Theory]
    [InlineData("race_gt3")]
    [InlineData("suv_compact")]
    public void RoadCars_HaveNoDrivelineOptions(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        vehicle.ToggleFourWheelDrive();
        vehicle.ToggleDiffLock();
        vehicle.ToggleLowRange();
        vehicle.ToggleRearSteer();
        Assert.False(vehicle.FourWheelDrive || vehicle.DiffLocked || vehicle.LowRangeRequested || vehicle.RearSteer);
    }

    [Theory]
    [InlineData("truck_6x6")]
    [InlineData("military_10x10")]
    public void Stepping_AfterWarmUp_AllocatesNothing(string id)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        Drive(world, vehicle, 15f, steer: 0.5f, seconds: 1f);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Drive(world, vehicle, 15f, steer: 0.5f, seconds: 2f);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Theory]
    [InlineData("truck_6x6", "\"kind\": \"SolidAxle\"", "\"kind\": \"Bogie\"")] // Three in a row: one has no partner.
    [InlineData("military_10x10", "\"pivotForward\": -0.45", "\"pivotForward\": -1.5")] // Behind a rear-steered axle.
    [InlineData("military_10x10", "\"offSpeed\": 8.3", "\"offSpeed\": 5")]
    public void Parse_InconsistentAxles_Throws(string id, string valid, string broken)
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Vehicles", id + ".json"));
        Assert.Contains(valid, json, StringComparison.Ordinal);
        json = json.Replace(valid, broken, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => VehicleDefinitionLoader.Parse(Encoding.UTF8.GetBytes(json)));
    }

    /// <summary>Share of the tandem's load on its axle <paramref name="raised"/>, parked with that one on a 15 cm block.</summary>
    private static float RaisedAxleShare(VehicleDefinition definition, int raised)
    {
        const float Height = 0.15f;
        using var world = new TestWorld();
        var z = -definition.Axles[raised].Forward;
        Vector3[] top = [new(-2f, Height, z - 0.5f), new(2f, Height, z - 0.5f), new(-2f, Height, z + 0.5f), new(2f, Height, z + 0.5f)];
        world.World.AddStaticMesh(top, [0, 2, 1, 1, 2, 3]);
        var vehicle = new Vehicle(definition, world.World, new Vector3(0f, 0.25f, 0f), Quaternion.Identity);
        world.Run(vehicle, 6f);
        var other = raised == 1 ? 2 : 1;
        var on = vehicle.Wheels[raised * 2].Load + vehicle.Wheels[(raised * 2) + 1].Load;
        return on / (on + vehicle.Wheels[other * 2].Load + vehicle.Wheels[(other * 2) + 1].Load);
    }

    private static float TurnRadius(bool rearSteer)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, "military_10x10");
        if (!rearSteer)
        {
            vehicle.ToggleRearSteer();
        }

        Drive(world, vehicle, 10f, steer: 1f, seconds: 6f);
        float speed = 0f, yaw = 0f;
        for (var i = 0; i < 120; i++)
        {
            Drive(world, vehicle, 10f, steer: 1f, TestWorld.Step);
            speed += vehicle.Body.LinearVelocity.Length();
            yaw += MathF.Abs(vehicle.Body.AngularVelocity.Y);
        }

        return speed / yaw;
    }

    private static Vehicle Start(TestWorld world, string id)
    {
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 1f);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        return vehicle;
    }

    private static void Drive(TestWorld world, Vehicle vehicle, float kmh, float steer, float seconds)
    {
        var steps = (int)MathF.Round(seconds / TestWorld.Step);
        for (var i = 0; i < steps; i++)
        {
            vehicle.Controls = new VehicleControls { Drive = Math.Clamp(((kmh / 3.6f) - vehicle.ForwardSpeed) * 0.5f, 0f, 1f), Steer = steer };
            world.Run(vehicle, TestWorld.Step);
        }
    }

    private static void Run(TestWorld world, Vehicle first, Vehicle second, float seconds)
    {
        var steps = (int)MathF.Round(seconds / TestWorld.Step);
        for (var i = 0; i < steps; i++)
        {
            first.Step(world.World, TestWorld.Step);
            second.Step(world.World, TestWorld.Step);
            world.World.Step(TestWorld.Step);
            first.EndStep();
            second.EndStep();
        }
    }

    /// <summary>How far the hub-height front, rear and side points of <paramref name="vehicle"/>'s wheels are inside the body of <paramref name="other"/>.</summary>
    private static float WheelDepth(Vehicle vehicle, Vehicle other)
    {
        var toOther = Quaternion.Inverse(other.Body.Rotation);
        var depth = 0f;
        foreach (var wheel in vehicle.WheelColliders)
        {
            for (var i = 0; i < 27; i++)
            {
                var offset = new Vector3((i % 3) - 1, (i / 3 % 3) - 1, (i / 9) - 1) * wheel.HalfExtents;
                var world = vehicle.Body.Position + Vector3.Transform(wheel.Center + offset, vehicle.Body.Rotation);
                var point = Vector3.Transform(world - other.Body.Position, toOther);
                foreach (var box in other.Colliders)
                {
                    var inside = box.HalfExtents - Vector3.Abs(point - box.Center);
                    depth = MathF.Max(depth, MathF.Min(inside.X, MathF.Min(inside.Y, inside.Z)));
                }
            }
        }

        return depth;
    }
}
