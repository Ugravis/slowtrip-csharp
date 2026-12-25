using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Sim.Cargo;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>What goods do to a vehicle: mass, balance, springs, performance.</summary>
public class CargoLoadTests
{
    public static TheoryData<string> Vehicles =>
        ["race_gt3", "suv_compact", "pickup_ifs", "pickup_hd_ifs_leaf", "pickup_hd_coil_leaf", "truck_6x6", "military_10x10", "van_cargo", "van_camper_4x4"];

    /// <summary>Fully loaded at rest: the wheels carry it all, upright, off the bump stops, undamaged.</summary>
    [Theory]
    [MemberData(nameof(Vehicles))]
    public void FullLoad_RestsOnTheWheels(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 2f);
        var height = vehicle.Body.Position.Y;
        vehicle.Cargo.FillTo(1f);
        world.Run(vehicle, 4f);

        Assert.Equal(vehicle.Definition.Mass + vehicle.Cargo.Contents.Weight, vehicle.Mass);
        Assert.Equal(vehicle.Mass, vehicle.Body.Mass);
        Assert.InRange(vehicle.Cargo.WeightShare, 0.9f, 1f);
        var load = 0f;
        foreach (ref readonly var wheel in vehicle.Wheels)
        {
            load += wheel.Load;
            Assert.Equal(0f, wheel.BumpForce);
        }

        Assert.Equal(vehicle.Mass * 9.81f, load, tolerance: 0.02f * load);
        Assert.InRange(height - vehicle.Body.Position.Y, 0.001f, 0.07f);
        Assert.True(Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation).Y > 0.995f);
        Assert.Equal(0f, vehicle.Damage);
    }

    /// <summary>
    /// The load leveler: each axle goes down by about 30 % of what its own springs would give, the body stays about level,
    /// and unloading puts back the ride height of the empty vehicle.
    /// </summary>
    [Theory]
    [MemberData(nameof(Vehicles))]
    public void FullLoad_SquatsALittle_AndStaysLevel(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 4f);
        var height = vehicle.Body.Position.Y;
        var pitch = Pitch();
        var axles = vehicle.Definition.Axles;
        var empty = vehicle.Wheels.ToArray();
        vehicle.Cargo.FillTo(1f);
        world.Run(vehicle, 4f);

        Assert.InRange(MathF.Abs(Pitch() - pitch), 0f, 1.5f);
        var squat = 0f;
        var unleveled = 0f;
        for (var i = 0; i < empty.Length; i++)
        {
            squat += vehicle.Wheels[i].Compression - empty[i].Compression;
            unleveled += (vehicle.Wheels[i].Load - empty[i].Load) / axles[i / 2].Suspension.Stiffness;
        }

        Assert.InRange(squat / unleveled, 0.2f, 0.4f);

        vehicle.Cargo.Contents.Clear();
        world.Run(vehicle, 4f);
        Assert.Equal(height, vehicle.Body.Position.Y, tolerance: 0.003f);

        float Pitch() => MathF.Asin(Vector3.Transform(-Vector3.UnitZ, vehicle.Body.Rotation).Y) * 180f / MathF.PI;
    }

    /// <summary>Goods in the bed: the centre of mass moves back and up, and the body turns about it.</summary>
    [Fact]
    public void Load_MovesTheCentreOfMass_AndUnloadingPutsItBack()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_ifs"));
        world.Run(vehicle, 2f);
        var empty = vehicle.CenterOfMass;
        var inertia = vehicle.Body.InverseInertia;
        var tip = vehicle.RollTipAngle;
        vehicle.Cargo.FillTo(1f);
        world.Run(vehicle, 2f);
        Assert.True(vehicle.CenterOfMass.Z > empty.Z + 0.2f);
        Assert.True(vehicle.CenterOfMass.Y > empty.Y + 0.02f);
        Assert.True(vehicle.RollTipAngle < tip);
        var center = vehicle.Body.Position + Vector3.Transform(vehicle.CenterOfMass, vehicle.Body.Rotation);
        Assert.True(Vector3.Distance(center, vehicle.Body.CenterOfMass) < 1e-3f);
        Assert.True(vehicle.Body.InverseInertia.M22 < 0.8f * inertia.M22);

        vehicle.Cargo.Contents.Clear();
        world.Run(vehicle, 3f);
        Assert.Equal(vehicle.Definition.Mass, vehicle.Mass);
        Assert.Equal(empty, vehicle.CenterOfMass);
        Assert.Equal(inertia.M22, vehicle.Body.InverseInertia.M22, tolerance: 1e-3f * inertia.M22);
    }

    /// <summary>Weighing an empty vehicle changes nothing: the same tensor as Jolt's own.</summary>
    [Fact]
    public void BoxInertia_MatchesTheBodyItWasMadeWith()
    {
        using var world = new TestWorld();
        var size = new Vector3(2f, 1.5f, 5f);
        var body = world.World.CreateDynamicBody(new DynamicBodyDesc([new ColliderBox(Vector3.Zero, size * 0.5f)], [], new Vector3(0f, -0.2f, 0.1f), 2000f, size, 0.5f), new Vector3(0f, 10f, 0f), Quaternion.Identity);
        var before = body.InverseInertia;
        var position = body.Position;
        body.SetMass(2000f, new Vector3(0f, -0.2f, 0.1f), PhysicsBody.BoxInertia(size, 2000f, Vector3.Zero));
        var after = body.InverseInertia;
        Assert.Equal(before.M11, after.M11, tolerance: 1e-3f * before.M11);
        Assert.Equal(before.M22, after.M22, tolerance: 1e-3f * before.M22);
        Assert.Equal(before.M33, after.M33, tolerance: 1e-3f * before.M33);
        Assert.True(Vector3.Distance(position, body.Position) < 1e-4f);
    }

    [Theory]
    [InlineData("pickup_ifs")]
    [InlineData("truck_6x6")]
    public void Load_SlowsTheVehicleDown(string id)
    {
        Assert.True(Distance(1f) < 0.92f * Distance(0f));

        float Distance(float level)
        {
            using var world = new TestWorld();
            var vehicle = world.Spawn(TestWorld.Load(id));
            vehicle.Cargo.FillTo(level);
            world.Run(vehicle, 2f);
            vehicle.Unfreeze();
            vehicle.ToggleEngine();
            vehicle.HandbrakeEngaged = false;
            vehicle.Controls = new VehicleControls { Drive = 1f };
            world.Run(vehicle, 6f);
            return TestWorld.Progress(vehicle);
        }
    }

    [Fact]
    public void Loading_WakesASleepingVehicle_AndResetEmptiesIt()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("suv_compact"));
        world.Run(vehicle, 8f);
        Assert.True(vehicle.AtRest);
        vehicle.Cargo.Contents[CargoKind.WaterCan] = 5;
        world.Run(vehicle, TestWorld.Step);
        Assert.False(vehicle.AtRest);
        world.Run(vehicle, 8f);
        Assert.True(vehicle.AtRest);

        vehicle.ResetState(Vector3.Zero, Quaternion.Identity);
        Assert.Equal(0, vehicle.Cargo.Contents.Units);
        Assert.Equal(vehicle.Definition.Mass, vehicle.Mass);
    }

    [Fact]
    public void LoadedVehicle_StepsWithoutAllocating()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_ifs"));
        vehicle.Cargo.FillTo(0.6f);
        world.Run(vehicle, 1f);
        vehicle.Body.Wake();
        Allocations.AssertNone(() => world.Run(vehicle, 0.5f));
    }
}
