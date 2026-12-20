using System.Numerics;
using Slowtrip.Sim.Terrain;
using Xunit;

namespace Slowtrip.Sim.Tests;

public class SpawnTests
{
    [Fact]
    public void SpawnZone_DistanceOutside_ZeroInsideAndEuclideanOutside()
    {
        var zone = new SpawnZone(new Vector2(10f, 10f), new Vector2(4f, 2f));
        Assert.Equal(0f, zone.DistanceOutside(new Vector2(11.9f, 10.9f)));
        Assert.Equal(3f, zone.DistanceOutside(new Vector2(15f, 10f)), precision: 5);
        Assert.Equal(5f, zone.DistanceOutside(new Vector2(15f, 15f)), precision: 5); // Corner (12, 11) to (15, 15).
        Assert.Equal(new Vector2(10f, 10f), zone.FrontAnchor(1f));
    }

    [Theory]
    [InlineData(MapKind.World, 1UL)]
    [InlineData(MapKind.World, 42UL)]
    [InlineData(MapKind.World, 987654321UL)]
    [InlineData(MapKind.Lab, 1UL)]
    public void Generate_SpawnRectangle_IsPerfectlyFlatAndDry(MapKind kind, ulong seed)
    {
        var s = TerrainSettings.For(kind) with { Seed = seed };
        var map = TerrainGenerator.Generate(s);
        var zone = s.Spawn;
        var expected = map.SampleHeight(zone.Center.X, zone.Center.Y);
        Assert.True(expected > s.Biomes.WaterLevel);

        // Surface heights anywhere in the rectangle, not only at samples.
        for (var z = zone.Min.Y; z <= zone.Max.Y; z += 0.37f)
        {
            for (var x = zone.Min.X; x <= zone.Max.X; x += 0.37f)
            {
                Assert.Equal(expected, map.SampleHeight(x, z), precision: 3);
            }
        }
    }

    [Fact]
    public void Generate_Lab_IsFlatPlainsEverywhere()
    {
        var map = TerrainGenerator.Generate(TerrainSettings.Lab);
        Assert.Equal(TerrainSettings.LabGroundHeight, map.MinHeight);
        Assert.Equal(TerrainSettings.LabGroundHeight, map.MaxHeight);
        foreach (var chunk in map.Chunks)
        {
            foreach (var biome in chunk.Biomes)
            {
                Assert.Equal(Biome.Plains, biome);
            }
        }
    }

    [Fact]
    public void Lab_HasSameLayoutAsWorld() => Assert.True(TerrainSettings.Lab.SameLayout(TerrainSettings.World));
}
