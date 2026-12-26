using System.Numerics;

namespace Slowtrip.Render.Holograms;

/// <summary>
/// The eye on a hologram: turns round it, comes closer, fits it in a region of the window. A flat view (plan) is a
/// perspective from very far, so that going from one to the other is a movement. Units of the window are the caller's.
/// </summary>
public sealed class HologramView
{
    private const float PerspectiveFov = 0.55f;
    private const float Quickness = 7f; // How fast it follows what is asked of it, per second.
    private const float FlatFov = 0.02f;
    private const float MaxPitch = (MathF.PI * 0.5f) - 0.0005f;
    private const float MinPitch = -MaxPitch;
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
            Settle();
        }
    }

    /// <summary>Is at once where it was going.</summary>
    public void Settle() => (Yaw, Pitch, Flatness, _zoom) = (_targetYaw, _targetPitch, _targetFlatness, _targetZoom);

    /// <summary>Turns by hand; a plan gets its perspective back.</summary>
    public void Drag(float yaw, float pitch)
    {
        _targetYaw += yaw;
        _targetPitch = Math.Clamp(_targetPitch + pitch, MinPitch, MaxPitch);
        _targetFlatness = 0f;
    }

    /// <summary>Closer by <paramref name="steps"/> notches of the wheel.</summary>
    public void Zoom(float steps) => _targetZoom = Math.Clamp(_targetZoom * MathF.Pow(1.12f, steps), 0.6f, 5f);

    /// <summary>One frame on.</summary>
    /// <param name="held">The user is turning it: it does not turn on its own.</param>
    public void Update(float dt, bool held)
    {
        if (Turning && !held && _targetFlatness == 0f)
        {
            _targetYaw += TurnRate * dt;
        }

        var ease = 1f - MathF.Exp(-Quickness * dt);
        Yaw += (_targetYaw - Yaw) * ease;
        Pitch += (_targetPitch - Pitch) * ease;
        Flatness += (_targetFlatness - Flatness) * ease;
        _zoom += (_targetZoom - _zoom) * ease;
    }

    /// <summary>Seen the same way as another one.</summary>
    public void Follow(HologramView other) => (Yaw, Pitch, Flatness, _zoom) = (other.Yaw, other.Pitch, other.Flatness, other._zoom);

    /// <summary>The very same frame as another one, set by <see cref="Place"/> or <see cref="Shoot"/>.</summary>
    public void Share(HologramView other)
    {
        Follow(other);
        Eye = other.Eye;
        (_center, _window) = (other._center, other._window);
        (_viewProjection, _inverse) = (other._viewProjection, other._inverse);
    }

    /// <summary>Width and height a hologram takes in the window, m: enough for any yaw in perspective, tight round the side shown in a plan.</summary>
    /// <param name="size">Width, height and length of what is shown.</param>
    /// <param name="margin">Kept free around it, m, both sides together.</param>
    /// <param name="floor">Diameter of the floor to keep whole, m; 0 when it may run past the rest.</param>
    public Vector2 Extent(Vector3 size, float margin, float floor)
    {
        var (sinYaw, cosYaw) = (MathF.Abs(MathF.Sin(Yaw)), MathF.Abs(MathF.Cos(Yaw)));
        const float NearEdge = 1.25f; // The near side of the floor looks larger, in perspective.
        const float PlanShare = 0.8f; // A plan of the front is no closer than if it were this share of the length wide.
        var across = float.Lerp(MathF.Sqrt((size.Z * size.Z) + (size.X * size.X)), MathF.Max((size.Z * sinYaw) + (size.X * cosYaw), size.Z * PlanShare), Flatness) + margin;
        var depth = float.Lerp(across - margin, (size.Z * cosYaw) + (size.X * sinYaw), Flatness) + margin;
        across = MathF.Max(across, floor);
        depth = MathF.Max(depth, floor * float.Lerp(NearEdge, 1f, Flatness));
        var up = ((size.Y + (margin * Flatness)) * MathF.Cos(Pitch)) + (depth * MathF.Abs(MathF.Sin(Pitch)));
        return new Vector2(across, up);
    }

    /// <summary>Sets the eye for the frame.</summary>
    /// <param name="middle">Point looked at.</param>
    /// <param name="scale">Before the zoom: see <see cref="Extent"/>.</param>
    /// <param name="center">Where the middle shows in the window.</param>
    public void Place(Vector3 middle, float scale, Vector2 center, Vector2 window)
    {
        scale *= _zoom;

        // Same size whatever the angle of view: the eye steps back as it narrows.
        var fov = PerspectiveFov * MathF.Pow(FlatFov / PerspectiveFov, Flatness);
        var distance = window.Y * 0.5f / (MathF.Tan(fov * 0.5f) * MathF.Max(scale, 1f));
        var camera = Camera.Create(default, Yaw, Pitch);
        camera.FovY = fov;
        camera.Near = distance * 0.02f;
        camera.Position = Eye = middle - (camera.Forward * distance);

        SetProjection(camera.ViewProjection(window.X / window.Y), center, window);
    }

    private void SetProjection(in Matrix4x4 viewProjection, Vector2 center, Vector2 window)
    {
        _center = center;
        _window = window;
        var shift = ((center / window) - new Vector2(0.5f)) * new Vector2(2f, -2f); // From the middle of the window to the region's.
        _viewProjection = viewProjection * Matrix4x4.CreateTranslation(shift.X, shift.Y, 0f);
        Matrix4x4.Invert(_viewProjection, out _inverse);
    }

    /// <summary>Sets the eye for the frame, wherever it is wanted: a camera of its own. The view asked for by <see cref="Look"/> does not change.</summary>
    /// <param name="roll">rad, clockwise.</param>
    /// <param name="fov">Vertical, of the whole window, rad.</param>
    /// <param name="center">Where <paramref name="target"/> shows in the window.</param>
    public void Shoot(Vector3 eye, Vector3 target, float roll, float fov, Vector2 center, Vector2 window)
    {
        var ahead = Vector3.Normalize(target - eye);
        var up = Vector3.Transform(MathF.Abs(ahead.Y) < 0.999f ? Vector3.UnitY : -Vector3.UnitZ, Quaternion.CreateFromAxisAngle(ahead, roll));
        Shoot(eye, target, up, fov, center, window);
    }

    /// <summary>The same with <paramref name="up"/> anywhere but along the way it looks.</summary>
    public void Shoot(Vector3 eye, Vector3 target, Vector3 up, float fov, Vector2 center, Vector2 window)
    {
        const float Closest = 0.05f; // m: it goes through the parts.
        Eye = eye;
        SetProjection(Matrix4x4.CreateLookTo(eye, target - eye, up) * Camera.ReversedInfinitePerspective(fov, window.X / window.Y, Closest), center, window);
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
