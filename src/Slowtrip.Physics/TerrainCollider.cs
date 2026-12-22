using System.Numerics;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.Physics;

/// <summary>
/// Turns a <see cref="TerrainMap"/> into static Jolt meshes, one body per chunk. Same jittered
/// vertices and same cell split as <see cref="TerrainMap.SampleHeight"/> and the rendered mesh, so
/// wheels touch exactly the ground that is drawn. Chunks are built in parallel. Build-time only: allocates.
/// </summary>
public static class TerrainCollider
{
    public static void Build(PhysicsWorld world, TerrainMap map)
    {
        var s = map.Settings;
        var meshes = new StaticMesh[s.ChunksX * s.ChunksZ];
        Parallel.For(0, meshes.Length, chunk => meshes[chunk] = BuildChunk(map, chunk % s.ChunksX, chunk / s.ChunksX));
        var surface = new TerrainSurface(map);
        foreach (var mesh in meshes)
        {
            world.AddStaticMesh(mesh, surface);
        }

        world.OptimizeBroadPhase();
    }

    private static StaticMesh BuildChunk(TerrainMap map, int chunkX, int chunkZ)
    {
        var cells = map.Settings.ChunkCells;
        var side = cells + 1;
        var vertices = new Vector3[side * side];
        var indices = new int[cells * cells * 6];
        for (var z = 0; z < side; z++)
        {
            for (var x = 0; x < side; x++)
            {
                vertices[(z * side) + x] = map.GetVertex((chunkX * cells) + x, (chunkZ * cells) + z);
            }
        }

        var i = 0;
        for (var z = 0; z < cells; z++)
        {
            for (var x = 0; x < cells; x++)
            {
                var a = (z * side) + x; // (x, z)
                var b = a + side; // (x, z + 1)
                var c = a + 1; // (x + 1, z)
                var d = b + 1; // (x + 1, z + 1)

                // Counter-clockwise seen from above: front faces point up.
                indices[i++] = a;
                indices[i++] = b;
                indices[i++] = c;
                indices[i++] = c;
                indices[i++] = b;
                indices[i++] = d;
            }
        }

        return PhysicsWorld.PrepareStaticMesh(vertices, indices);
    }
}
