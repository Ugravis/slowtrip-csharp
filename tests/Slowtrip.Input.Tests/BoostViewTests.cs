using Slowtrip.Input;
using Slowtrip.Render;
using Xunit;

namespace Slowtrip.Input.Tests;

public class BoostViewTests
{
    [Fact]
    public void Widening_GrowsWithTheBoostAndTheSpeed()
    {
        Assert.Equal(0f, BoostView.Widening(false, 0f, 10f));
        var boosted = BoostView.Widening(false, 1f, 0f);
        var fast = BoostView.Widening(false, 0f, 80f);
        Assert.True(boosted > BoostView.Widening(true, 0f, 0f)); // More than a sprint.
        Assert.Equal(boosted + fast, BoostView.Widening(false, 1f, 200f), 1e-5f);
    }

    [Fact]
    public void Apply_EasesTheSameAtAnyFrameRateAndFollowsTheStrength()
    {
        var steady = new Camera { FovY = 1f };
        BoostView slow = default, quick = default;
        for (var i = 0; i < 30; i++)
        {
            slow.Update(0.1f, 1f / 30f);
            quick.Update(0.1f, 1f / 60f);
            quick.Update(0.1f, 1f / 60f);
        }

        Assert.Equal(slow.Apply(steady, 1f).FovY, quick.Apply(steady, 1f).FovY, 1e-4f);
        Assert.InRange(slow.Apply(steady, 1f).FovY, 1.09f, 1.1f);
        Assert.Equal(1f, slow.Apply(steady, 0f).FovY);
    }
}
