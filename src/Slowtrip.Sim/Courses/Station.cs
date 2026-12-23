using System.Numerics;

namespace Slowtrip.Sim.Courses;

/// <summary>Test stations of the Lab map, lanes in order from left to right, then the areas behind and beside the spawn.</summary>
public enum StationId
{
    MountainRoad,
    SteppedRamp,
    ContinuousRamp,
    SideSlope,
    CrossAxle,
    StepsAndStairs,
    Ditches,
    LaneChange,
    Washboard,
    RockGarden,
    ForestTrail,
    SpeedHumps,
    Jumps,
    RoughGround,
    HardGround,
    SkidPad,
    Straight,
    Winching,
}

/// <summary>One test station: where a vehicle starts it, and the ground it covers.</summary>
/// <param name="Entry">Start point on the ground, in world space.</param>
/// <param name="Heading">Unit XZ direction a vehicle faces at <paramref name="Entry"/>: along the course.</param>
public sealed record Station(StationId Id, Vector3 Entry, Vector2 Heading, StationArea Area);

/// <summary>
/// Ground covered by a station, for telling where a vehicle is: a rectangle of a frame, a disc, or a
/// band along a path. <see cref="Contains"/> is allocation-free.
/// </summary>
public sealed class StationArea
{
    private readonly CourseFrame _frame;
    private readonly Vector4 _rect; // u0, u1, v0, v1 in _frame.
    private readonly Vector2[]? _path;
    private readonly float _radius; // Disc radius, or band half-width.
    private readonly Vector2 _min;
    private readonly Vector2 _max;

    private StationArea(CourseFrame frame, Vector4 rect, Vector2[]? path, float radius, Vector2 min, Vector2 max)
    {
        _frame = frame;
        _rect = rect;
        _path = path;
        _radius = radius;
        _min = min;
        _max = max;
    }

    public static StationArea Rectangle(in CourseFrame frame, float u0, float u1, float v0, float v1)
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var (u, v) in (ReadOnlySpan<(float, float)>)[(u0, v0), (u1, v0), (u0, v1), (u1, v1)])
        {
            var p = frame.PointXZ(u, v);
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }

        return new StationArea(frame, new Vector4(MathF.Min(u0, u1), MathF.Max(u0, u1), MathF.Min(v0, v1), MathF.Max(v0, v1)), null, 0f, min, max);
    }

    public static StationArea Disc(Vector2 center, float radius) =>
        new(new CourseFrame(center, Vector2.UnitY, 0f), default, null, radius, center - new Vector2(radius), center + new Vector2(radius));

    /// <summary>Points within <paramref name="halfWidth"/> of the polyline <paramref name="path"/>.</summary>
    public static StationArea Band(ReadOnlySpan<Vector2> path, float halfWidth)
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var p in path)
        {
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }

        var pad = new Vector2(halfWidth);
        return new StationArea(default, default, path.ToArray(), halfWidth, min - pad, max + pad);
    }

    public bool Contains(Vector2 xz)
    {
        if (xz.X < _min.X || xz.Y < _min.Y || xz.X > _max.X || xz.Y > _max.Y)
        {
            return false;
        }

        if (_path != null)
        {
            var r2 = _radius * _radius;
            for (var i = 0; i + 1 < _path.Length; i++)
            {
                if (SegmentDistanceSquared(xz, _path[i], _path[i + 1]) <= r2)
                {
                    return true;
                }
            }

            return false;
        }

        if (_radius > 0f)
        {
            return Vector2.DistanceSquared(xz, _frame.Origin) <= _radius * _radius;
        }

        var local = _frame.ToLocal(xz);
        return local.X >= _rect.X && local.X <= _rect.Y && local.Y >= _rect.Z && local.Y <= _rect.W;
    }

    private static float SegmentDistanceSquared(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var t = Math.Clamp(Vector2.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-12f), 0f, 1f);
        return Vector2.DistanceSquared(p, a + (ab * t));
    }
}
