namespace Slowtrip.App.Diagnostics;

/// <summary>
/// Rolling frame statistics over a fixed window. Pre-allocated, no allocation per frame.
/// Aggregates refresh every <see cref="RefreshSeconds"/> so the readout stays legible.
/// </summary>
public sealed class FrameStats
{
    public const int HistoryLength = 240;
    private const double RefreshSeconds = 0.25;

    private readonly float[] _frameMs = new float[HistoryLength];
    private int _head;
    private int _count;
    private double _sinceRefresh;
    private long _lastAllocated = GC.GetAllocatedBytesForCurrentThread();

    /// <summary>Frame durations in ms, oldest first once <see cref="HistoryOffset"/> is applied.</summary>
    public ReadOnlySpan<float> History => _frameMs;

    /// <summary>Index of the oldest sample, for ImGui's PlotLines values_offset.</summary>
    public int HistoryOffset => _count < HistoryLength ? 0 : _head;

    public float AverageMs { get; private set; }

    public float MinMs { get; private set; }

    public float MaxMs { get; private set; }

    public float Fps => AverageMs > 0f ? 1000f / AverageMs : 0f;

    public double UpdateMs { get; private set; }

    public double RecordMs { get; private set; }

    public double SwapchainWaitMs { get; private set; }

    public double SubmitMs { get; private set; }

    /// <summary>Managed bytes allocated by the game thread during the last frame. Target: 0.</summary>
    public long AllocatedBytesLastFrame { get; private set; }

    public static int Gen0Collections => GC.CollectionCount(0);

    public static int Gen1Collections => GC.CollectionCount(1);

    public static int Gen2Collections => GC.CollectionCount(2);

    public void Record(double frameSeconds, double updateMs, double recordMs, double waitMs, double submitMs)
    {
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        AllocatedBytesLastFrame = allocated - _lastAllocated;
        _lastAllocated = allocated;

        _frameMs[_head] = (float)(frameSeconds * 1000.0);
        _head = (_head + 1) % HistoryLength;
        _count = Math.Min(_count + 1, HistoryLength);

        _sinceRefresh += frameSeconds;
        if (_sinceRefresh < RefreshSeconds && AverageMs > 0f)
        {
            return;
        }

        _sinceRefresh = 0;
        UpdateMs = updateMs;
        RecordMs = recordMs;
        SwapchainWaitMs = waitMs;
        SubmitMs = submitMs;

        float sum = 0f, min = float.MaxValue, max = 0f;
        for (var i = 0; i < _count; i++)
        {
            var v = _frameMs[i];
            sum += v;
            min = MathF.Min(min, v);
            max = MathF.Max(max, v);
        }

        AverageMs = sum / _count;
        MinMs = min;
        MaxMs = max;
    }
}
