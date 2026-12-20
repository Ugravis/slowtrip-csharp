using System.Numerics;
using Slowtrip.Render.Debug;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.App.Diagnostics;

/// <summary>
/// Chunk boundaries overlay (toggle with F3): vertical posts at chunk corners, with the camera's
/// chunk highlighted. Rebuilt only when the camera changes chunk or terrain heights change.
/// </summary>
public sealed class ChunkDebugView
{
    private const float PostExtraHeight = 30f;

    private static readonly uint PostColor = DebugLineRenderer.Rgba(230, 60, 50);
    private static readonly uint CurrentColor = DebugLineRenderer.Rgba(255, 220, 40);

    private TerrainMap _map;
    private readonly DebugLineRenderer _lines;
    private int _builtChunkX = int.MinValue;
    private int _builtChunkZ = int.MinValue;
    private long _builtVersions = -1;
    private bool _visible;

    public ChunkDebugView(TerrainMap map, DebugLineRenderer lines)
    {
        _map = map;
        _lines = lines;
    }

    /// <summary>Shows another map's chunks, e.g. after a map switch.</summary>
    public void Bind(TerrainMap map)
    {
        _map = map;
        _builtVersions = -1; // Forces a rebuild (or clear) on next update.
    }

    public bool Visible
    {
        get => _visible;
        set
        {
            _visible = value;
            _builtVersions = -1; // Forces a rebuild (or clear) on next update.
        }
    }

    /// <summary>Chunk under the camera, or (-1, -1) outside the map.</summary>
    public (int X, int Z) CameraChunk { get; private set; }

    public void Update(Vector3 cameraPosition)
    {
        var s = _map.Settings;
        var cx = (int)MathF.Floor(cameraPosition.X / s.ChunkWorldSize);
        var cz = (int)MathF.Floor(cameraPosition.Z / s.ChunkWorldSize);
        var inside = cx >= 0 && cz >= 0 && cx < s.ChunksX && cz < s.ChunksZ;
        CameraChunk = inside ? (cx, cz) : (-1, -1);

        if (!_visible)
        {
            if (_builtVersions != -2)
            {
                _lines.Clear();
                _builtVersions = -2;
            }

            return;
        }

        long versions = 0;
        foreach (var chunk in _map.Chunks)
        {
            versions += chunk.Version;
        }

        if (versions == _builtVersions && CameraChunk.X == _builtChunkX && CameraChunk.Z == _builtChunkZ)
        {
            return;
        }

        _builtVersions = versions;
        (_builtChunkX, _builtChunkZ) = CameraChunk;
        Rebuild();
    }

    private void Rebuild()
    {
        var s = _map.Settings;
        var top = s.MaxHeight + PostExtraHeight;
        _lines.Clear();

        // Vertical posts at every chunk corner; the camera chunk's four corners stand out.
        for (var cz = 0; cz <= s.ChunksZ; cz++)
        {
            for (var cx = 0; cx <= s.ChunksX; cx++)
            {
                var isCurrent = (cx == _builtChunkX || cx == _builtChunkX + 1)
                    && (cz == _builtChunkZ || cz == _builtChunkZ + 1);
                var bottom = _map.GetVertex(cx * s.ChunkCells, cz * s.ChunkCells);
                _lines.AddLine(bottom, bottom with { Y = top }, isCurrent ? CurrentColor : PostColor);
            }
        }
    }
}
