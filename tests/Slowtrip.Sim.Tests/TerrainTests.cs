using Slowtrip.Sim.Noise;
using Slowtrip.Sim.Terrain;
using Xunit;

namespace Slowtrip.Sim.Tests;

public class TerrainTests
{
    private static readonly TerrainSettings Small = TerrainSettings.Default with { ChunkCells = 16, ChunksX = 3, ChunksZ = 2 };

    [Fact]
    public void Noise_SameSeed_IsDeterministic()
    {
        var a = new SimplexNoise2D(42);
        var b = new SimplexNoise2D(42);

        Assert.Equal(a.Sample(12.34, -5.6), b.Sample(12.34, -5.6));
    }

    [Fact]
    public void Noise_DifferentSeed_Differs()
    {
        var a = new SimplexNoise2D(1);
        var b = new SimplexNoise2D(2);

        Assert.NotEqual(a.Sample(12.34, -5.6), b.Sample(12.34, -5.6));
    }

    [Fact]
    public void Noise_StaysWithinUnitRange()
    {
        var noise = new SimplexNoise2D(7);
        for (var i = 0; i < 10_000; i++)
        {
            var v = noise.Sample(i * 0.173, i * -0.091);
            Assert.InRange(v, -1.01f, 1.01f);
        }
    }

    [Fact]
    public void Generate_NeighbourChunks_ShareBorderSamples()
    {
        var map = TerrainGenerator.Generate(Small);
        var last = Small.ChunkCells;

        for (var i = 0; i <= last; i++)
        {
            Assert.Equal(map.GetChunk(0, 0)[last, i], map.GetChunk(1, 0)[0, i]);
            Assert.Equal(map.GetChunk(0, 0)[i, last], map.GetChunk(0, 1)[i, 0]);
        }
    }

    [Fact]
    public void Generate_SameSettings_IsDeterministic()
    {
        var a = TerrainGenerator.Generate(Small);
        var b = TerrainGenerator.Generate(Small);

        Assert.True(a.GetChunk(2, 1).Heights.SequenceEqual(b.GetChunk(2, 1).Heights));
    }

    [Fact]
    public void SampleHeight_OnGridPoint_MatchesStoredSample()
    {
        var map = TerrainGenerator.Generate(Small);
        var expected = map.GetChunk(1, 1)[3, 5];
        var x = ((Small.ChunkCells * 1) + 3) * Small.CellSize;
        var z = ((Small.ChunkCells * 1) + 5) * Small.CellSize;

        Assert.Equal(expected, map.SampleHeight(x, z), precision: 4);
    }

    [Fact]
    public void Generate_MarksChunksChanged()
    {
        var map = TerrainGenerator.Generate(Small);

        Assert.All(map.Chunks.ToArray(), c => Assert.Equal(1, c.Version));
    }
}
