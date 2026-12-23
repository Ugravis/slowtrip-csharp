using System.Numerics;

namespace Slowtrip.Render;

/// <summary>
/// Free-look perspective camera. Right-handed, Y up, reversed-Z with an infinite far plane
/// (depth 1 at the near plane, 0 at infinity) for precision over large open maps.
/// </summary>
public struct Camera
{
    public Vector3 Position { get; set; }

    /// <summary>Radians around +Y. 0 looks towards -Z.</summary>
    public float Yaw { get; set; }

    /// <summary>Radians. Positive looks up.</summary>
    public float Pitch { get; set; }

    /// <summary>Radians about the view direction; positive tilts the view clockwise (the horizon turns anticlockwise). 0 keeps +Y up.</summary>
    public float Roll { get; set; }

    public float FovY { get; set; }

    public float Near { get; set; }

    public static Camera Create(Vector3 position, float yaw, float pitch) => new()
    {
        Position = position,
        Yaw = yaw,
        Pitch = pitch,
        FovY = MathF.PI / 3f,
        Near = 0.1f,
    };

    public readonly Vector3 Forward
    {
        get
        {
            var cp = MathF.Cos(Pitch);
            return new Vector3(-MathF.Sin(Yaw) * cp, MathF.Sin(Pitch), -MathF.Cos(Yaw) * cp);
        }
    }

    /// <summary>Forward projected on the horizontal plane, normalized.</summary>
    public readonly Vector3 FlatForward => new(-MathF.Sin(Yaw), 0f, -MathF.Cos(Yaw));

    public readonly Vector3 Right => new(MathF.Cos(Yaw), 0f, -MathF.Sin(Yaw));

    /// <summary>Up of the view: +Y tilted by <see cref="Roll"/> about <see cref="Forward"/>.</summary>
    public readonly Vector3 Up
    {
        get
        {
            if (Roll == 0f)
            {
                return Vector3.UnitY;
            }

            var forward = Forward;
            var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
            var level = Vector3.Cross(right, forward);
            var (sin, cos) = MathF.SinCos(Roll);
            return (level * cos) + (right * sin);
        }
    }

    public readonly Matrix4x4 View => Matrix4x4.CreateLookTo(Position, Forward, Up);

    /// <summary>
    /// Points the camera along <paramref name="forward"/> (unit) with <paramref name="up"/> as the top of
    /// the view, roll included. <paramref name="up"/> needs not be exactly perpendicular.
    /// </summary>
    public void LookAlong(Vector3 forward, Vector3 up)
    {
        Yaw = MathF.Atan2(-forward.X, -forward.Z);
        Pitch = MathF.Asin(Math.Clamp(forward.Y, -1f, 1f));
        var right = Vector3.Cross(forward, Vector3.UnitY);
        if (right.LengthSquared() < 1e-8f)
        {
            Roll = 0f; // Straight up or down: roll is folded into yaw.
            return;
        }

        right = Vector3.Normalize(right);
        var level = Vector3.Cross(right, forward);
        Roll = MathF.Atan2(Vector3.Dot(up, right), Vector3.Dot(up, level));
    }

    /// <summary>
    /// View-projection in System.Numerics row-vector convention. Uploaded as-is, HLSL's
    /// column-major packing reads it transposed, so shaders use mul(ViewProj, v).
    /// </summary>
    public readonly Matrix4x4 ViewProjection(float aspect) => View * ReversedInfinitePerspective(FovY, aspect, Near);

    /// <summary>
    /// Screen position of a world point, in the units of <paramref name="viewport"/> (origin top-left,
    /// Y down). False when the point is behind the camera.
    /// </summary>
    public readonly bool Project(Vector3 point, Vector2 viewport, out Vector2 screen)
    {
        var clip = Vector4.Transform(new Vector4(point, 1f), ViewProjection(viewport.X / viewport.Y));
        if (clip.W <= Near * 0.5f)
        {
            screen = default;
            return false;
        }

        var ndc = new Vector2(clip.X, clip.Y) / clip.W;
        screen = new Vector2((ndc.X + 1f) * 0.5f * viewport.X, (1f - ndc.Y) * 0.5f * viewport.Y);
        return true;
    }

    internal static Matrix4x4 ReversedInfinitePerspective(float fovY, float aspect, float near)
    {
        var f = 1f / MathF.Tan(fovY * 0.5f);
        return new Matrix4x4(
            f / aspect, 0f, 0f, 0f,
            0f, f, 0f, 0f,
            0f, 0f, 0f, -1f,
            0f, 0f, near, 0f);
    }
}
