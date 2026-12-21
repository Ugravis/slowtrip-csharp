using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class DefinitionAndParkingTests
{
    [Fact]
    public void ShippedDefinitions_Parse()
    {
        var ifs = TestWorld.Load("pickup_ifs");
        var ifsCoil = TestWorld.Load("pickup_hd_ifs_coil");
        var ifsLeaf = TestWorld.Load("pickup_hd_ifs_leaf");
        var coil = TestWorld.Load("pickup_hd_coil");
        var leaf = TestWorld.Load("pickup_hd_leaf");
        Assert.Equal(SuspensionKind.Independent, ifs.Axles[0].Suspension.Kind);
        Assert.Equal(SuspensionKind.Independent, ifs.Axles[1].Suspension.Kind);
        Assert.Equal(3.27f, ifs.Wheelbase, precision: 3);

        Assert.Equal(SuspensionKind.Independent, ifsCoil.Axles[0].Suspension.Kind);
        Assert.Equal(SpringKind.Coil, ifsCoil.Axles[1].Suspension.Spring);
        Assert.Equal(SuspensionKind.Independent, ifsLeaf.Axles[0].Suspension.Kind);
        Assert.Equal(SpringKind.Leaf, ifsLeaf.Axles[1].Suspension.Spring);
        Assert.Equal(1.5f, ifsLeaf.Axles[1].Suspension.LeafLength);
        Assert.Equal(SuspensionKind.SolidAxle, coil.Axles[0].Suspension.Kind);
        Assert.Equal(SpringKind.Coil, coil.Axles[0].Suspension.Spring);
        Assert.Equal(SpringKind.Coil, coil.Axles[1].Suspension.Spring);
        Assert.Equal(SpringKind.Leaf, leaf.Axles[0].Suspension.Spring);
        Assert.Equal(SpringKind.Leaf, leaf.Axles[1].Suspension.Spring);
        Assert.Equal(4.47f, coil.Wheelbase, precision: 3);
    }

    [Fact]
    public void Parse_SolidAxleWithoutSpringTrack_Throws()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Vehicles", "pickup_hd_coil.json"))
            .Replace(", \"springTrack\": 1.24", "", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => VehicleDefinitionLoader.Parse(System.Text.Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void ParkingOrder_IsLightestFirst()
    {
        var order = VehicleFleet.ParkingOrder([TestWorld.Load("pickup_hd_leaf"), TestWorld.Load("pickup_ifs")]);
        Assert.Equal("pickup_ifs", order[0].Id);
        Assert.Equal("pickup_hd_leaf", order[1].Id);
    }

    [Fact]
    public void Parking_SlotsFitTheLargestAndAdjoinFromLeftToRight()
    {
        Vector2[] footprints = [new(1.8f, 5f), new(2.2f, 6f), new(2f, 4f)];
        var parking = ParkingLayout.Create(footprints, new Vector2(100f, 50f), margin: 0.5f);

        Assert.Equal(new Vector2(3.2f, 7f), parking.SlotSize);
        Assert.Equal(new Vector2(9.6f, 7f), parking.Size);
        Assert.Equal(104.8f - 1.6f, parking.SlotCenters[0].X, precision: 4); // Leftmost seen from the driver's seat (+X).
        for (var i = 1; i < 3; i++)
        {
            Assert.Equal(parking.SlotSize.X, parking.SlotCenters[i - 1].X - parking.SlotCenters[i].X, precision: 4);
        }
    }

    [Fact]
    public void SolidAxle_LiftingOneWheel_DropsTheOtherBelowDroop()
    {
        const float Ratio = 0.7f;
        Assert.True(Suspension.SolidAxleDroop(0.2f, Ratio) < 0f);
        Suspension.SolidAxleSprings(0.2f, Suspension.SolidAxleDroop(0.2f, Ratio), Ratio, out _, out var hangingSpring);
        Assert.Equal(0f, hangingSpring, precision: 5);
    }

    [Fact]
    public void TerrainCollider_MatchesSampledHeight()
    {
        var settings = TerrainSettings.World with { ChunksX = 3, ChunksZ = 3, Seed = 7 };
        var map = TerrainGenerator.Generate(settings);
        using var world = new PhysicsWorld(64);
        TerrainCollider.Build(world, map);

        var rng = new Random(3);
        for (var i = 0; i < 200; i++)
        {
            var x = 1f + (rng.NextSingle() * (settings.WorldSizeX - 2f));
            var z = 1f + (rng.NextSingle() * (settings.WorldSizeZ - 2f));
            Assert.True(world.CastRayStatic(new Vector3(x, 1000f, z), new Vector3(0f, -2000f, 0f), out var hit));
            Assert.Equal(map.SampleHeight(x, z), hit.Point.Y, tolerance: 0.01f);
            Assert.True(hit.Normal.Y > 0f);
        }
    }
}
