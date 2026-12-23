using System.Numerics;

namespace Slowtrip.Render.Holograms;

/// <summary>
/// The eye on a hologram: turns round it, comes closer, fits it in a region of the window. A flat view (plan) is a
/// perspective from very far, so that going from one to the other is a movement. Units of the window are the caller's.
/// </summary>
public sealed class HologramView
{
    private const float PerspectiveFov = 0.55f;
    private const float FlatFov = 0.02f;
    private const float MaxPitch = (MathF.PI * 0.5f) - 0.0005f;
    private const float MinPitch = -MaxPitch;
    private const float SmoothRate = 7f; // Per second.
    private const float TurnRate = 0.28f; // rad/s, on its own.

    private float _targetYaw;
    private float _targetPitch;
    private float _targetZoom = 1f;
    private float _targetFlatness;
    private float _zoom = 1f;
    private Vector2 _center;
    private Vector2 _window = Vector2.One;
    private Matrix4x4 _viewProjection = Matrix4x4.Identity;
    private Matrix4x4 _inverse = Matrix4x4.Identity;

    public HologramView() => Look(Default.X, Default.Y, flat: false, snap: true);

    /// <summary>Yaw and pitch of the first view: from ahead, on the left, a little above.</summary>
    public static Vector2 Default => new(-2.45f, -0.3f);

    /// <summary>Radians round +Y; 0 looks forward along the vehicle, from behind it.</summary>
    public float Yaw { get; private set; }

    /// <summary>Radians; negative looks down.</summary>
    public float Pitch { get; private set; }

    /// <summary>0 perspective, 1 plan.</summary>
    public float Flatness { get; private set; }

    /// <summary>Turns slowly on its own, but in a plan.</summary>
    public bool Turning { get; set; } = true;

    public Vector3 Eye { get; private set; }

    public ref readonly Matrix4x4 ViewProjection => ref _viewProjection;

    /// <summary>Goes to a direction, the shortest way round.</summary>
    public void Look(float yaw, float pitch, bool flat, bool snap = false)
    {
        _targetYaw = Yaw + MathF.IEEERemainder(yaw - Yaw, MathF.Tau);
        _targetPitch = Math.Clamp(pitch, MinPitch, MaxPitch);
        _targetFlatness = flat ? 1f : 0f;
        _targetZoom = 1f;
        if (snap)
        {
            (Yaw, Pitch, Flatness, _zoom) = (_targetYaw, _targetPitch, _targetFlatness, 1f);
        }
    }

    /// <summary>Turns by hand; a plan gets its perspective back.</summary>
    public void Drag(float yaw, float pitch)
    {
        _targetYaw += yaw;
        _targetPitch = Math.Clamp(_targetPitch + pitch, MinPitch, MaxPitch);
        _targetFlatness = 0f;
    }

    /// <summary>Closer by <paramref name="steps"/> notches of the wheel.</summary>
    public void Zoom(float steps) => _targetZoom = Math.Clamp(_targetZoom * MathF.Pow(1.12f, steps), 0.6f, 5f);

    /// <summary>One frame on, the hologram fitted in the region.</summary>
    /// <param name="middle">Point looked at, on the ground.</param>
    /// <param name="size">Width, height and length of what is shown.</param>
    /// <param name="margin">Kept free around it, m, both sides together.</param>
    /// <param name="held">The user is turning it: it does not turn on its own.</param>
    /// <param name="center">Of the region.</param>
    public void Update(float dt, Vector3 middle, Vector3 size, float margin, bool held, Vector2 center, Vector2 region, Vector2 window)
    {
        if (Turning && !held && _targetFlatness == 0f)
        {
            _targetYaw += TurnRate * dt;
        }

        var ease = 1f - MathF.Exp(-SmoothRate * dt);
        Yaw += (_targetYaw - Yaw) * ease;
        Pitch += (_targetPitch - Pitch) * ease;
        Flatness += (_targetFlatness - Flatness) * ease;
        _zoom += (_targetZoom - _zoom) * ease;

        // Large enough for any yaw in perspective, tight round the side shown in a plan.
        var (sinYaw, cosYaw) = (MathF.Abs(MathF.Sin(Yaw)), MathF.Abs(MathF.Cos(Yaw)));
        var sinPitch = MathF.Abs(MathF.Sin(Pitch));
        var across = float.Lerp(MathF.Sqrt((size.Z * size.Z) + (size.X * size.X)), (size.Z * sinYaw) + (size.X * cosYaw), Flatness) + margin;
        var depth = float.Lerp(across - margin, (size.Z * cosYaw) + (size.X * sinYaw), Flatness) + margin;
        var up = ((size.Y + (margin * Flatness)) * MathF.Cos(Pitch)) + (depth * sinPitch);
        var scale = MathF.Min(region.X / across, region.Y / up) * _zoom; // Window units per metre.

        // Same size whatever the angle of view: the eye steps back as it narrows.
        var fov = PerspectiveFov * MathF.Pow(FlatFov / PerspectiveFov, Flatness);
        var distance = window.Y * 0.5f / (MathF.Tan(fov * 0.5f) * MathF.Max(scale, 1f));
        var target = middle + new Vector3(0f, size.Y * 0.5f, 0f);
        var camera = Camera.Create(default, Yaw, Pitch);
        camera.FovY = fov;
        camera.Near = distance * 0.02f;
        camera.Position = Eye = target - (camera.Forward * distance);

        _center = center;
        _window = window;
        var shift = ((center / window) - new Vector2(0.5f)) * new Vector2(2f, -2f); // From the middle of the window to the region's.
        _viewProjection = camera.ViewProjection(window.X / window.Y) * Matrix4x4.CreateTranslation(shift.X, shift.Y, 0f);
        Matrix4x4.Invert(_viewProjection, out _inverse);
    }

    /// <summary>Where a point shows in the window; false behind the eye.</summary>
    public bool Project(Vector3 point, out Vector2 at)
    {
        var clip = Vector4.Transform(new Vector4(point, 1f), _viewProjection);
        at = clip.W > 0f ? (new Vector2(clip.X, -clip.Y) / clip.W * 0.5f + new Vector2(0.5f)) * _window : _center;
        return clip.W > 0f;
    }

    /// <summary>Direction from <see cref="Eye"/> through a point of the window, unit.</summary>
    public Vector3 Ray(Vector2 at)
    {
        var ndc = ((at / _window) - new Vector2(0.5f)) * new Vector2(2f, -2f);
        var point = Vector4.Transform(new Vector4(ndc, 1f, 1f), _inverse); // On the near plane (reversed-Z).
        return Vector3.Normalize((new Vector3(point.X, point.Y, point.Z) / point.W) - Eye);
    }
}
