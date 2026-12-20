namespace Slowtrip.Sim;

/// <summary>Fixed-timestep accumulator. Allocation-free.</summary>
public struct SimClock(double step)
{
    private double _accumulator;

    public readonly double Step { get; } = step;

    /// <summary>Feeds elapsed real time, returns the number of fixed steps to run.</summary>
    public int Advance(double elapsed)
    {
        _accumulator += elapsed;
        var steps = (int)(_accumulator / Step);
        _accumulator -= steps * Step;
        return steps;
    }

    /// <summary>Interpolation factor in [0, 1) for rendering between steps.</summary>
    public readonly double Alpha => _accumulator / Step;
}
