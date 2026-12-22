using Slowtrip.Sim.Terrain;
using Xunit;

namespace Slowtrip.Sim.Tests;

public class MapInstanceTests
{
    private static readonly TerrainSettings Small = TerrainSettings.World with { ChunkCells = 8, ChunksX = 2, ChunksZ = 2 };

    [Fact]
    public void Instances_AreIndependent()
    {
        var world = new MapInstance(Small);
        var lab = new MapInstance(Small with { Kind = MapKind.Lab, Jitter = 0f });
        var labVersion = lab.Terrain.Chunks[0].Version;

        world.Tick(0.5f);
        world.Regenerate(Small with { Seed = 7 });

        Assert.Equal(0.5, world.Time);
        Assert.Equal(0.0, lab.Time);
        Assert.Equal(labVersion, lab.Terrain.Chunks[0].Version);
        Assert.Equal(MapKind.Lab, lab.Kind);
    }

    [Fact]
    public void Regenerate_RejectsAnotherKind()
    {
        var world = new MapInstance(Small);
        Assert.Throws<ArgumentException>(() => world.Regenerate(Small with { Kind = MapKind.Lab }));
    }

    [Fact]
    public void SpawnFrontPoint_IsOnFlatSpawnGround()
    {
        var world = new MapInstance(TerrainSettings.World);
        var p = world.SpawnFrontPoint(1f);
        Assert.Equal(world.Spawn.Max.Y - 1f, p.Z, precision: 4);
        Assert.Equal(world.SpawnHeight, p.Y, precision: 3);
    }
}
