using Slowtrip.Gameplay.Stats;
using Xunit;

namespace Slowtrip.Gameplay.Tests;

public class PlayStatsTests
{
    private const float Dt = 1f / 120f;

    private static void Run(ref PlayStats stats, int steps, float speed, bool driving, bool engine)
    {
        for (var i = 0; i < steps; i++)
        {
            stats.Step(Dt, speed, driving, engine);
        }
    }

    [Fact]
    public void Driving_WithEngine_CountsEverything()
    {
        var stats = new PlayStats();
        Run(ref stats, 120, 10f, driving: true, engine: true);

        Assert.Equal(1.0, stats.PlayTime, 4);
        Assert.Equal(1.0, stats.EngineTime, 4);
        Assert.Equal(10.0, stats.Distance, 3);
        Assert.Equal(10f, stats.MaxSpeed);
    }

    [Fact]
    public void Walking_CountsDistance_ButNeverMaxSpeedNorEngine()
    {
        var stats = new PlayStats();
        Run(ref stats, 120, 1.5f, driving: false, engine: true);

        Assert.Equal(1.5, stats.Distance, 3);
        Assert.Equal(0f, stats.MaxSpeed);
        Assert.Equal(0.0, stats.EngineTime);
    }

    [Fact]
    public void EngineOff_CountsPlayTimeOnly()
    {
        var stats = new PlayStats();
        Run(ref stats, 60, 0f, driving: true, engine: false);

        Assert.Equal(0.5, stats.PlayTime, 4);
        Assert.Equal(0.0, stats.EngineTime);
    }

    [Fact]
    public void MaxSpeed_KeepsThePeak()
    {
        var stats = new PlayStats();
        stats.Step(Dt, 30f, true, true);
        stats.Step(Dt, 12f, true, true);

        Assert.Equal(30f, stats.MaxSpeed);
    }

    [Fact]
    public void ZeroStep_ChangesNothing()
    {
        var stats = new PlayStats();
        stats.Step(0f, 50f, true, true);

        Assert.Equal(default, stats);
    }

    [Fact]
    public void Reset_ClearsEverything()
    {
        var stats = new PlayStats();
        Run(ref stats, 10, 20f, driving: true, engine: true);
        stats.Reset();

        Assert.Equal(default, stats);
    }
}
