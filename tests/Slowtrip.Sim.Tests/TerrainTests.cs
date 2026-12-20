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
    public void Noise_Gradient_MatchesFiniteDifference()
    {
        var noise = new SimplexNoise2D(9);
        const double H = 1e-4;
        for (var i = 0; i < 200; i++)
        {
            double x = i * 0.137, y = i * -0.071;
            var v = noise.Sample(x, y, out var dx, out var dy);

            Assert.Equal(noise.Sample(x, y), v);
            Assert.Equal((noise.Sample(x + H, y) - noise.Sample(x - H, y)) / (2 * H), dx, 1e-2);
            Assert.Equal((noise.Sample(x, y + H) - noise.Sample(x, y - H)) / (2 * H), dy, 1e-2);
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
    public void SampleHeight_OnVertex_MatchesStoredSample()
    {
        var map = TerrainGenerator.Generate(Small);
        var expected = map.GetChunk(1, 1)[3, 5];
        var vertex = map.GetVertex(Small.ChunkCells + 3, Small.ChunkCells + 5);

        Assert.Equal(expected, vertex.Y);
        Assert.Equal(expected, map.SampleHeight(vertex.X, vertex.Z), precision: 3);
    }

    [Fact]
    public void SampleHeight_InsideFace_StaysBetweenCornerHeights()
    {
        var map = TerrainGenerator.Generate(Small);
        var a = map.GetVertex(20, 9);
        var b = map.GetVertex(20, 10);
        var c = map.GetVertex(21, 9);
        var centroid = (a + b + c) / 3f;

        Assert.Equal(centroid.Y, map.SampleHeight(centroid.X, centroid.Z), precision: 3);
    }

    [Fact]
    public void Lattice_MapEdges_StayStraight()
    {
        var lastX = Small.SamplesX - 1;
        var lastZ = Small.SamplesZ - 1;
        for (var i = 0; i <= lastZ; i++)
        {
            Assert.Equal(0f, TerrainLattice.VertexXZ(Small, 0, i).X);
            Assert.Equal(lastX * Small.CellSize, TerrainLattice.VertexXZ(Small, lastX, i).X);
        }

        for (var i = 0; i <= lastX; i++)
        {
            Assert.Equal(0f, TerrainLattice.VertexXZ(Small, i, 0).Y);
            Assert.Equal(lastZ * Small.CellSize, TerrainLattice.VertexXZ(Small, i, lastZ).Y);
        }
    }

    [Fact]
    public void Lattice_Interior_IsJitteredWithinBounds()
    {
        var limit = Small.Jitter * Small.CellSize;
        var moved = 0;
        for (var z = 1; z < Small.SamplesZ - 1; z++)
        {
            for (var x = 1; x < Small.SamplesX - 1; x++)
            {
                var offset = TerrainLattice.VertexXZ(Small, x, z) - new System.Numerics.Vector2(x, z) * Small.CellSize;
                Assert.InRange(MathF.Abs(offset.X), 0f, limit);
                Assert.InRange(MathF.Abs(offset.Y), 0f, limit);
                moved += offset != System.Numerics.Vector2.Zero ? 1 : 0;
            }
        }

        Assert.True(moved > 0);
    }

    [Fact]
    public void Lattice_DependsOnSeed()
    {
        var other = Small with { Seed = Small.Seed + 1 };

        Assert.NotEqual(TerrainLattice.VertexXZ(Small, 5, 7), TerrainLattice.VertexXZ(other, 5, 7));
        Assert.Equal(TerrainLattice.VertexXZ(Small, 5, 7), TerrainLattice.VertexXZ(Small, 5, 7));
    }

    [Theory]
    [InlineData(-0.1f)]
    [InlineData(0.5f)]
    public void Map_RejectsJitterOutOfRange(float jitter)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainMap(Small with { Jitter = jitter }));
    }

    [Fact]
    public void Generate_MarksChunksChanged()
    {
        var map = TerrainGenerator.Generate(Small);

        Assert.All(map.Chunks.ToArray(), c => Assert.Equal(1, c.Version));
    }
}
