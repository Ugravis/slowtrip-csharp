using System.Numerics;
using Slowtrip.Sim.Cargo;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary><see cref="VehicleFleet.Reset"/>: vehicles nobody touched may be left asleep; the others are always put back.</summary>
public sealed class FleetResetTests : IDisposable
{
    private readonly TestWorld _world = new();
    private readonly VehicleFleet _fleet;

    public FleetResetTests()
    {
        _fleet = new VehicleFleet(
            _world.World,
            [TestWorld.Load("pickup_ifs"), TestWorld.Load("harvester_8w"), TestWorld.Load("suv_compact")], Row(3, 0f), (_, z) => _world.GroundHeight(z),
            [TestWorld.LoadTrailer("semi_lowbed")], Row(1, 60f));
        _fleet.Enter();
        Settle();
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public void Reset_KeepUntouched_LeavesParkedVehiclesAsleepInPlace()
    {
        var before = Poses();

        _fleet.Reset(0, keepUntouched: true);

        for (var i = 1; i < _fleet.All.Length; i++)
        {
            Assert.False(_fleet.All[i].Body.IsActive);
            Assert.Equal(before[i], (_fleet.All[i].Body.Position, _fleet.All[i].Body.Rotation));
        }
    }

    [Fact]
    public void Reset_ByDefault_SettlesEveryVehicleAgain()
    {
        _fleet.Reset(0);

        foreach (var vehicle in _fleet.All)
        {
            Assert.True(vehicle.Body.IsActive);
        }
    }

    [Fact]
    public void Reset_KeepUntouched_PutsMovedVehiclesBack()
    {
        var before = Poses();
        _fleet.Place(_fleet.All[2], new Vector2(-40f, -40f), Vector2.UnitX);
        _fleet.Place(_fleet.All[1], new Vector2(-80f, -40f), Vector2.UnitX);
        Settle(); // At rest again, elsewhere.

        _fleet.Reset(0, keepUntouched: true);
        Settle();

        for (var i = 0; i < _fleet.All.Length; i++)
        {
            Assert.True(Vector3.Distance(before[i].Position, _fleet.All[i].Body.Position) < 0.01f, _fleet.All[i].Definition.Id);
        }
    }

    [Fact]
    public void Reset_KeepUntouched_EmptiesAVehicleLoadedAsleep()
    {
        var pickup = _fleet.All[0];
        _fleet.Select(2);
        _fleet.Reset(2, keepUntouched: true); // Nobody drives the pickup any more.
        Settle();
        pickup.Cargo.Contents[CargoKind.WaterCan] = 1;

        _fleet.Reset(2, keepUntouched: true);

        Assert.Equal(0f, pickup.Cargo.Contents.Weight);
    }

    [Fact]
    public void Reset_KeepUntouched_TurnsLightsOff()
    {
        var parked = _fleet.All[2];
        _fleet.SetHeadlights(parked, true);

        _fleet.Reset(0, keepUntouched: true);

        Assert.False(parked.HeadlightsOn);
        Assert.False(parked.Body.IsActive);
    }

    private static ParkingLayout Row(int count, float z) => ParkingLayout.Create([.. Enumerable.Repeat(new Vector2(4f, 18f), count)], new Vector2(0f, z), 0.5f);

    private (Vector3 Position, Quaternion Rotation)[] Poses() => [.. _fleet.All.ToArray().Select(v => (v.Body.Position, v.Body.Rotation))];

    private void Settle()
    {
        for (var i = 0; i < 1200; i++)
        {
            _fleet.Tick(TestWorld.Step);
        }

        Assert.True(_fleet.AllAsleep);
    }
}
