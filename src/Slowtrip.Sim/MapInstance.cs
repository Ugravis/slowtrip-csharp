using System.Numerics;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.Sim;

/// <summary>
/// Simulation state of one map: its terrain now, its entities (vehicles, props) later. Maps are
/// fully independent: switching maps keeps every instance as it was; only the active one ticks.
/// </summary>
public sealed class MapInstance
{
    public MapInstance(in TerrainSettings settings) => Terrain = TerrainGenerator.Generate(settings);

    public MapKind Kind => Terrain.Settings.Kind;

    public TerrainMap Terrain { get; }

    public SpawnZone Spawn => Terrain.Settings.Spawn;

    /// <summary>Ground height of the (flat) spawn.</summary>
    public float SpawnHeight => Terrain.SampleHeight(Spawn.Center.X, Spawn.Center.Y);

    /// <summary>Regenerates the terrain in place. The map kind cannot change: a map is one kind for life.</summary>
    public void Regenerate(in TerrainSettings settings)
    {
        if (settings.Kind != Kind)
        {
            throw new ArgumentException($"A {Kind} map cannot become {settings.Kind}.", nameof(settings));
        }

        TerrainGenerator.Regenerate(Terrain, settings);
    }

    /// <summary>Point on the spawn ground, <paramref name="inset"/> meters behind its front (+Z) edge.</summary>
    public Vector3 SpawnFrontPoint(float inset)
    {
        var anchor = Spawn.FrontAnchor(inset);
        return new Vector3(anchor.X, Terrain.SampleHeight(anchor.X, anchor.Y), anchor.Y);
    }

    /// <summary>Simulated seconds of this map. Does not advance while another map is shown.</summary>
    public double Time { get; private set; }

    /// <summary>One fixed simulation step. Only the clock yet (vehicles, physics, deformation later).</summary>
    public void Tick(float dt) => Time += dt;
}
