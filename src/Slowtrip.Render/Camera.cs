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

    public readonly Matrix4x4 View => Matrix4x4.CreateLookTo(Position, Forward, Vector3.UnitY);

    /// <summary>
    /// View-projection in System.Numerics row-vector convention. Uploaded as-is, HLSL's
    /// column-major packing reads it transposed, so shaders use mul(ViewProj, v).
    /// </summary>
    public readonly Matrix4x4 ViewProjection(float aspect) => View * ReversedInfinitePerspective(FovY, aspect, Near);

    private static Matrix4x4 ReversedInfinitePerspective(float fovY, float aspect, float near)
    {
        var f = 1f / MathF.Tan(fovY * 0.5f);
        return new Matrix4x4(
            f / aspect, 0f, 0f, 0f,
            0f, f, 0f, 0f,
            0f, 0f, 0f, -1f,
            0f, 0f, near, 0f);
    }
}
