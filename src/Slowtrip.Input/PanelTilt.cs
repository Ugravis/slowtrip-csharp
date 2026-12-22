using System.Numerics;

namespace Slowtrip.Input;

/// <summary>
/// Leans a flat panel towards the cursor, seen in perspective: maps points of the flat panel to the
/// screen (<see cref="Project"/>) and back (<see cref="Unproject"/>), so hit testing matches what is
/// shown. Eased, frame-rate independent. Points are relative to the panel's centre. Allocation-free.
/// </summary>
public struct PanelTilt
{
    /// <summary>Lean with the cursor at the panel's edge, radians.</summary>
    public const float MaxAngle = 6f * MathF.PI / 180f;

    private const float EaseSeconds = 0.05f; // Time constant.

    private Vector2 _lean; // -1..1 per axis.
    private float _distance;
    private float _sinX, _cosX, _sinY, _cosY; // Turns about the horizontal, then the vertical axis.

    public static PanelTilt Flat(float distance)
    {
        var tilt = default(PanelTilt);
        tilt._distance = distance;
        tilt.SetAngles();
        return tilt;
    }

    /// <param name="cursor">Relative to the panel's centre.</param>
    /// <param name="halfSize">Half the panel's size; the lean stops growing beyond it.</param>
    /// <param name="distance">Eye to panel, in the points' unit: the smaller, the stronger the perspective.</param>
    public void Update(Vector2 cursor, Vector2 halfSize, float distance, float dt)
    {
        var target = Vector2.Clamp(cursor / Vector2.Max(halfSize, Vector2.One), -Vector2.One, Vector2.One);
        _lean += (target - _lean) * (1f - MathF.Exp(-dt / EaseSeconds));
        _distance = distance;
        SetAngles();
    }

    /// <summary>Flat panel to screen.</summary>
    public readonly Vector2 Project(Vector2 p)
    {
        var depth = -p.X * _sinY;
        var z = (p.Y * _sinX) + (depth * _cosX);
        return new Vector2(p.X * _cosY, (p.Y * _cosX) - (depth * _sinX)) * (_distance / (_distance - z));
    }

    /// <summary>Screen to flat panel: the inverse of <see cref="Project"/>.</summary>
    public readonly Vector2 Unproject(Vector2 s)
    {
        // Project() solved for p: two linear equations.
        var a = (_distance * _cosY) - (s.X * _sinY * _cosX);
        var b = s.X * _sinX;
        var c = (_distance * _sinY * _sinX) - (s.Y * _sinY * _cosX);
        var d = (_distance * _cosX) + (s.Y * _sinX);
        var determinant = (a * d) - (b * c);
        return new Vector2((s.X * d) - (b * s.Y), (a * s.Y) - (c * s.X)) * (_distance / determinant);
    }

    private void SetAngles()
    {
        (_sinX, _cosX) = MathF.SinCos(-_lean.Y * MaxAngle);
        (_sinY, _cosY) = MathF.SinCos(_lean.X * MaxAngle);
    }
}
