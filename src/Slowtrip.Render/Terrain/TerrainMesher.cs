using System.Numerics;
using System.Runtime.InteropServices;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.Render.Terrain;

[StructLayout(LayoutKind.Sequential)]
public struct TerrainVertex
{
    public Vector3 Position;
    public Vector3 Normal;

    public static readonly unsafe uint Size = (uint)sizeof(TerrainVertex);
}

/// <summary>Turns heightfield chunks into GPU-ready vertex and index data. Allocation-free.</summary>
public static class TerrainMesher
{
    public static int VertexCount(TerrainSettings s) => s.SamplesPerSide * s.SamplesPerSide;

    public static int IndexCount(TerrainSettings s) => s.ChunkCells * s.ChunkCells * 6;

    /// <summary>Writes world-space vertices. Normals read across chunk borders, so seams stay smooth.</summary>
    public static void BuildVertices(TerrainMap map, TerrainChunk chunk, Span<TerrainVertex> destination)
    {
        var s = map.Settings;
        var side = s.SamplesPerSide;
        var baseX = chunk.ChunkX * s.ChunkCells;
        var baseZ = chunk.ChunkZ * s.ChunkCells;
        var twoCells = 2f * s.CellSize;
        var heights = chunk.Heights;

        for (var z = 0; z < side; z++)
        {
            for (var x = 0; x < side; x++)
            {
                var gx = baseX + x;
                var gz = baseZ + z;
                var normal = new Vector3(
                    map.GetSample(gx - 1, gz) - map.GetSample(gx + 1, gz),
                    twoCells,
                    map.GetSample(gx, gz - 1) - map.GetSample(gx, gz + 1));

                ref var v = ref destination[(z * side) + x];
                v.Position = new Vector3(gx * s.CellSize, heights[(z * side) + x], gz * s.CellSize);
                v.Normal = Vector3.Normalize(normal);
            }
        }
    }

    /// <summary>Grid topology shared by every chunk. Counter-clockwise when seen from +Y.</summary>
    public static void BuildIndices(TerrainSettings s, Span<ushort> destination)
    {
        var side = s.SamplesPerSide;
        var i = 0;
        for (var z = 0; z < s.ChunkCells; z++)
        {
            for (var x = 0; x < s.ChunkCells; x++)
            {
                var a = (ushort)((z * side) + x);
                var b = (ushort)(a + side);
                var c = (ushort)(a + 1);
                var d = (ushort)(b + 1);
                destination[i++] = a;
                destination[i++] = b;
                destination[i++] = c;
                destination[i++] = c;
                destination[i++] = b;
                destination[i++] = d;
            }
        }
    }
}
