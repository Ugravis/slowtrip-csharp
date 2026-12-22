using System.Numerics;
using Slowtrip.Input;
using Xunit;

namespace Slowtrip.Input.Tests;

public class PanelTiltTests
{
    private const float Distance = 900f;
    private static readonly Vector2 HalfSize = new(320f, 200f);

    private static PanelTilt Leaning(Vector2 cursor)
    {
        var tilt = PanelTilt.Flat(Distance);
        tilt.Update(cursor, HalfSize, Distance, 10f);
        return tilt;
    }

    [Fact]
    public void Flat_changes_nothing()
    {
        var p = new Vector2(120f, -80f);
        Assert.True(Vector2.Distance(p, PanelTilt.Flat(Distance).Project(p)) < 1e-3f);
    }

    [Theory]
    [InlineData(320f, 200f)]
    [InlineData(-320f, 40f)]
    [InlineData(5000f, -5000f)]
    public void Unproject_inverts_project(float x, float y)
    {
        var tilt = Leaning(new Vector2(x, y));
        foreach (var p in new[] { Vector2.Zero, HalfSize, -HalfSize, new Vector2(-200f, 90f) })
        {
            Assert.True(Vector2.Distance(p, tilt.Unproject(tilt.Project(p))) < 0.01f);
        }
    }

    [Fact]
    public void The_side_under_the_cursor_recedes()
    {
        var tilt = Leaning(new Vector2(HalfSize.X, 0f));
        var right = tilt.Project(new Vector2(HalfSize.X, 0f)).X;
        var left = -tilt.Project(new Vector2(-HalfSize.X, 0f)).X;
        Assert.True(right < left);
    }
}
