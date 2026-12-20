namespace Slowtrip.Sim.Terrain;

/// <summary>Dominant landform of a terrain sample. Stored as one byte per sample.</summary>
public enum Biome : byte
{
    Plains,
    Hills,
    Mountains,
    Lake,
}
