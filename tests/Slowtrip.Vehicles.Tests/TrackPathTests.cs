using System.Numerics;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>The line a belt is drawn along.</summary>
public class TrackPathTests
{
    [Theory]
    [MemberData(nameof(TrackTests.Tracked), MemberType = typeof(TrackTests))]
    public void Belt_LiesOnTheGround_AndClearsEveryWheel(string id)
    {
        var d = TestWorld.Load(id);
        var points = Belt(id, 0f, out var circles);
        Assert.InRange(points.Min(p => p.Y), -1e-3f, 1e-3f); // Its outer face.
        Assert.InRange(points.Max(p => p.Y), d.Tracks!.Highest - 0.05f, d.Tracks.Highest + 0.05f);
        for (var i = 0; i < points.Length; i++)
        {
            var (from, to) = (points[i], points[(i + 1) % points.Length]);
            foreach (var circle in circles)
            {
                var along = Math.Clamp(Vector2.Dot(circle.Center - from, to - from) / MathF.Max((to - from).LengthSquared(), 1e-9f), 0f, 1f);
                var distance = Vector2.Distance(circle.Center, Vector2.Lerp(from, to, along));
                Assert.True(distance > circle.Radius, $"{distance} m from the middle of a wheel of {circle.Radius} m"); // Never through one.
            }
        }

        Assert.InRange(TrackPath.LinkCount(d), 40, 130);
    }

    /// <summary>A wheel pushed up takes the belt with it.</summary>
    [Fact]
    public void WheelPushedUp_TakesTheBeltAlong()
    {
        var points = Belt("tracked_transport", 0.2f, out var circles);
        var wheel = circles[3]; // After the front end, the third road wheel.
        Assert.Equal(0.2f, wheel.Center.Y - wheel.Radius - 0.05f, 3);
        Assert.Contains(points, p => MathF.Abs(Vector2.Distance(p, wheel.Center) - wheel.Radius - 0.05f) < 1e-3f);
    }

    /// <summary>A rock between two wheels: the belt passes over it, and comes back down on both sides.</summary>
    [Fact]
    public void Rock_BendsTheBelt()
    {
        var d = TestWorld.Load("tracked_transport");
        Belt(d.Id, 0f, out var wheels);
        var circles = new TrackCircle[TrackPath.MostCircles];
        wheels.CopyTo(circles, 0);
        var rock = new Vector2(0f, 0.12f);
        var count = TrackPath.AddContacts(d, circles, wheels.Length, [new Vector2(1.17f, 0f), rock, new Vector2(-1.17f, 0f)]);
        Assert.Equal(wheels.Length + 1, count); // Flat ground bends nothing.
        var points = new Vector2[TrackPath.MostPoints];
        points = points[..TrackPath.Build(circles.AsSpan(0, count), d.Tracks!.BeltThickness, points)];
        Assert.Contains(points, p => Vector2.Distance(p, rock) < 1e-3f);
        Assert.InRange(points.Min(p => p.Y), -1e-3f, 1e-3f);
    }

    /// <param name="lift">Of the third road wheel, m.</param>
    private static Vector2[] Belt(string id, float lift, out TrackCircle[] circles)
    {
        var d = TestWorld.Load(id);
        var wheels = new WheelPose[d.WheelCount];
        for (var i = 0; i < wheels.Length; i++)
        {
            wheels[i].Center = TrackPath.RestCenter(d, i) + new Vector3(0f, i / 2 == 2 ? lift : 0f, 0f);
        }

        var all = new TrackCircle[TrackPath.MostCircles];
        circles = all[..TrackPath.Circles(d, 0, wheels, 0f, all)];
        var points = new Vector2[TrackPath.MostPoints];
        return points[..TrackPath.Build(circles, d.Tracks!.BeltThickness, points)];
    }
}
