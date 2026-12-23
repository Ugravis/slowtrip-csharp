namespace Slowtrip.Vehicles.Display;

/// <summary>
/// Consumption as a trip computer shows it: the mean over the last <see cref="Window"/> seconds, renewed once a second.
/// Drops to 0 at once with the engine. Allocation-free after construction.
/// </summary>
public sealed class FuelRateAverage
{
    /// <summary>Seconds averaged: long enough to smooth gear changes, short enough to show a climb.</summary>
    public const int Window = 3;

    private readonly float[] _seconds = new float[Window]; // Mean of each of the last seconds, in a ring.
    private int _count;
    private int _next;
    private float _sum;
    private float _elapsed;

    /// <summary>Litres per minute.</summary>
    public float Value { get; private set; }

    /// <summary>Forgets the past: another vehicle.</summary>
    public void Reset()
    {
        _count = _next = 0;
        _sum = _elapsed = Value = 0f;
    }

    /// <summary>The consumption was <paramref name="rate"/> (litres per minute) for <paramref name="dt"/> seconds.</summary>
    public void Add(float rate, float dt)
    {
        if (rate <= 0f)
        {
            Reset();
            return;
        }

        if (_count == 0 && _elapsed == 0f)
        {
            Value = rate; // Engine just started: nothing to average yet.
        }

        _sum += rate * dt;
        _elapsed += dt;
        if (_elapsed < 1f)
        {
            return;
        }

        _seconds[_next] = _sum / _elapsed;
        _next = (_next + 1) % Window;
        _count = Math.Min(_count + 1, Window);
        _sum = _elapsed = 0f;
        var total = 0f;
        for (var i = 0; i < _count; i++)
        {
            total += _seconds[i];
        }

        Value = total / _count;
    }
}
