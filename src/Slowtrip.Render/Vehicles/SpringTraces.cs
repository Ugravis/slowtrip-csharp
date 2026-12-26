using System.Numerics;

namespace Slowtrip.Render.Vehicles;

/// <summary>Where the coil and air springs of an axle went, for a drawing that has to outline them: their round faces have no edges.</summary>
internal sealed class SpringTraces
{
    private const int Capacity = 4;

    private readonly (Vector3 From, Vector3 To, float Radius, int Turns)[] _items = new (Vector3, Vector3, float, int)[Capacity];
    private int _count;

    public ReadOnlySpan<(Vector3 From, Vector3 To, float Radius, int Turns)> Items => _items.AsSpan(0, _count);

    public void Clear() => _count = 0;

    /// <param name="turns">Of a coil; 0 for an air bag.</param>
    public void Add(Vector3 from, Vector3 to, float radius, int turns) => _items[_count++] = (from, to, radius, turns);
}
