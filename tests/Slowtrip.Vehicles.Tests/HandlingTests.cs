using System.Numerics;
using System.Text;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>Steering, roll stability and drift, on flat ground.</summary>
public class HandlingTests
{
    private const float Degrees = 180f / MathF.PI;
    private const float Upright = 25f; // Degrees of lean past which a vehicle is going over.

    [Theory]
    [MemberData(nameof(VehicleDynamicsTests.Vehicles), MemberType = typeof(VehicleDynamicsTests))]
    public void Slalom_AtFullLock_StaysUpright(string id)
    {
        Assert.True(SlalomLean(TestWorld.Load(id), 60f) < Upright);
        Assert.True(SlalomLean(TestWorld.Load(id), 80f) < Upright);
    }

    /// <summary>Tall vehicles come later: the same model has to hold them, by geometry or with the roll assist.</summary>
    [Theory]
    [InlineData(0.9f, 0f)]
    [InlineData(0.6f, 0.4f)]
    public void Slalom_TallTruck_StaysUpright(float rollCenter, float rollAssist)
    {
        foreach (var speed in (float[])[40f, 60f, 80f])
        {
            var lean = SlalomLean(TallTruck(rollCenter, rollAssist), speed);
            Assert.True(lean < Upright, $"Leaned {lean:F0}° at {speed} km/h.");
        }
    }

    /// <summary>The control: with the default handling, that slalom does overturn it.</summary>
    [Fact]
    public void Slalom_TallTruckWithDefaultHandling_Overturns()
    {
        var truck = TallTruck(rollCenter: 0.6f, rollAssist: 0f) with { Handling = new HandlingDefinition() };
        Assert.True(SlalomLean(truck, 60f) > Upright);
    }

    [Theory]
    [InlineData("pickup_ifs", 8.5f)]
    [InlineData("pickup_hd_coil", 10f)]
    [InlineData("pickup_hd_leaf", 10f)]
    [InlineData("pickup_hd_ifs_coil", 10f)]
    [InlineData("pickup_hd_ifs_leaf", 10f)]
    public void FullLock_At30Kmh_TurnsTight(string id, float maxRadius)
    {
        using var world = new TestWorld();
        var vehicle = StartDriving(world, TestWorld.Load(id), 30f);
        Drive(world, vehicle, 30f, steer: 1f, drift: false, seconds: 2f);
        float speed = 0f, yaw = 0f;
        for (var i = 0; i < 120; i++)
        {
            Drive(world, vehicle, 30f, steer: 1f, drift: false, TestWorld.Step);
            speed += vehicle.Body.LinearVelocity.Length();
            yaw += MathF.Abs(vehicle.Body.AngularVelocity.Y);
        }

        Assert.True(speed / yaw < maxRadius, $"Radius {speed / yaw:F1} m.");
    }

    [Theory]
    [MemberData(nameof(VehicleDynamicsTests.Vehicles), MemberType = typeof(VehicleDynamicsTests))]
    public void Drift_Held_SlidesAtItsAngleThenRecovers(string id)
    {
        foreach (var side in (float[])[-1f, 1f])
        {
            using var world = new TestWorld();
            var definition = TestWorld.Load(id);
            var vehicle = StartDriving(world, definition, 60f);
            Drive(world, vehicle, 60f, side, drift: true, seconds: 1.5f);
            for (var i = 0; i < 120; i++)
            {
                Drive(world, vehicle, 60f, side, drift: true, TestWorld.Step);
                var slide = -side * vehicle.SlideAngle * Degrees; // The tail swings out of the turn.
                Assert.InRange(slide, definition.Handling.DriftAngle - 8f, definition.Handling.DriftAngle + 8f);
            }

            Drive(world, vehicle, 60f, steer: 0f, drift: false, seconds: 2f);
            Assert.True(MathF.Abs(vehicle.SlideAngle) * Degrees < 5f, $"Still sliding at {vehicle.SlideAngle * Degrees:F0}°.");
            Assert.Equal(0f, vehicle.DriftAmount);
        }
    }

    [Fact]
    public void Drift_NotAllowedByTheDefinition_ChangesNothing()
    {
        var definition = TestWorld.Load("pickup_ifs") with { Handling = new HandlingDefinition { DriftAngle = 0f } };
        Assert.Equal(EndPosition(definition, drift: false), EndPosition(definition, drift: true));
    }

    [Fact]
    public void Drift_AfterWarmUp_AllocatesNothing()
    {
        using var world = new TestWorld();
        var loaded = TestWorld.Load("pickup_ifs");
        loaded.Handling.RollAssist = 0.2f;
        var vehicle = StartDriving(world, loaded, 60f);
        Drive(world, vehicle, 60f, steer: 1f, drift: true, seconds: 1f);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 120; i++)
        {
            vehicle.Step(world.World, TestWorld.Step);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Theory]
    [InlineData("\"rollAssist\": 1.5")]
    [InlineData("\"steerTipShare\": 0")]
    [InlineData("\"steerRate\": 0")]
    [InlineData("\"driftAngle\": 90")]
    [InlineData("\"driftGrip\": 0")]
    public void Parse_HandlingOutOfRange_Throws(string setting)
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Vehicles", "pickup_ifs.json"));
        var broken = json.Replace("\"id\":", $"\"handling\": {{ {setting} }}, \"id\":", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => VehicleDefinitionLoader.Parse(Encoding.UTF8.GetBytes(broken)));
    }

    /// <summary>A made-up 8 t truck: centre of mass at 1.3 m, on leaf-sprung beam axles.</summary>
    private static VehicleDefinition TallTruck(float rollCenter, float rollAssist)
    {
        var d = TestWorld.Load("pickup_hd_leaf");
        var heavier = 8000f / d.Mass;
        return d with
        {
            Mass = 8000f,
            Chassis = d.Chassis with { CenterOfMassHeight = 1.3f },
            Powertrain = d.Powertrain with { MaxTorque = d.Powertrain.MaxTorque * heavier },
            Handling = new HandlingDefinition { SteerTipShare = 0.6f, RollAssist = rollAssist, DriftAngle = 0f },
            Axles = Array.ConvertAll(d.Axles, a => a with
            {
                Track = 2.05f,
                BrakeTorque = a.BrakeTorque * heavier,
                Suspension = a.Suspension with
                {
                    Stiffness = a.Suspension.Stiffness * heavier,
                    Damping = a.Suspension.Damping * heavier,
                    RollCenterHeight = rollCenter,
                },
            }),
        };
    }

    /// <summary>Largest lean, in degrees, over full-lock steering reversals at a held speed.</summary>
    private static float SlalomLean(VehicleDefinition definition, float kmh)
    {
        using var world = new TestWorld();
        var vehicle = StartDriving(world, definition, kmh);
        var upright = 1f;
        for (var i = 0; i < 720; i++)
        {
            Drive(world, vehicle, kmh, steer: (i / 90) % 2 == 0 ? 1f : -1f, drift: false, TestWorld.Step);
            upright = MathF.Min(upright, Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation).Y);
        }

        return MathF.Acos(Math.Clamp(upright, -1f, 1f)) * Degrees;
    }

    private static Vector3 EndPosition(VehicleDefinition definition, bool drift)
    {
        using var world = new TestWorld();
        var vehicle = StartDriving(world, definition, 40f);
        Drive(world, vehicle, 40f, steer: 1f, drift, seconds: 2f);
        return vehicle.Body.Position;
    }

    private static Vehicle StartDriving(TestWorld world, VehicleDefinition definition, float kmh)
    {
        var vehicle = world.Spawn(definition);
        world.Run(vehicle, 1f);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        for (var t = 0f; vehicle.ForwardSpeed < kmh / 3.6f; t += 0.05f)
        {
            Assert.True(t < 60f, $"Never reached {kmh} km/h.");
            world.Run(vehicle, 0.05f);
        }

        return vehicle;
    }

    /// <summary>Holds the speed and the steering for a while.</summary>
    private static void Drive(TestWorld world, Vehicle vehicle, float kmh, float steer, bool drift, float seconds)
    {
        var steps = (int)MathF.Round(seconds / TestWorld.Step);
        for (var i = 0; i < steps; i++)
        {
            vehicle.Controls = new VehicleControls
            {
                Drive = Math.Clamp(((kmh / 3.6f) - vehicle.ForwardSpeed) * 0.5f, 0f, 1f),
                Steer = steer,
                Drift = drift,
            };
            world.Run(vehicle, TestWorld.Step);
        }
    }
}
