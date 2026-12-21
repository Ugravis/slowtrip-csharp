using System.Numerics;

namespace Slowtrip.Sim.Courses;

/// <summary>
/// Local ground frame of a course element: <c>u</c> to the left of <see cref="Forward"/>, <c>v</c>
/// along it, <c>h</c> up from <see cref="Ground"/>. Seen from above with Y up, left is
/// <see cref="Forward"/> turned a quarter clockwise: facing +Z, left is +X.
/// </summary>
public readonly record struct CourseFrame(Vector2 Origin, Vector2 Forward, float Ground)
{
    public Vector2 Left => new(Forward.Y, -Forward.X);

    public Vector2 PointXZ(float u, float v) => Origin + (Left * u) + (Forward * v);

    public Vector3 Point(float u, float v, float h)
    {
        var xz = PointXZ(u, v);
        return new Vector3(xz.X, Ground + h, xz.Y);
    }

    /// <summary>World direction (not normalized) of a local offset.</summary>
    public Vector3 Direction(float u, float v, float h)
    {
        var xz = (Left * u) + (Forward * v);
        return new Vector3(xz.X, h, xz.Y);
    }

    /// <summary>Same axes, origin moved to local (<paramref name="u"/>, <paramref name="v"/>).</summary>
    public CourseFrame Offset(float u, float v) => this with { Origin = PointXZ(u, v) };

    /// <summary>Same origin, axes turned by <paramref name="radians"/> towards the left.</summary>
    public CourseFrame Turned(float radians)
    {
        var (sin, cos) = MathF.SinCos(radians);
        return this with { Forward = (Forward * cos) + (Left * sin) };
    }

    /// <summary>Local (u, v) of a world XZ point.</summary>
    public Vector2 ToLocal(Vector2 xz)
    {
        var d = xz - Origin;
        return new Vector2(Vector2.Dot(d, Left), Vector2.Dot(d, Forward));
    }
}
