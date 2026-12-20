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
        var settings = map.Settings;
        if (settings.Kind == MapKind.Lab)
        {
            foreach (var chunk in map.Chunks)
            {
                FillFlat(chunk, TerrainSettings.LabGroundHeight);
            }
        }
        else
        {
            var field = new TerrainField(settings);
            Parallel.For(0, map.Chunks.Length, i => FillChunk(map.Chunks[i], settings, field));
        }

        map.UpdateHeightRange();
    }

    /// <summary>Flat plains at <paramref name="height"/>: the whole map is one spawn-level floor.</summary>
    private static void FillFlat(TerrainChunk chunk, float height)
    {
        chunk.WritableHeights.Fill(height);
        chunk.WritableBiomes.Clear(); // Biome.Plains.
        chunk.WritableBlends.Clear();
        chunk.MarkChanged();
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
