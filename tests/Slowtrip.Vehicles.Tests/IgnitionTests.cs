using System.Numerics;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class IgnitionTests
{
    [Theory]
    [InlineData("race_gt3", 0.6f)]
    [InlineData("truck_6x6", 1.55f)]
    [InlineData("military_10x10", 2f)]
    public void Ignition_LastsLongerOnHeavyVehicles_ThenTheEngineRuns(string id, float seconds)
    {
        using var world = new TestWorld();
        var vehicle = Parked(world, id);
        Assert.Equal(seconds, vehicle.IgnitionDuration, tolerance: 0.02f);

        vehicle.ToggleIgnition();
        world.Run(vehicle, vehicle.IgnitionDuration - 0.05f);
        Assert.True(vehicle.Cranking);
        Assert.False(vehicle.EngineRunning);
        Assert.True(vehicle.EngineRpm > 0f);

        world.Run(vehicle, 0.1f);
        Assert.False(vehicle.Cranking);
        Assert.True(vehicle.EngineRunning);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void Pedal_StartsTheEngine_ThenDrivesOff(float drive)
    {
        using var world = new TestWorld();
        var vehicle = Parked(world, "pickup_ifs");
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = drive };
        world.Run(vehicle, vehicle.IgnitionDuration + 3f);
        Assert.True(vehicle.EngineRunning);
        Assert.True(vehicle.ForwardSpeed * drive > 2f, $"{vehicle.ForwardSpeed:F1} m/s");
    }

    [Fact]
    public void HeldPedal_DoesNotUndoAStop_UntilPressedAgain()
    {
        using var world = new TestWorld();
        var vehicle = Parked(world, "pickup_ifs");
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 0.2f);
        Assert.True(vehicle.Cranking);
        vehicle.ToggleIgnition();
        world.Run(vehicle, 3f);
        Assert.False(vehicle.Cranking || vehicle.EngineRunning);

        vehicle.Controls = VehicleControls.None;
        world.Run(vehicle, 0.1f);
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 0.1f);
        Assert.True(vehicle.Cranking);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BrokenOrDry_GivesUpOnce(bool broken)
    {
        using var world = new TestWorld();
        var vehicle = Parked(world, "pickup_ifs");
        if (broken)
        {
            vehicle.SetDamage(vehicle.Definition.Durability);
        }
        else
        {
            vehicle.SetFuel(0f);
        }

        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 0.2f);
        Assert.True(vehicle.Cranking);
        world.Run(vehicle, 5f);
        Assert.False(vehicle.Cranking || vehicle.EngineRunning);
        Assert.Equal(0f, vehicle.EngineRpm);
    }

    [Fact]
    public void BrokenEngine_StaysStuck_WhileTheKeyIsHeld()
    {
        using var world = new TestWorld();
        var vehicle = Parked(world, "pickup_ifs");
        vehicle.SetDamage(vehicle.Definition.Durability);
        vehicle.ToggleIgnition();
        vehicle.Controls = new VehicleControls { Ignition = true };
        world.Run(vehicle, 6f);
        Assert.True(vehicle.IgnitionStuck);
        Assert.InRange(vehicle.IgnitionProgress, 0.5f, 0.7f);

        vehicle.Controls = VehicleControls.None;
        world.Run(vehicle, 0.05f);
        Assert.False(vehicle.Cranking || vehicle.EngineRunning);
    }

    [Fact]
    public void Leaving_ReleasesTheStarter()
    {
        using var world = new TestWorld();
        var vehicle = Parked(world, "pickup_ifs");
        vehicle.ToggleIgnition();
        world.Run(vehicle, 0.1f);
        vehicle.Freeze();
        world.Run(vehicle, 3f);
        Assert.False(vehicle.Cranking || vehicle.EngineRunning);
    }

    [Fact]
    public void RestartedAtSpeed_KeepsRolling()
    {
        using var world = new TestWorld();
        var vehicle = Parked(world, "pickup_ifs");
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 8f);
        vehicle.Controls = VehicleControls.None;
        world.Run(vehicle, 0.5f); // Pedals released.
        vehicle.ToggleIgnition();
        world.Run(vehicle, 0.1f);
        var before = vehicle.ForwardSpeed;
        Assert.True(before > 10f);

        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, vehicle.IgnitionDuration + 0.05f);

        Assert.True(vehicle.EngineRunning);
        Assert.True(vehicle.Gear > 1);
        Assert.True(vehicle.ForwardSpeed > before - 2f, $"{before:F1} to {vehicle.ForwardSpeed:F1} m/s");
    }

    [Fact]
    public void Flicker_StaysInRange_AndCutsMoreTowardsTheEnd()
    {
        Assert.True(Cuts(0.95f) > 1.5f * Cuts(0.1f));

        static float Cuts(float progress)
        {
            var swing = 0f;
            var last = IgnitionFlicker.At(progress, 0f);
            for (var i = 1; i < 300; i++)
            {
                var level = IgnitionFlicker.At(progress, i / 30f);
                Assert.InRange(level, 0f, 1f);
                swing += MathF.Abs(level - last);
                last = level;
            }

            return swing;
        }
    }

    [Fact]
    public void Smoke_ComesWithTheEngine_ClearsAfterIt_AndAllocatesNothing()
    {
        using var world = new TestWorld();
        var vehicle = Parked(world, "truck_6x6");
        Vehicle[] fleet = [vehicle];
        var smoke = new ExhaustSmoke(1);
        smoke.Update(fleet, 1f, 1f / 60f);
        Assert.False(smoke.Any);

        vehicle.ToggleEngine();
        Allocations.AssertNone(() => Smoke(1f));
        Assert.True(smoke.Any);
        var tip = Vector3.Transform(vehicle.Definition.Engine.Exhaust.Path[^1].Position, vehicle.Body.Rotation) + vehicle.Body.Position;
        foreach (var puff in smoke.Puffs)
        {
            if (puff.Age < puff.Life)
            {
                Assert.InRange(Vector3.Distance(puff.Position, tip), 0f, 4f);
                Assert.InRange(puff.Opacity, 0f, 0.75f);
            }
        }

        vehicle.ToggleEngine();
        Smoke(3f);
        Assert.False(smoke.Any);

        void Smoke(float seconds)
        {
            for (var t = 0f; t < seconds; t += 1f / 60f)
            {
                smoke.Update(fleet, 1f, 1f / 60f);
            }
        }
    }

    /// <summary>At rest on its springs, a driver at the wheel, engine off.</summary>
    private static Vehicle Parked(TestWorld world, string id)
    {
        var vehicle = world.Spawn(TestWorld.Load(id));
        vehicle.Unfreeze();
        world.Run(vehicle, 1f);
        return vehicle;
    }
}
