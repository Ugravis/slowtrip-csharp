using Slowtrip.Render.Terrain;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.App;

/// <summary>Launch options, from the command line.</summary>
/// <param name="Map">Map a new game starts on.</param>
/// <param name="Seed">Terrain seed.</param>
public sealed record GameOptions(MapKind Map, ulong Seed)
{
    /// <summary>Starts in game, without the start menu (benchmarks, dev).</summary>
    public bool SkipStartMenu { get; init; }

    public bool ShowChunks { get; init; }

    public bool ShowColliders { get; init; }

    /// <summary>Keeps the quick menu open without holding X (benchmarks, dev).</summary>
    public bool ShowQuickMenu { get; init; }

    public TerrainViewMode View { get; init; }

    public bool Contours { get; init; }
}
