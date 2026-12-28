using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Refueling;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class FuelTests
{
    private static readonly string[] Ids =
        ["suv_compact", "pickup_ifs", "pickup_hd_ifs_leaf", "pickup_hd_coil_leaf", "race_gt3", "loader_articulated", "harvester_8w", "forwarder_8w", "truck_6x6", "military_10x10", "tractor_4x2", "tractor_6x4", "tractor_low", "rigid_6x4", "van_cargo", "van_camper_4x4"];

    private static readonly FuelDefinition Fuel = TestWorld.Load("pickup_ifs").Fuel;

    public static TheoryData<string> Vehicles => [.. Ids];

    [Theory]
    [InlineData(false, false, false, TirePressure.Reference, 1f)]
    [InlineData(true, false, false, TirePressure.Reference, 1.35f)]
    [InlineData(false, true, false, TirePressure.Reference, 1.25f)]
    [InlineData(false, false, true, TirePressure.Reference, 1.30f)]
    [InlineData(false, false, false, TirePressure.Min, 1.20f)]
    [InlineData(false, false, false, (TirePressure.Min + TirePressure.Reference) * 0.5f, 1.10f)]
    [InlineData(false, false, false, TirePressure.Max, 1f)]
    [InlineData(true, true, true, TirePressure.Reference, 1.90f)]
    [InlineData(true, true, true, TirePressure.Min, 2.10f)]
    public void Options_AddUp_ExceptAtIdle(bool fourWheelDrive, bool diffLocked, bool lowRange, float pressure, float expected)
    {
        var surcharge = FuelConsumption.Surcharge(fourWheelDrive, diffLocked, lowRange, new PressureDefinition().Softness(pressure));
        foreach (var power in (float[])[10f, 100f])
        {
            Assert.Equal(expected, FuelConsumption.Rate(Fuel, power, surcharge) / FuelConsumption.Rate(Fuel, power, 0f), precision: 3);
        }

        Assert.Equal(FuelConsumption.Rate(Fuel, 0f, 0f), FuelConsumption.Rate(Fuel, 0f, surcharge));
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Idling_BurnsTheIdleRate_EvenAsleep(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        vehicle.ToggleEngine();
        world.Run(vehicle, 5f);
        Assert.False(vehicle.Body.IsActive);
        var before = vehicle.Fuel;

        world.Run(vehicle, 60f);

        var expected = vehicle.Definition.Fuel.IdleRate / 60f * FuelConsumption.Pace;
        Assert.Equal(expected, vehicle.FuelRate, precision: 4);
        Assert.Equal(expected, before - vehicle.Fuel, tolerance: 0.01f * expected);
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Driving_BurnsMoreThanIdling_AndEngineOffNothing(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 1f);
        Assert.Equal(vehicle.Definition.Fuel.Capacity, vehicle.Fuel);
        Assert.Equal(0f, vehicle.FuelRate);

        vehicle.ToggleEngine();
        world.Run(vehicle, 1f);
        var idle = vehicle.FuelRate;
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 3f);
        Assert.True(vehicle.FuelRate > 4f * idle, $"{vehicle.FuelRate:F2} L/min at full throttle, {idle:F2} idling.");
    }

    [Fact]
    public void RunningDry_StopsTheEngine_UntilRefuelled()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_ifs"));
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.SetFuel(0.02f);
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 5f);
        Assert.True(vehicle.FuelEmpty);
        Assert.False(vehicle.EngineRunning);
        Assert.Equal(0f, vehicle.FuelRate);
        world.Run(vehicle, 15f);
        Assert.InRange(vehicle.ForwardSpeed, -0.1f, 0.1f);

        vehicle.ToggleEngine();
        Assert.False(vehicle.EngineRunning);

        FuelPump.Fill(vehicle, 1f);
        Assert.Equal(4f, vehicle.Fuel, precision: 3); // 80 L in 20 s.
        vehicle.ToggleEngine();
        Assert.True(vehicle.EngineRunning);
    }

    [Fact]
    public void RunningDry_Asleep_StopsTheEngine()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_ifs"));
        vehicle.ToggleEngine();
        world.Run(vehicle, 5f);
        Assert.False(vehicle.Body.IsActive);

        vehicle.SetFuel(0f);
        world.Run(vehicle, 2f);

        Assert.False(vehicle.EngineRunning);
        Assert.Equal(0f, vehicle.EngineRpm);
    }

    [Fact]
    public void Fuel_StaysWithinTheCapacity_AndResetFills()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_ifs"));
        vehicle.AddFuel(1000f);
        Assert.Equal(80f, vehicle.Fuel);
        vehicle.SetFuel(-5f);
        Assert.Equal(0f, vehicle.Fuel);

        vehicle.ResetState(Vector3.Zero, Quaternion.Identity);
        Assert.Equal(1f, vehicle.FuelLevel);
    }

    [Theory]
    [InlineData("suv_compact", 15f)]
    [InlineData("pickup_ifs", 20f)]
    [InlineData("pickup_hd_ifs_leaf", 20f)]
    [InlineData("race_gt3", 20f)]
    [InlineData("truck_6x6", 20f)]
    [InlineData("military_10x10", 20f)]
    public void Pump_FillsAnEmptyTank_InTime_EvenIdling(string id, float seconds)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        vehicle.ToggleEngine();
        world.Run(vehicle, 1f);
        vehicle.SetFuel(0.01f);
        var time = 0f;
        while (vehicle.FuelLevel < 0.9999f && time < 60f)
        {
            vehicle.Step(world.World, TestWorld.Step);
            FuelPump.Fill(vehicle, TestWorld.Step);
            time += TestWorld.Step;
        }

        Assert.True(vehicle.EngineRunning);
        Assert.Equal(seconds, time, tolerance: 0.1f);
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Tanks_HangingBelowTheBody_Collide(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        foreach (var tank in vehicle.Definition.Fuel.Tanks)
        {
            var bottom = tank.Position - new Vector3(0f, tank.HalfExtents.Y - 0.02f, 0f);
            var covered = false;
            foreach (var box in vehicle.Colliders)
            {
                var q = Vector3.Abs(bottom - box.Center);
                covered |= q.X <= box.HalfExtents.X && q.Y <= box.HalfExtents.Y && q.Z <= box.HalfExtents.Z;
            }

            Assert.True(covered);
        }
    }

    [Theory]
    [InlineData(FuelTankShape.Box)]
    [InlineData(FuelTankShape.Cylinder)]
    public void FuelHeight_HoldsTheShareOfTheVolume(FuelTankShape shape)
    {
        var tank = new FuelTankDefinition
        {
            Shape = shape,
            Height = 1f,
            Forward = 0f,
            Length = 1f,
            Width = 0.5f,
            Thickness = 0.5f,
        };
        Assert.Equal(0f, tank.FuelHeight(0f), precision: 3);
        Assert.Equal(0.25f, tank.FuelHeight(0.5f), precision: 3);
        Assert.Equal(0.5f, tank.FuelHeight(1f), precision: 3);
        Assert.Equal(shape == FuelTankShape.Box ? 0.125f : 0.149f, tank.FuelHeight(0.25f), precision: 3);
    }

    [Fact]
    public void Parse_FillerOffTheBody_Throws()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Vehicles", "pickup_ifs.json"))
            .Replace("\"offset\": -0.96", "\"offset\": -0.6", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => VehicleDefinitionLoader.Parse(System.Text.Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void RateAverage_RenewsOncePerSecond_OverItsWindow()
    {
        const float Dt = 1f / 64f;
        var average = new FuelRateAverage();
        void Run(float rate, float seconds)
        {
            for (var i = 0; i < seconds * 64f; i++)
            {
                average.Add(rate, Dt);
            }
        }

        Run(1f, 3f);
        Assert.Equal(1f, average.Value, precision: 4);
        Run(4f, 0.9f);
        Assert.Equal(1f, average.Value, precision: 4);
        Run(4f, 0.1f);
        Assert.Equal(2f, average.Value, precision: 2);
        Run(4f, 2f);
        Assert.Equal(4f, average.Value, precision: 2);
        average.Add(0f, Dt);
        Assert.Equal(0f, average.Value);
    }

    [Fact]
    public void Pump_ReachesTheBody()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_ifs")); // 1.92 m wide.
        Assert.True(vehicle.IsWithin(4f, new Vector3(4.9f, 0.8f, 0f)));
        Assert.False(vehicle.IsWithin(4f, new Vector3(5.1f, 0.8f, 0f)));
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Filler_StandsAboveItsTank(string id)
    {
        var fuel = TestWorld.Load(id).Fuel;
        var end = fuel.NeckEnd;
        Assert.True(fuel.Filler.Height > end.Y + 0.1f);
        Assert.Contains(fuel.Tanks, tank => Vector3.Distance(tank.ClosestPoint(end), end) < 1e-3f);
    }

    [Fact]
    public void Parse_CapacityUnlikeTheTanks_Throws()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Vehicles", "pickup_ifs.json"))
            .Replace("\"capacity\": 80", "\"capacity\": 200", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => VehicleDefinitionLoader.Parse(System.Text.Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void Burning_AllocatesNothing()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_ifs"));
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 1f);
        Allocations.AssertNone(() =>
        {
            for (var i = 0; i < 100; i++)
            {
                vehicle.Step(world.World, TestWorld.Step);
                FuelPump.Fill(vehicle, TestWorld.Step);
            }
        });
    }
}
