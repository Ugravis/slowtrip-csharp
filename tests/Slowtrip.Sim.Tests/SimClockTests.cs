using Slowtrip.Sim;
using Xunit;

namespace Slowtrip.Sim.Tests;

public class SimClockTests
{
    [Fact]
    public void Advance_ReturnsWholeSteps_AndKeepsRemainder()
    {
        var clock = new SimClock(0.01);

        Assert.Equal(2, clock.Advance(0.025));
        Assert.Equal(0.5, clock.Alpha, precision: 6);
    }

    [Fact]
    public void Advance_AccumulatesAcrossCalls()
    {
        var clock = new SimClock(0.01);

        Assert.Equal(0, clock.Advance(0.006));
        Assert.Equal(1, clock.Advance(0.006));
    }
}
