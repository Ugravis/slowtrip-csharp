namespace Slowtrip.Sim.Terrain;

/// <summary>Which generator fills a <see cref="TerrainMap"/>.</summary>
public enum MapKind
{
    /// <summary>Procedural relief: plains, hills, mountains, lakes.</summary>
    World,

    /// <summary>Flat grey test ground, no water, for tuning vehicles and props.</summary>
    Lab,
}
