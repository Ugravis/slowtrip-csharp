using System.Numerics;
using Slowtrip.Input;
using Slowtrip.Render;
using Xunit;

namespace Slowtrip.Input.Tests;

public class FallViewTests
{
    [Fact]
    public void Fall_LastsLongerAndGoesLowerTheHarderItIs()
    {
        var soft = Run(1f);
        var hard = Run(30f);
        Assert.InRange(soft.Time, 0.4f, 0.6f);
        Assert.InRange(hard.Time, 1f, 1.2f);
        Assert.True(hard.Lowest < soft.Lowest - 0.4f);
        Assert.True(hard.Lowest > 0.2f);
        Assert.True(hard.Tilt > soft.Tilt * 3f);
        Assert.True(FallView.Slide(30f) > FallView.Slide(1f));
    }

    private static (float Time, float Lowest, float Tilt) Run(float speed)
    {
        const float Step = 1f / 60f;
        var shown = Camera.Create(new Vector3(0f, 3f, 6f), 0f, -0.2f);
        var standing = Camera.Create(new Vector3(0f, 1.7f, -4f), 0.3f, 0f);
        var fall = default(FallView);
        Assert.False(fall.Active);
        fall.Start(new Vector3(0f, 1.5f, 0f), 0f, speed, 1f, shown);
        Assert.Equal(shown.Position, fall.View(standing, 0f).Position);
        var (time, lowest, tilt) = (0f, 9f, 0f);
        var last = shown.Position;
        while (fall.Active)
        {
            fall.Update(Step);
            time += Step;
            var view = fall.View(standing, 0f);
            lowest = MathF.Min(lowest, view.Position.Y);
            tilt = MathF.Max(tilt, view.Roll);
            Assert.True(Vector3.Distance(last, view.Position) < 2f);
            last = view.Position;
        }

        var end = fall.View(standing, 0f); // On their feet: nothing jumps.
        Assert.True(Vector3.Distance(standing.Position, end.Position) < 1e-4f);
        Assert.Equal(standing.Yaw, end.Yaw, 1e-4f);
        Assert.Equal(0f, end.Roll, 1e-4f);
        return (time, lowest, tilt);
    }
}
