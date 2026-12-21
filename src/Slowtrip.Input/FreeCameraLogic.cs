using System.Numerics;
using Slowtrip.Render;

namespace Slowtrip.Input;

/// <summary>
/// Cursor changes requested by <see cref="FreeCameraLogic"/>. A platform adapter applies them in
/// declaration order: <see cref="EndDrag"/>, <see cref="Release"/>, <see cref="Capture"/>, <see cref="BeginDrag"/>.
/// </summary>
[Flags]
public enum CursorActions
{
    None = 0,

    /// <summary>Leave relative mode and put the cursor back where the drag started (<see cref="FreeCameraLogic.PressPosition"/>).</summary>
    EndDrag = 1 << 0,

    /// <summary>Free the cursor: visible, not locked.</summary>
    Release = 1 << 1,

    /// <summary>Hide and lock the cursor: motion drives the view.</summary>
    Capture = 1 << 2,

    /// <summary>Relative mode with a visible cursor pinned where the press happened.</summary>
    BeginDrag = 1 << 3,
}

/// <summary>Movement keys for one frame. Axes in [-1, 1]; the adapter maps keys to them.</summary>
public readonly record struct CameraMoveInput(float Forward, float Right, float Up, bool Boost);

/// <summary>
/// Platform-free fly camera state machine with two mouse modes.
/// Captured (default): mouse motion looks around. Escape frees the cursor.
/// Free: left-drag looks around while the cursor stays still; a plain left click (no drag)
/// outside the UI captures again. Movement is horizontal (forward/right) plus vertical (up),
/// independent of pitch. Allocation-free.
/// </summary>
public sealed class FreeCameraLogic
{
    public const float LookSensitivity = 0.0025f;
    public const float PitchLimit = 1.55f;
    public const float MinSpeed = 1f;
    public const float MaxSpeed = 500f;
    /// <summary>Shift multiplier: 80 m/s at the default speed, as before the default was lowered.</summary>
    public const float BoostFactor = 80f / DefaultSpeed;

    /// <summary>Base flying speed, in m/s, before the wheel changes it.</summary>
    public const float DefaultSpeed = 12f;
    public const float WheelSpeedFactor = 1.2f;

    /// <summary>Mouse travel, in pixels, beyond which a free-mode press is a drag, not a click.</summary>
    public const float ClickTolerance = 4f;

    private Vector2 _lookDelta;
    private Vector2 _pressTravel;
    private bool _movedPastClick;

    /// <summary>Starts captured. The adapter must apply <see cref="CursorActions.Capture"/> once at startup.</summary>
    public FreeCameraLogic() => Captured = true;

    public float Speed { get; set; } = DefaultSpeed;

    /// <summary>True while the cursor is locked and drives the view.</summary>
    public bool Captured { get; private set; }

    /// <summary>True during a free-mode left press (click or drag).</summary>
    public bool Pressing { get; private set; }

    /// <summary>True while mouse motion drives the camera: the UI must ignore it.</summary>
    public bool OwnsMouse => Captured || Pressing;

    /// <summary>Window position of the current or last free-mode press.</summary>
    public Vector2 PressPosition { get; private set; }

    /// <summary>Look motion accumulated since the last <see cref="Update"/>, in pixels.</summary>
    public Vector2 PendingLook => _lookDelta;

    /// <summary>Returns the look motion accumulated since the last call, and clears it.</summary>
    public Vector2 TakeLook()
    {
        var look = _lookDelta;
        _lookDelta = Vector2.Zero;
        return look;
    }

    /// <summary>Locks the cursor so mouse motion drives the view (e.g. at startup).</summary>
    public CursorActions Capture()
    {
        if (Captured)
        {
            return CursorActions.None;
        }

        Pressing = false;
        SetCaptured(true);
        return CursorActions.Capture;
    }

    public CursorActions OnEscape()
    {
        if (!Captured)
        {
            return CursorActions.None;
        }

        SetCaptured(false);
        return CursorActions.Release;
    }

    /// <param name="uiWantsMouse">True when the cursor is over the UI: the press is then ignored.</param>
    public CursorActions OnLeftPress(Vector2 position, bool uiWantsMouse)
    {
        if (Captured || uiWantsMouse || Pressing)
        {
            return CursorActions.None;
        }

        PressPosition = position;
        Pressing = true;
        _movedPastClick = false;
        _pressTravel = Vector2.Zero;
        return CursorActions.BeginDrag;
    }

    public CursorActions OnLeftRelease()
    {
        if (!Pressing)
        {
            return CursorActions.None;
        }

        Pressing = false;
        if (_movedPastClick)
        {
            return CursorActions.EndDrag;
        }

        SetCaptured(true);
        return CursorActions.EndDrag | CursorActions.Capture;
    }

    public void OnMouseMotion(Vector2 delta)
    {
        if (!OwnsMouse)
        {
            return;
        }

        // Looks from the first pixel. A press that stays within the click tolerance still
        // counts as a click on release; its tiny rotation is negligible.
        _lookDelta += delta;
        if (Pressing && !_movedPastClick)
        {
            _pressTravel += delta;
            _movedPastClick = _pressTravel.LengthSquared() > ClickTolerance * ClickTolerance;
        }
    }

    /// <summary>Scales the base speed by <see cref="WheelSpeedFactor"/> per wheel notch.</summary>
    public void OnWheel(float notches, bool uiWantsMouse)
    {
        if (!uiWantsMouse)
        {
            Speed = Math.Clamp(Speed * MathF.Pow(WheelSpeedFactor, notches), MinSpeed, MaxSpeed);
        }
    }

    public CursorActions OnFocusLost()
    {
        var actions = CursorActions.Release;
        if (Pressing)
        {
            Pressing = false;
            actions |= CursorActions.EndDrag;
        }

        SetCaptured(false);
        return actions;
    }

    /// <summary>Applies accumulated look motion and movement to <paramref name="camera"/>.</summary>
    public void Update(ref Camera camera, in CameraMoveInput move, float dt)
    {
        ApplyLook(ref camera, TakeLook());

        // Horizontal and vertical are independent: WASD and view pitch never change altitude.
        var horizontal = (camera.FlatForward * move.Forward) + (camera.Right * move.Right);
        if (horizontal.LengthSquared() > 1f)
        {
            horizontal = Vector3.Normalize(horizontal);
        }

        var boost = move.Boost ? BoostFactor : 1f;
        camera.Position += (horizontal + (Vector3.UnitY * Math.Clamp(move.Up, -1f, 1f))) * (Speed * boost * dt);
    }

    /// <summary>Turns <paramref name="camera"/> by mouse motion in pixels: yaw free, pitch within <see cref="PitchLimit"/>, no roll.</summary>
    public static void ApplyLook(ref Camera camera, Vector2 look)
    {
        camera.Yaw -= look.X * LookSensitivity;
        camera.Pitch = Math.Clamp(camera.Pitch - (look.Y * LookSensitivity), -PitchLimit, PitchLimit);
        camera.Roll = 0f;
    }

    private void SetCaptured(bool captured)
    {
        Captured = captured;
        _lookDelta = Vector2.Zero;
    }
}
