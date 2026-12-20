using System.Numerics;
using Slowtrip.Render;

namespace Slowtrip.Input;

/// <summary>Saved orbit of a <see cref="MapCameraLogic"/>.</summary>
public readonly record struct MapCameraPose(Vector3 Target, float Distance, float Yaw, float Pitch, float MaxDistance);

/// <summary>
/// Platform-free orbit camera for viewing the whole map, in the manner of three.js OrbitControls:
/// left-drag orbits around a target, shift + left-drag or right-drag pans, the wheel dollies towards the target.
/// Panning follows the screen plane, as OrbitControls: dragging up or down moves the target in height
/// when the view is tilted, up or down freely. Panning is unbounded: the map may leave the screen.
/// The cursor is never captured. Allocation-free.
/// </summary>
public sealed class MapCameraLogic
{
    /// <summary>Full turn per viewport height of drag, as OrbitControls.</summary>
    public const float RotateSpeed = 1f;

    /// <summary>Distance factor per wheel notch.</summary>
    public const float ZoomFactor = 0.9f;

    /// <summary>Closest pitch to straight down: exactly -π/2 makes the view basis degenerate.</summary>
    public const float MinPitch = -1.55f;

    /// <summary>Closest pitch to straight up (camera below the target): rotation is free in between.</summary>
    public const float MaxPitch = 1.55f;

    public const float MinDistance = 1f;

    /// <summary>Margin around the map when framing it.</summary>
    public const float FitMargin = 1.4f;

    private Vector2 _rotateDelta;
    private Vector2 _panDelta;
    private float _zoomNotches;

    /// <summary>Point orbited around, on the map.</summary>
    public Vector3 Target { get; set; }

    /// <summary>Distance from the camera to <see cref="Target"/>.</summary>
    public float Distance { get; set; } = 500f;

    public float Yaw { get; set; }

    public float Pitch { get; set; } = MinPitch;

    public float MaxDistance { get; set; } = 5000f;

    /// <summary>Ground height at (x, z): <see cref="Frame"/> puts the target on the ground. Null for a fixed height.</summary>
    public Func<float, float, float>? GroundHeight { get; set; }

    public bool Rotating { get; private set; }

    public bool Panning { get; private set; }

    /// <summary>Orbit state, to save and restore a view. Setting it cancels any drag.</summary>
    public MapCameraPose Pose
    {
        get => new(Target, Distance, Yaw, Pitch, MaxDistance);
        set
        {
            (Target, Distance, Yaw, Pitch, MaxDistance) = (value.Target, value.Distance, value.Yaw, value.Pitch, value.MaxDistance);
            Cancel();
        }
    }

    /// <summary>True while a drag drives the camera: the UI must ignore the mouse.</summary>
    public bool OwnsMouse => Rotating || Panning;

    /// <summary>
    /// Top-down view of the rectangle <paramref name="min"/>-<paramref name="max"/> (x, z), north up,
    /// whole map in frame. Also sets the zoom-out limit.
    /// </summary>
    /// <param name="height">Altitude of the orbit target, when <see cref="GroundHeight"/> is null.</param>
    public void Frame(Vector2 min, Vector2 max, float height, float fovY, float aspect)
    {
        var half = (max - min) * 0.5f;
        var tan = MathF.Tan(fovY * 0.5f);
        var fit = MathF.Max(half.Y / tan, half.X / (tan * MathF.Max(aspect, 1e-3f))) * FitMargin;
        MaxDistance = MathF.Max(fit * 3f, MinDistance);
        Distance = Math.Clamp(fit, MinDistance, MaxDistance);
        var center = min + half;
        Target = new Vector3(center.X, GroundHeight?.Invoke(center.X, center.Y) ?? height, center.Y);
        Yaw = 0f;
        Pitch = MinPitch;
        Cancel();
    }

    /// <param name="uiWantsMouse">True when the cursor is over the UI: the press is then ignored.</param>
    /// <param name="pan">True to pan instead of orbit (shift held).</param>
    public void OnLeftPress(bool uiWantsMouse, bool pan = false)
    {
        if (uiWantsMouse || OwnsMouse)
        {
            return;
        }

        Rotating = !pan;
        Panning = pan;
    }

    /// <summary>Ends a left drag, whether it orbits or pans.</summary>
    public void OnLeftRelease()
    {
        Rotating = false;
        Panning = false;
    }

    /// <inheritdoc cref="OnLeftPress"/>
    public void OnRightPress(bool uiWantsMouse) => Panning |= !uiWantsMouse && !Rotating;

    public void OnRightRelease() => Panning = false;

    public void OnMouseMotion(Vector2 delta)
    {
        if (Rotating)
        {
            _rotateDelta += delta;
        }
        else if (Panning)
        {
            _panDelta += delta;
        }
    }

    /// <summary>Positive notches zoom in.</summary>
    public void OnWheel(float notches, bool uiWantsMouse)
    {
        if (!uiWantsMouse)
        {
            _zoomNotches += notches;
        }
    }

    /// <summary>Ends any drag and drops pending motion (focus lost, mode switch).</summary>
    public void Cancel()
    {
        Rotating = false;
        Panning = false;
        _rotateDelta = Vector2.Zero;
        _panDelta = Vector2.Zero;
        _zoomNotches = 0f;
    }

    /// <summary>Applies pending input, then places <paramref name="camera"/> on its orbit.</summary>
    /// <param name="viewportHeight">In the same units as mouse motion: scales drags to the view.</param>
    public void Update(ref Camera camera, float viewportHeight)
    {
        var height = MathF.Max(viewportHeight, 1f);

        var turn = 2f * MathF.PI * RotateSpeed / height;
        Yaw -= _rotateDelta.X * turn;
        Pitch = Math.Clamp(Pitch - (_rotateDelta.Y * turn), MinPitch, MaxPitch);

        Distance = Math.Clamp(Distance * MathF.Pow(ZoomFactor, _zoomNotches), MinDistance, MaxDistance);

        // One pixel of drag moves the ground under the cursor by one pixel at the target's distance.
        var metersPerPixel = 2f * Distance * MathF.Tan(camera.FovY * 0.5f) / height;
        var right = new Vector3(MathF.Cos(Yaw), 0f, -MathF.Sin(Yaw));
        var cp = MathF.Cos(Pitch);
        var forward = new Vector3(-MathF.Sin(Yaw) * cp, MathF.Sin(Pitch), -MathF.Cos(Yaw) * cp);
        var up = Vector3.Cross(right, forward); // Screen up: horizontal when looking down, vertical at the horizon.
        Target += ((-right * _panDelta.X) + (up * _panDelta.Y)) * metersPerPixel;

        _rotateDelta = Vector2.Zero;
        _panDelta = Vector2.Zero;
        _zoomNotches = 0f;

        camera.Yaw = Yaw;
        camera.Pitch = Pitch;
        camera.Position = Target - (camera.Forward * Distance);
    }
}
