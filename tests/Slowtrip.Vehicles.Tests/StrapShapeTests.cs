using System.Numerics;
using Slowtrip.Vehicles.Display;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class StrapShapeTests
{
    private const float HalfX = 0.4f;
    private const float HalfZ = 0.2f;

    /// <summary>A turned box is the hard case: sharp corners, far from round.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(0.5f)]
    public void Build_AroundABox_HoldsAllOfIt_AndStaysClose(float turn)
    {
        using var world = new TestWorld();
        var center = new Vector3(3f, 0.6f, -4f);
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn);
        AddBox(world, center, rotation);
        var strap = new StrapShape();
        strap.Fit(world.World, center, 0.4f);
        var points = new Vector3[StrapShape.MaxPoints];
        var end = center + new Vector3(0f, 0f, 1.2f);
        var count = strap.Build(end, Vector3.UnitZ, Vector3.UnitY, 0.02f, points);

        // The outline is closed, and every corner of the box is on its inner side.
        Assert.Equal(points[0], points[count - 2]);
        foreach (var (x, z) in ((float, float)[])[(-HalfX, -HalfZ), (HalfX, -HalfZ), (HalfX, HalfZ), (-HalfX, HalfZ)])
        {
            var corner = center + Vector3.Transform(new Vector3(x, 0f, z), rotation);
            for (var i = 0; i + 2 < count; i += 2)
            {
                var (a, b) = (points[i], points[i + 2]);
                var length = Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z));
                var loop = MathF.Max(Vector3.Distance(a, end), Vector3.Distance(b, end)) < 0.1f; // Around the ring.
                if (length > 1e-3f && !loop)
                {
                    var inside = Across(a, b, corner) * MathF.Sign(Across(a, b, center)) / length;
                    Assert.True(inside > -0.02f, $"Cuts {-inside} m into the corner {corner}.");
                }
            }
        }

        // It goes around the ring's bar, and stays close to the box elsewhere.
        Assert.Contains(points[..count], p => p.Z > end.Z + 0.019f);
        foreach (var p in points[..count].Where(p => Vector3.Distance(p, end) > 0.1f))
        {
            Assert.InRange(Vector2.Distance(new(p.X, p.Z), new(center.X, center.Z)), HalfZ, 0.55f);
        }
    }

    private static float Across(Vector3 a, Vector3 b, Vector3 point) => ((b.X - a.X) * (point.Z - a.Z)) - ((b.Z - a.Z) * (point.X - a.X));

    private static void AddBox(TestWorld world, Vector3 center, Quaternion rotation)
    {
        var vertices = new Vector3[8];
        for (var i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? -HalfX : HalfX, (i & 2) == 0 ? -0.6f : 0.6f, (i & 4) == 0 ? -HalfZ : HalfZ);
            vertices[i] = center + Vector3.Transform(corner, rotation);
        }

        int[] indices = [0, 4, 6, 0, 6, 2, 1, 3, 7, 1, 7, 5, 0, 1, 5, 0, 5, 4, 2, 6, 7, 2, 7, 3, 0, 2, 3, 0, 3, 1, 4, 5, 7, 4, 7, 6];
        world.World.AddStaticMesh(vertices, indices);
        world.World.OptimizeBroadPhase();
    }
}
