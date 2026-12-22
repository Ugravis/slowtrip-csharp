using System.Numerics;

namespace Slowtrip.Sim.Courses;

/// <summary>One piece of a <see cref="RoadPath"/>: straight when <see cref="Radius"/> is 0.</summary>
/// <param name="Angle">Signed turn, in radians: positive to the left.</param>
/// <param name="FirstPoint">Index, in <see cref="RoadPath.Points"/>, of the point the segment starts at.</param>
public readonly record struct RoadSegment(float Length, float Radius, float Angle, int FirstPoint);

/// <summary>
/// Flat centre line made of straights and circular arcs, sampled about every <see cref="Step"/>
/// meters. Headings are unit XZ directions; a left turn turns the heading towards
/// <see cref="CourseFrame.Left"/>. Build-time only.
/// </summary>
public sealed class RoadPath
{
    public const float Step = 1f;

    private readonly List<Vector2> _points = [];
    private readonly List<Vector2> _headings = [];
    private readonly List<RoadSegment> _segments = [];

    public RoadPath(Vector2 start, Vector2 heading)
    {
        _points.Add(start);
        _headings.Add(Vector2.Normalize(heading));
    }

    public IReadOnlyList<Vector2> Points => _points;

    public IReadOnlyList<Vector2> Headings => _headings;

    public IReadOnlyList<RoadSegment> Segments => _segments;

    public float Length { get; private set; }

    public Vector2 End => _points[^1];

    public RoadPath Straight(float length)
    {
        var first = _points.Count - 1;
        var steps = Math.Max(1, (int)MathF.Ceiling(length / Step));
        var heading = _headings[^1];
        var start = _points[^1];
        for (var i = 1; i <= steps; i++)
        {
            _points.Add(start + (heading * (length * i / steps)));
            _headings.Add(heading);
        }

        _segments.Add(new RoadSegment(length, 0f, 0f, first));
        Length += length;
        return this;
    }

    /// <summary>Circular arc of <paramref name="radius"/> through <paramref name="degrees"/>; positive turns left.</summary>
    public RoadPath Arc(float radius, float degrees)
    {
        var first = _points.Count - 1;
        var angle = degrees * MathF.PI / 180f;
        var length = radius * MathF.Abs(angle);
        var steps = Math.Max(2, (int)MathF.Ceiling(length / Step));
        var start = _points[^1];
        var heading = _headings[^1];
        var left = new Vector2(heading.Y, -heading.X);
        var center = start + (left * (radius * MathF.Sign(angle)));
        for (var i = 1; i <= steps; i++)
        {
            var a = angle * i / steps;
            var (sin, cos) = MathF.SinCos(a);
            var h = (heading * cos) + (left * sin);
            var radial = (start - center).Length() * -MathF.Sign(angle) * new Vector2(h.Y, -h.X); // Centre to point: away from the turn.
            _points.Add(center + radial);
            _headings.Add(h);
        }

        _segments.Add(new RoadSegment(length, radius, angle, first));
        Length += length;
        return this;
    }

    /// <summary>Left unit vector at point <paramref name="index"/>.</summary>
    public Vector2 LeftAt(int index)
    {
        var h = _headings[index];
        return new Vector2(h.Y, -h.X);
    }
}
