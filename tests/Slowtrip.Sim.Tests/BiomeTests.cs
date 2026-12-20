using Slowtrip.Sim.Terrain;
using Xunit;

namespace Slowtrip.Sim.Tests;

public class BiomeTests
{
    private static readonly TerrainSettings Small = TerrainSettings.Default with { ChunkCells = 16, ChunksX = 3, ChunksZ = 2 };

    [Fact]
    public void Weights_SumToOne()
    {
        var field = new TerrainField(TerrainSettings.Default);
        for (var i = 0; i < 2_000; i++)
        {
            var w = field.Weights(i * 7.3f, i * 3.1f);
            Assert.Equal(1f, w.Plains + w.Hills + w.Mountains + w.Lake, precision: 4);
            Assert.True(w.Plains >= 0f && w.Hills >= 0f && w.Mountains >= 0f && w.Lake >= 0f);
        }
    }

    [Fact]
    public void Dominant_PicksLargestWeight()
    {
        Assert.Equal(Biome.Lake, new BiomeWeights(0.2f, 0.1f, 0f, 0.7f).Dominant);
        Assert.Equal(Biome.Mountains, new BiomeWeights(0.1f, 0.3f, 0.6f, 0f).Dominant);
        Assert.Equal(Biome.Plains, new BiomeWeights(1f, 0f, 0f, 0f).Dominant);
    }

    [Fact]
    public void Generate_DefaultMap_ContainsEveryBiome()
    {
        var map = TerrainGenerator.Generate(TerrainSettings.Default);
        Span<int> counts = stackalloc int[4];
        foreach (var chunk in map.Chunks)
        {
            foreach (var biome in chunk.Biomes)
            {
                counts[(int)biome]++;
            }
        }

        foreach (var count in counts)
        {
            Assert.True(count > 0);
        }
    }

    [Fact]
    public void Generate_LakeSamples_AreExactlyThoseBelowWater()
    {
        var map = TerrainGenerator.Generate(TerrainSettings.Default);
        var water = map.Settings.Biomes.WaterLevel;
        var lakeSamples = 0;
        foreach (var chunk in map.Chunks)
        {
            for (var i = 0; i < chunk.Heights.Length; i++)
            {
                var isLake = chunk.Biomes[i] == Biome.Lake;
                Assert.Equal(chunk.Heights[i] < water, isLake);
                lakeSamples += isLake ? 1 : 0;
            }
        }

        Assert.True(lakeSamples > 0);
    }

    [Fact]
    public void Generate_NeighbourChunks_ShareBorderBiomes()
    {
        var map = TerrainGenerator.Generate(Small);
        var last = Small.ChunkCells;

        for (var i = 0; i <= last; i++)
        {
            Assert.Equal(map.GetChunk(0, 0).BiomeAt(last, i), map.GetChunk(1, 0).BiomeAt(0, i));
        }
    }

    [Fact]
    public void Regenerate_InPlace_MatchesFreshMapAndBumpsVersions()
    {
        var map = TerrainGenerator.Generate(Small);
        var other = Small with { Seed = 99 };
        TerrainGenerator.Regenerate(map, other);
        var fresh = TerrainGenerator.Generate(other);

        Assert.Equal(other, map.Settings);
        Assert.True(map.GetChunk(1, 1).Heights.SequenceEqual(fresh.GetChunk(1, 1).Heights));
        Assert.All(map.Chunks.ToArray(), c => Assert.Equal(2, c.Version));
    }

    [Fact]
    public void Generate_TracksHeightRange()
    {
        var map = TerrainGenerator.Generate(Small);
        var min = float.MaxValue;
        var max = float.MinValue;
        foreach (var chunk in map.Chunks)
        {
            foreach (var h in chunk.Heights)
            {
                (min, max) = (MathF.Min(min, h), MathF.Max(max, h));
            }
        }

        Assert.Equal(min, map.MinHeight);
        Assert.Equal(max, map.MaxHeight);
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(42UL)]
    [InlineData(1337UL)]
    [InlineData(987654321UL)]
    public void Generate_SpawnArea_IsDryPlains(ulong seed)
    {
        var s = TerrainSettings.Default with { Seed = seed };
        var map = TerrainGenerator.Generate(s);
        var center = s.SpawnCenter;
        var checkedSamples = 0;
        for (var z = 0; z < s.SamplesZ; z++)
        {
            for (var x = 0; x < s.SamplesX; x++)
            {
                var v = map.GetVertex(x, z);
                // The outline is irregular; half the mean radius is always inside.
                if (System.Numerics.Vector2.Distance(new(v.X, v.Z), center) > s.SpawnRadius * 0.5f)
                {
                    continue;
                }

                checkedSamples++;
                Assert.Equal(Biome.Plains, map.GetBiome(x, z));
                Assert.True(v.Y > s.Biomes.WaterLevel);
            }
        }

        Assert.True(checkedSamples > 300);
    }

    [Fact]
    public void Generate_LandBiome_MatchesBlendDominant()
    {
        var map = TerrainGenerator.Generate(Small);
        foreach (var chunk in map.Chunks)
        {
            for (var z = 0; z < chunk.SamplesPerSide; z++)
            {
                for (var x = 0; x < chunk.SamplesPerSide; x++)
                {
                    var biome = chunk.BiomeAt(x, z);
                    if (biome != Biome.Lake)
                    {
                        Assert.Equal(chunk.BlendAt(x, z).Dominant, biome);
                    }
                }
            }
        }
    }

    [Fact]
    public void Regenerate_DifferentLayout_Throws()
    {
        var map = TerrainGenerator.Generate(Small);

        Assert.Throws<ArgumentException>(() => TerrainGenerator.Regenerate(map, Small with { ChunksX = 4 }));
    }
}
