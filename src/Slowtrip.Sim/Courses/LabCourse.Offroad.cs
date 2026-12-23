using System.Numerics;
using Slowtrip.Sim.Anchors;
using Slowtrip.Sim.Noise;

namespace Slowtrip.Sim.Courses;

/// <summary>Natural ground lanes: rock garden, forest trail, rough and hard ground.</summary>
public sealed partial class LabCourse
{
    private const float GridCell = 0.3f; // Height-grid resolution of the natural grounds, in meters.

    /// <summary>
    /// 150 m corridor of rocks, progressive: few small ones (15 cm) at the entry, then larger and
    /// denser, up to packed 75 cm boulders at the end.
    /// </summary>
    private float RockGarden(in CourseFrame f, CourseMesh solid)
    {
        const float Length = 150f;
        var end = LaneRunIn + Length;
        Fill(f, -LaneWidth * 0.5f, LaneWidth * 0.5f, LaneRunIn, end, DirtFill);
        foreach (var t in (ReadOnlySpan<float>)[0f, 0.25f, 0.5f, 0.75f, 1f])
        {
            Value(f, LaneRunIn + (t * (Length - 6f)) + 2f, $"{RockSize(t) * 100f:0} cm");
        }

        var i = 0;
        var row = LaneRunIn + 1f;
        while (row < end - 1f)
        {
            var t = (row - LaneRunIn) / Length;
            var size = RockSize(t);
            var pitch = 1.2f + (1.8f * size);
            var keep = 0.3f + (0.7f * t); // Sparse at first, packed at the end.
            for (var u = -ObstacleHalfWidth + (pitch * 0.5f); u < ObstacleHalfWidth; u += pitch, i++)
            {
                if (Random01(i, 0xA4u) > keep)
                {
                    continue;
                }

                var ju = (Random01(i, 0xA1u) - 0.5f) * pitch * 0.6f;
                var jv = (Random01(i, 0xA2u) - 0.5f) * pitch * 0.6f;
                var s = size * (0.8f + (0.4f * Random01(i, 0xA3u)));
                Rock(solid, f.Point(Math.Clamp(u + ju, -ObstacleHalfWidth, ObstacleHalfWidth), row + jv, 0f), s, i);
            }

            row += pitch;
        }

        return end + LaneRunIn;

        static float RockSize(float t) => 0.15f + (0.6f * MathF.Pow(t, 1.5f)); // Slow growth first.
    }

    /// <summary>About 185 m: twigs and pebbles, then logs across growing from 15 to 50 cm, then stumps, branch piles and rocks.</summary>
    private float ForestTrail(in CourseFrame f, CourseMesh solid)
    {
        const float PartA = 60f;
        const float PartB = 65f;
        const float PartC = 60f;
        var end = LaneRunIn + PartA + PartB + PartC;
        Fill(f, -LaneWidth * 0.5f, LaneWidth * 0.5f, LaneRunIn, end, DirtFill);

        // Twigs and pebbles.
        for (var i = 0; i < 50; i++)
        {
            var v = LaneRunIn + (PartA * Random01(i, 0xB1u));
            var u = (Random01(i, 0xB2u) - 0.5f) * 2f * ObstacleHalfWidth;
            Branch(solid, f, u, v, 0f, 0.8f + (1.7f * Random01(i, 0xB3u)), 0.025f + (0.035f * Random01(i, 0xB4u)), i);
        }

        for (var i = 0; i < 140; i++)
        {
            var v = LaneRunIn + (PartA * Random01(i, 0xB5u));
            var u = (Random01(i, 0xB6u) - 0.5f) * 2f * ObstacleHalfWidth;
            Rock(solid, f.Point(u, v, 0f), 0.04f + (0.07f * Random01(i, 0xB7u)), 1000 + i);
        }

        // Logs across.
        var logStart = LaneRunIn + PartA + 5f;
        for (var k = 0; k < 8; k++)
        {
            var diameter = 0.15f + (k * 0.05f);
            var v = logStart + (k * 7.5f);
            Value(f, v, $"{diameter * 100f:0} cm");
            var yaw = (Random01(k, 0xB8u) - 0.5f) * Radians(30f);
            var log = f.Offset(0f, v).Turned(yaw);
            var r = diameter * 0.5f;
            solid.AddCylinder(log.Point(-ObstacleHalfWidth - 0.3f, 0f, r * 0.9f), log.Point(ObstacleHalfWidth + 0.3f, 0f, r * 0.9f), r, 12, Bark, Wood);
        }

        // Stumps, branch piles, rocks.
        var partC = LaneRunIn + PartA + PartB;
        for (var i = 0; i < 12; i++)
        {
            var v = partC + 3f + ((PartC - 6f) * (i + Random01(i, 0xC1u)) / 12f);
            var u = (Random01(i, 0xC2u) - 0.5f) * 2f * (ObstacleHalfWidth - 0.6f);
            var r = 0.22f + (0.18f * Random01(i, 0xC3u));
            var h = 0.3f + (0.3f * Random01(i, 0xC4u));
            Stump(solid, f.Point(u, v, 0f), r, h);
        }

        for (var p = 0; p < 6; p++)
        {
            var v = partC + 6f + (p * 9f) + (3f * Random01(p, 0xC5u));
            var u = (Random01(p, 0xC6u) - 0.5f) * 2f * (ObstacleHalfWidth - 1f);
            for (var k = 0; k < 7; k++)
            {
                var n = (p * 16) + k;
                Branch(solid, f, u + ((Random01(n, 0xC7u) - 0.5f) * 1.2f), v + ((Random01(n, 0xC8u) - 0.5f) * 1.2f), k * 0.07f,
                    1.5f + Random01(n, 0xC9u), 0.04f + (0.04f * Random01(n, 0xCAu)), 500 + n);
            }
        }

        for (var i = 0; i < 9; i++)
        {
            var v = partC + 2f + ((PartC - 4f) * Random01(i, 0xCBu));
            var u = (Random01(i, 0xCCu) - 0.5f) * 2f * ObstacleHalfWidth;
            Rock(solid, f.Point(u, v, 0f), 0.2f + (0.25f * Random01(i, 0xCDu)), 2000 + i);
        }

        return end + LaneRunIn;
    }

    /// <summary>180 m raised band of smooth mounds growing from 15 to 90 cm, strewn with stones and branches.</summary>
    private float RoughGround(in CourseFrame f, CourseMesh solid)
    {
        const float Length = 180f;
        var noise = new SimplexNoise2D(Seed ^ 0x0D);
        var half = (LaneWidth * 0.5f) - 0.3f; // Inside the lane outline.
        float Height(float u, float v)
        {
            var t = Math.Clamp((v - LaneRunIn) / Length, 0f, 1f);
            var amplitude = 0.15f + (0.75f * t);
            var mound = 0.5f + (0.5f * noise.Sample(u / 5.0, v / 5.0));
            var edge = MathF.Min(half - MathF.Abs(u), MathF.Min(v - LaneRunIn, LaneRunIn + Length - v));
            return Rimmed(0.1f + (amplitude * mound * mound), edge, 2f);
        }

        solid.AddHeightGrid(f, -half, half, LaneRunIn, LaneRunIn + Length, (int)(2f * half / GridCell), (int)(Length / GridCell), Height, Dirt,
            (_, _, h) => Vector3.Lerp(Dirt * 0.92f, Dirt * 1.05f, Math.Clamp(h, 0f, 1f)));
        Value(f, LaneRunIn + 2f, "15 cm");
        Value(f, LaneRunIn + (Length * 0.5f), "50 cm");
        Value(f, LaneRunIn + Length - 4f, "90 cm");
        Scatter(solid, f, Height, LaneRunIn, Length, half - 0.8f, stones: 70, stoneSize: (0.08f, 0.25f), branches: 30, branchRadius: (0.03f, 0.06f), salt: 0xD0u);
        return LaneRunIn + Length + LaneRunIn;
    }

    /// <summary>
    /// 200 m, 12 m wide raised band: rolling hills, crests, two winding ruts, rocks, logs and big
    /// branches. Hard from the start.
    /// </summary>
    private float HardGround(in CourseFrame f, CourseMesh solid)
    {
        const float Length = 200f;
        const float Width = 12f;
        const float Base = 0.3f; // Raised floor, so the ruts can sink into it.
        var hills = new SimplexNoise2D(Seed ^ 0x4A);
        var ridges = new SimplexNoise2D(Seed ^ 0x4B);
        var half = (Width * 0.5f) - 0.3f;
        float Height(float u, float v)
        {
            var hill = 1.0f * (0.5f + (0.5f * hills.Sample(u / 12.0, v / 12.0)));
            var crest = 1f - MathF.Abs(ridges.Sample(u / 8.0, v / 8.0));
            crest = 0.45f * crest * crest;
            var ruts = Rut(u - (-2.2f + (1.4f * MathF.Sin(v / 18f)))) + Rut(u - (2.0f + (1.5f * MathF.Sin((v / 15f) + 1f))));
            var edge = MathF.Min(half - MathF.Abs(u), MathF.Min(v - LaneRunIn, LaneRunIn + Length - v));
            return Rimmed(MathF.Max(RimHeight, Base + hill + crest - ruts), edge, 2f);
        }

        static float Rut(float d)
        {
            const float RutHalfWidth = 0.65f;
            const float RutDepth = 0.3f;
            var x = MathF.Abs(d) / RutHalfWidth;
            return x < 1f ? RutDepth * 0.5f * (1f + MathF.Cos(MathF.PI * x)) : 0f;
        }

        solid.AddHeightGrid(f, -half, half, LaneRunIn, LaneRunIn + Length, (int)(2f * half / GridCell), (int)(Length / GridCell), Height, Dirt,
            (_, _, h) => Vector3.Lerp(Dirt * 0.88f, Dirt * 1.05f, Math.Clamp(h * 0.6f, 0f, 1f)));
        Scatter(solid, f, Height, LaneRunIn, Length, half - 1f, stones: 60, stoneSize: (0.2f, 0.5f), branches: 26, branchRadius: (0.07f, 0.13f), salt: 0xE0u);

        // A few logs across, lying on the relief.
        for (var k = 0; k < 7; k++)
        {
            var v = LaneRunIn + 12f + (k * 26f) + (6f * Random01(k, 0xE9u));
            var log = f.Offset(0f, v).Turned((Random01(k, 0xEAu) - 0.5f) * Radians(50f));
            var length = 3f + (3f * Random01(k, 0xEBu));
            var r = 0.12f + (0.1f * Random01(k, 0xECu));
            var la = f.ToLocal(log.PointXZ(-length * 0.5f, 0f));
            var lb = f.ToLocal(log.PointXZ(length * 0.5f, 0f));
            solid.AddCylinder(f.Point(la.X, la.Y, Height(la.X, la.Y) + (r * 0.8f)), f.Point(lb.X, lb.Y, Height(lb.X, lb.Y) + (r * 0.8f)), r, 10, Bark, Wood);
        }

        return LaneRunIn + Length + LaneRunIn;
    }

    private const float RimHeight = 0.06f; // Low rim along the edges of a raised ground, so that they run straight.
    private const float RimBand = 0.6f; // Width over which the rim rises from below the ground.

    /// <summary>
    /// Height of a raised ground at <paramref name="edge"/> meters from its nearest border: rises from
    /// below the ground to <see cref="RimHeight"/> over <see cref="RimBand"/>, a constant height so
    /// that the border it emerges along is straight, then eases to <paramref name="relief"/> over
    /// <paramref name="ease"/> meters (0: <paramref name="relief"/> stacked on the rim).
    /// </summary>
    private static float Rimmed(float relief, float edge, float ease)
    {
        var rim = RimHeight * SmoothStep(edge / RimBand);
        return ease <= 0f ? rim + relief
            : edge <= RimBand ? rim
            : RimHeight + ((relief - RimHeight) * SmoothStep((edge - RimBand) / ease));
    }

    /// <summary>Stones and branches on a height field, sitting on its surface.</summary>
    private void Scatter(CourseMesh solid, in CourseFrame f, Func<float, float, float> height, float v0, float length, float halfWidth,
        int stones, (float Min, float Max) stoneSize, int branches, (float Min, float Max) branchRadius, uint salt)
    {
        for (var i = 0; i < stones; i++)
        {
            var u = (Random01(i, salt) - 0.5f) * 2f * halfWidth;
            var v = v0 + 3f + ((length - 6f) * Random01(i, salt + 1));
            var size = stoneSize.Min + ((stoneSize.Max - stoneSize.Min) * Random01(i, salt + 2));
            Rock(solid, f.Point(u, v, height(u, v)), size, (int)salt * 100 + i);
        }

        for (var i = 0; i < branches; i++)
        {
            var u = (Random01(i, salt + 3) - 0.5f) * 2f * halfWidth;
            var v = v0 + 3f + ((length - 6f) * Random01(i, salt + 4));
            var radius = branchRadius.Min + ((branchRadius.Max - branchRadius.Min) * Random01(i, salt + 5));
            Branch(solid, f, u, v, height(u, v), 1.2f + (2.5f * Random01(i, salt + 6)), radius, (int)salt * 100 + i);
        }
    }

    /// <summary>Rock showing <paramref name="size"/> above <paramref name="ground"/>, a little buried. Big ones are anchors.</summary>
    private void Rock(CourseMesh solid, Vector3 ground, float size, int index)
    {
        var flat = 0.75f + (0.35f * Random01(index, 0xF1u));
        var radii = new Vector3(size * 1.25f, size * 1.35f, size * 1.25f * flat);
        solid.AddRock(ground + new Vector3(0f, size - radii.Y, 0f), radii, MathF.Tau * Random01(index, 0xF2u),
            Seed + (ulong)index, Stone * (0.85f + (0.3f * Random01(index, 0xF3u))));
        if (size >= AnchorRockSize)
        {
            _anchors.Add(new AnchorPoint(AnchorKind.Rock, ground + new Vector3(0f, size * 0.5f, 0f), size * 1.2f));
        }
    }

    /// <summary>Branch lying on the ground (raised by <paramref name="lift"/>) at (u, v), random heading.</summary>
    private static void Branch(CourseMesh solid, in CourseFrame f, float u, float v, float lift, float length, float radius, int index)
    {
        var b = f.Offset(u, v).Turned(MathF.Tau * Random01(index, 0xF4u));
        var tilt = (Random01(index, 0xF5u) - 0.5f) * radius * 2f;
        solid.AddCylinder(b.Point(-length * 0.5f, 0f, lift + radius - tilt), b.Point(length * 0.5f, 0f, lift + radius + tilt), radius, 6, Twig, Wood);
    }
}
