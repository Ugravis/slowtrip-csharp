using System.Numerics;

namespace Slowtrip.Sim.Courses;

/// <summary>Painted tracks: mountain road, skid pad, straight.</summary>
public sealed partial class LabCourse
{
    private const float RoadWidth = 7f;
    private const float RoadDash = 3f;
    private const float RoadRadiusLead = 10f; // The radius is painted this far before each curve.

    /// <summary>The mountain road's centre line, from its start line.</summary>
    public RoadPath Road { get; private set; } = new(Vector2.Zero, Vector2.UnitY);

    /// <summary>
    /// Flat two-lane road, painted lines only (edges, dashed centre): tightening sweepers and S-bends,
    /// a long straight, four alternating hairpins (the last two tighter), a last wide curve. The radius
    /// is painted before every curve.
    /// </summary>
    private void LayMountainRoad(in CourseFrame f)
    {
        // Folded into a small footprint, and back to its start line: sweepers and S-bends up, a turn
        // back, the long straight down, the hairpins stacked down beside it, then a last wide curve
        // that ends on the start line, beside the entry (the road can be driven from either end).
        var road = new RoadPath(f.Origin, f.Forward)
            .Straight(40f)
            .Arc(80f, 30f).Arc(80f, -30f).Straight(10f)
            .Arc(60f, 40f).Arc(60f, -40f).Straight(10f)
            .Arc(45f, 50f).Arc(45f, -50f).Straight(10f)
            .Arc(35f, 180f).Straight(85f)
            .Arc(25f, 90f).Straight(15f)
            .Arc(20f, -180f).Straight(30f)
            .Arc(18f, 180f).Straight(30f)
            .Arc(14f, -180f).Straight(25f)
            .Arc(12f, 180f).Straight(50f)
            .Arc(55f, -90f);
        road.Straight(MathF.Max(f.ToLocal(road.End).Y, 0f)); // Down to the start line.
        Road = road;

        var points = road.Points;
        var half = RoadWidth * 0.5f;
        var edge = half - 0.2f;
        var travelled = 0f;
        for (var i = 0; i + 1 < points.Count; i++)
        {
            var a = points[i];
            var b = points[i + 1];
            var la = road.LeftAt(i);
            var lb = road.LeftAt(i + 1);
            EdgeLine(a, b, la, lb, edge);
            EdgeLine(a, b, la, lb, -edge);
            var step = Vector2.Distance(a, b);
            if ((int)(travelled / RoadDash) % 2 == 0)
            {
                Line(a, b, White, 0.12f);
            }

            travelled += step;
        }

        Line(f.PointXZ(edge - (LineWidth * 0.5f), 0f), f.PointXZ(-edge + (LineWidth * 0.5f), 0f), Yellow, 0.4f); // Start line, between the edge lines.
        var endLeft = road.LeftAt(points.Count - 1);
        Line(road.End + (endLeft * (edge - (LineWidth * 0.5f))), road.End - (endLeft * (edge - (LineWidth * 0.5f))), White, 0.4f);
        Name(StationId.MountainRoad, f, 0f, -3f, LaneSpacing - 2f);
        foreach (var segment in road.Segments)
        {
            if (segment.Radius <= 0f)
            {
                continue;
            }

            var at = Math.Max(segment.FirstPoint - (int)(RoadRadiusLead / RoadPath.Step), 0);
            var h = road.Headings[at];
            var labelFrame = new CourseFrame(points[at], h, _ground);
            _labels.Add(new CourseLabel(labelFrame.Point(0f, 0f, LineLift), -labelFrame.Direction(1f, 0f, 0f), labelFrame.Direction(0f, 1f, 0f),
                1.6f, RoadWidth - 1f, White, null, System.Text.Encoding.UTF8.GetBytes($"R{segment.Radius:0}")));
        }

        // Band as wide as a lane's area, run-ups included at both ends.
        var path = new Vector2[points.Count + 2];
        path[0] = f.PointXZ(0f, -EntryRunUp - AreaMargin);
        for (var i = 0; i < points.Count; i++)
        {
            path[i + 1] = points[i];
        }

        path[^1] = road.End + (road.Headings[^1] * (EntryRunUp + AreaMargin));
        AddStation(StationId.MountainRoad, f.Point(0f, -EntryRunUp, 0f), f.Forward, StationArea.Band(path, LaneSpacing * 0.5f));
    }

    private void EdgeLine(Vector2 a, Vector2 b, Vector2 la, Vector2 lb, float offset)
    {
        var w = LineWidth * 0.5f;
        Paint.AddGroundQuad(a + (la * (offset - w)), b + (lb * (offset - w)), b + (lb * (offset + w)), a + (la * (offset + w)), _ground + LineLift, White);
    }

    /// <summary>Painted circles every 10 m (10 to 50 m) and radial lines every 30°.</summary>
    private void LaySkidPad(Vector2 center)
    {
        const float Outer = 56f;
        for (var r = 10; r <= 50; r += 10)
        {
            Circle(center, r, 0.2f, White);
        }

        for (var k = 0; k < 12; k++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * k / 12f);
            var d = new Vector2(cos, sin);
            Line(center + (d * 2f), center + (d * (Outer - 1f)), White, 0.12f);
        }

        // Read from the spawn side, looking -Z.
        var reader = new CourseFrame(center, -Vector2.UnitY, _ground);
        for (var r = 10; r <= 50; r += 10)
        {
            Value(reader, -r + 2.5f, $"R{r}", u: 1.5f, height: 1.2f);
        }

        Name(StationId.SkidPad, reader, 0f, -Outer - 4f, 20f);

        // Start on the 30 m circle, spawn side, driving counter-clockwise seen from above.
        AddStation(StationId.SkidPad, new Vector3(center.X, _ground, center.Y + 30f), Vector2.UnitX, StationArea.Disc(center, Outer + AreaMargin));
    }

    /// <summary>Long painted straight across the map, driven towards +X: a mark every 10 m, the distance every 50 m.</summary>
    private void LayStraight(in CourseFrame f)
    {
        const float Width = 12f;
        var half = Width * 0.5f;
        Line(f.PointXZ(half, -20f), f.PointXZ(half, StraightLength + 20f), White);
        Line(f.PointXZ(-half, -20f), f.PointXZ(-half, StraightLength + 20f), White);
        for (var d = 0; d <= (int)StraightLength; d += 10)
        {
            var major = d % 50 == 0;
            var reach = major ? half : 1.5f;
            var color = d == 0 ? Yellow : White; // Start line.
            Line(f.PointXZ(half, d), f.PointXZ(half - reach, d), color, major ? 0.3f : 0.15f);
            Line(f.PointXZ(-half, d), f.PointXZ(-half + reach, d), color, major ? 0.3f : 0.15f);
            if (major)
            {
                Value(f, d + 2f, $"{d} m", u: -half - 3f, height: 1.4f);
            }
        }

        Name(StationId.Straight, f, 0f, -6f, Width + 2f);
        AddStation(StationId.Straight, f.Point(0f, -EntryRunUp - 4f, 0f), f.Forward, StationArea.Rectangle(f, -half - AreaMargin, half + AreaMargin, -30f, StraightLength + 30f));
    }
}
