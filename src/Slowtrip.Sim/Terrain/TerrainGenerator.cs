namespace Slowtrip.Sim.Terrain;

/// <summary>Fills a <see cref="TerrainMap"/> from a <see cref="TerrainField"/>. Deterministic per seed.</summary>
public static class TerrainGenerator
{
    public static TerrainMap Generate(TerrainSettings settings)
    {
        var map = new TerrainMap(settings);
        Fill(map);
        return map;
    }

    /// <summary>
    /// Regenerates <paramref name="map"/> in place with new parameters over the same chunk layout.
    /// Every chunk's version bumps, so meshes and colliders rebuild.
    /// </summary>
    public static void Regenerate(TerrainMap map, TerrainSettings settings)
    {
        map.Reconfigure(settings);
        Fill(map);
    }

    private static void Fill(TerrainMap map)
    {
        // Chunks are independent and the field is read-only: fill them in parallel. Runs on
        // (re)generation only, never per frame.
        var field = new TerrainField(map.Settings);
        var settings = map.Settings;
        Parallel.For(0, map.Chunks.Length, i => FillChunk(map.Chunks[i], settings, field));
        map.UpdateHeightRange();
    }

    private static void FillChunk(TerrainChunk chunk, in TerrainSettings s, TerrainField field)
    {
        var heights = chunk.WritableHeights;
        var biomes = chunk.WritableBiomes;
        var blends = chunk.WritableBlends;
        var side = s.SamplesPerSide;
        var originX = chunk.ChunkX * s.ChunkCells;
        var originZ = chunk.ChunkZ * s.ChunkCells;

        for (var z = 0; z < side; z++)
        {
            for (var x = 0; x < side; x++)
            {
                // Sample from global indices so shared borders match exactly.
                var p = TerrainLattice.VertexXZ(s, originX + x, originZ + z);
                var i = (z * side) + x;
                heights[i] = field.Sample(p.X, p.Y, out biomes[i], out blends[i]);
            }
        }

        chunk.MarkChanged();
    }
}
