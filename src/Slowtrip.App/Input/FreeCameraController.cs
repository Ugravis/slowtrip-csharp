using System.Numerics;
using SDL;
using Slowtrip.App.Platform;
using Slowtrip.Render;
using static SDL.SDL3;

namespace Slowtrip.App.Input;

/// <summary>
/// Fly camera with two mouse modes.
/// Captured (default): cursor hidden and locked, mouse motion looks around. Esc frees the cursor.
/// Free: left-drag looks around while the cursor stays visible and still; a plain left click
/// (no drag) outside the UI captures again.
/// WASD moves on the horizontal plane, Space up, C down, Shift boosts, mouse wheel sets base speed.
/// </summary>
public sealed unsafe class FreeCameraController
{
    private const float LookSensitivity = 0.0025f;
    private const float PitchLimit = 1.55f;

    /// <summary>Mouse travel, in pixels, beyond which a free-mode press is a drag, not a click.</summary>
    private const float ClickTolerance = 4f;

    private readonly SDL_Window* _window;
    private Vector2 _lookDelta;
    private Vector2 _pressTravel;
    private Vector2 _pressPosition;
    private Vector2 _pressGlobalPosition;
    private bool _pressing;
    private bool _movedPastClick;

    public FreeCameraController(SDL_Window* window)
    {
        _window = window;
        SetCaptured(true);
    }

    public float Speed { get; private set; } = 20f;

    /// <summary>True while the cursor is locked to the window and drives the view.</summary>
    public bool Captured { get; private set; }

    /// <summary>True while mouse motion drives the camera (captured, or dragging in free mode): the UI must ignore it.</summary>
    public bool OwnsMouse => Captured || _pressing;

    /// <param name="uiWantsMouse">True when the cursor is over the UI: clicks then never capture.</param>
    public void ProcessEvent(in SDL_Event e, bool uiWantsMouse)
    {
        switch ((SDL_EventType)e.type)
        {
            case SDL_EventType.SDL_EVENT_KEY_DOWN when e.key.scancode == SDL_Scancode.SDL_SCANCODE_ESCAPE && !e.key.repeat && Captured:
                SetCaptured(false);
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN when e.button.button == SDL_BUTTON_LEFT && !Captured && !uiWantsMouse:
                _pressPosition = new Vector2(e.button.x, e.button.y);
                _pressGlobalPosition = GlobalMousePosition();
                BeginDrag();
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP when e.button.button == SDL_BUTTON_LEFT && _pressing:
                EndDrag();
                if (!_movedPastClick)
                {
                    SetCaptured(true);
                }

                break;
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                OnMouseMotion(new Vector2(e.motion.xrel, e.motion.yrel));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_WHEEL when !uiWantsMouse:
                Speed = Math.Clamp(Speed * MathF.Pow(1.2f, e.wheel.y), 1f, 500f);
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                if (_pressing)
                {
                    EndDrag();
                }

                SetCaptured(false);
                break;
        }
    }

    public void Update(ref Camera camera, float dt)
    {
        camera.Yaw -= _lookDelta.X * LookSensitivity;
        camera.Pitch = Math.Clamp(camera.Pitch - (_lookDelta.Y * LookSensitivity), -PitchLimit, PitchLimit);
        _lookDelta = Vector2.Zero;

        var keys = SDL_GetKeyboardState(null);
        var forward = camera.FlatForward;
        var horizontal = Vector3.Zero;
        if (keys[(int)SDL_Scancode.SDL_SCANCODE_W])
        {
            horizontal += forward;
        }

        if (keys[(int)SDL_Scancode.SDL_SCANCODE_S])
        {
            horizontal -= forward;
        }

        if (keys[(int)SDL_Scancode.SDL_SCANCODE_D])
        {
            horizontal += camera.Right;
        }

        if (keys[(int)SDL_Scancode.SDL_SCANCODE_A])
        {
            horizontal -= camera.Right;
        }

        var vertical = 0f;
        if (keys[(int)SDL_Scancode.SDL_SCANCODE_SPACE])
        {
            vertical += 1f;
        }

        if (keys[(int)SDL_Scancode.SDL_SCANCODE_C])
        {
            vertical -= 1f;
        }

        // Horizontal and vertical are independent: WASD and view pitch never change altitude.
        if (horizontal != Vector3.Zero)
        {
            horizontal = Vector3.Normalize(horizontal);
        }

        var boost = keys[(int)SDL_Scancode.SDL_SCANCODE_LSHIFT] ? 4f : 1f;
        camera.Position += (horizontal + (Vector3.UnitY * vertical)) * (Speed * boost * dt);
    }

    private void OnMouseMotion(Vector2 delta)
    {
        if (!Captured && !_pressing)
        {
            return;
        }

        // Looks from the first pixel. A press that stays within the click tolerance still
        // counts as a click on release; its tiny rotation is negligible.
        _lookDelta += delta;
        if (_pressing && !_movedPastClick)
        {
            _pressTravel += delta;
            _movedPastClick = _pressTravel.LengthSquared() > ClickTolerance * ClickTolerance;
        }
    }

    /// <summary>
    /// Relative mode with a visible cursor, from the press on: the OS keeps the pointer still
    /// while motion keeps coming, so the view turns without any cursor travel.
    /// </summary>
    private void BeginDrag()
    {
        _pressing = true;
        _movedPastClick = false;
        _pressTravel = Vector2.Zero;
        SetRelativeMode(true, cursorVisible: true);
        OsCursor.PinRelative(_pressGlobalPosition); // macOS recentres the cursor on relative mode.
    }

    private void EndDrag()
    {
        _pressing = false;
        SetRelativeMode(false, cursorVisible: true);
        SDL_WarpMouseInWindow(_window, _pressPosition.X, _pressPosition.Y);
    }

    private void SetCaptured(bool captured)
    {
        Captured = captured;
        _lookDelta = Vector2.Zero;
        SetRelativeMode(captured, cursorVisible: false);
    }

    private static Vector2 GlobalMousePosition()
    {
        float x, y;
        SDL_GetGlobalMouseState(&x, &y);
        return new Vector2(x, y);
    }

    private void SetRelativeMode(bool enabled, bool cursorVisible)
    {
        // Read by SDL when relative mode is enabled: set them first. A visible cursor must not be
        // recentred (SDL's default), so it stays where the drag started. macOS ignores this hint:
        // see OsCursor.PinRelative.
        SDL_SetHint(SDL_HINT_MOUSE_RELATIVE_CURSOR_VISIBLE, cursorVisible ? "1" : "0");
        SDL_SetHint(SDL_HINT_MOUSE_RELATIVE_MODE_CENTER, cursorVisible ? "0" : "1");
        SDL_SetWindowRelativeMouseMode(_window, enabled);
    }
}
