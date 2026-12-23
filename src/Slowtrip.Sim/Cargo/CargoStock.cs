namespace Slowtrip.Sim.Cargo;

/// <summary>So many units of each <see cref="CargoKind"/>, with their total volume and weight. Allocation-free once created.</summary>
public sealed class CargoStock
{
    private readonly int[] _counts = new int[CargoCatalog.Count];

    /// <summary>Units of a kind. Never negative.</summary>
    public int this[CargoKind kind]
    {
        get => _counts[(int)kind];
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            var change = value - _counts[(int)kind];
            if (change == 0)
            {
                return;
            }

            var spec = CargoCatalog.Of(kind);
            _counts[(int)kind] = value;
            Units += change;
            Volume += change * spec.Volume;
            Weight += change * spec.Weight;
            Version++;
        }
    }

    /// <summary>Units of every kind together.</summary>
    public int Units { get; private set; }

    /// <summary>In litres.</summary>
    public int Volume { get; private set; }

    /// <summary>In kg.</summary>
    public int Weight { get; private set; }

    /// <summary>Grows with every change: a reader compares it to notice one.</summary>
    public int Version { get; private set; }

    public void CopyFrom(CargoStock other)
    {
        for (var i = 0; i < _counts.Length; i++)
        {
            this[(CargoKind)i] = other._counts[i];
        }
    }

    public void Clear()
    {
        for (var i = 0; i < _counts.Length; i++)
        {
            this[(CargoKind)i] = 0;
        }
    }
}
