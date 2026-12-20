using System.Numerics;
using SDL;
using Slowtrip.App.Platform;
using Slowtrip.Input;
using Slowtrip.Render;
using static SDL.SDL3;

namespace Slowtrip.App.Input;

/// <summary>
/// SDL adapter of <see cref="FreeCameraLogic"/>: translates SDL events and keyboard state into
/// logic calls, and applies the cursor actions it returns (relative mode, warp, pinning).
/// WASD moves on the horizontal plane, Space up, C down, Shift boosts, mouse wheel sets base speed.
/// </summary>
public sealed unsafe class FreeCameraController
{
    private readonly SDL_Window* _window;
    private readonly FreeCameraLogic _logic = new();
    private Vector2 _pressGlobalPosition;

    public FreeCameraController(SDL_Window* window)
    {
        _window = window;
        Apply(CursorActions.Capture);
    }

    /// <summary>Base speed, in m/s, clamped like the mouse wheel.</summary>
    public float Speed
    {
        get => _logic.Speed;
        set => _logic.Speed = Math.Clamp(value, FreeCameraLogic.MinSpeed, FreeCameraLogic.MaxSpeed);
    }

    /// <inheritdoc cref="FreeCameraLogic.Captured"/>
    public bool Captured => _logic.Captured;

    /// <inheritdoc cref="FreeCameraLogic.OwnsMouse"/>
    public bool OwnsMouse => _logic.OwnsMouse;

    /// <summary>Frees the cursor and ends any drag, e.g. when another controller takes over.</summary>
    public void ReleaseCursor() => Apply(_logic.OnFocusLost());

    /// <param name="uiWantsMouse">True when the cursor is over the UI: clicks then never capture.</param>
    public void ProcessEvent(in SDL_Event e, bool uiWantsMouse)
    {
        switch ((SDL_EventType)e.type)
        {
            case SDL_EventType.SDL_EVENT_KEY_DOWN when e.key.scancode == SDL_Scancode.SDL_SCANCODE_ESCAPE && !e.key.repeat:
                Apply(_logic.OnEscape());
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN when e.button.button == SDL_BUTTON_LEFT:
                _pressGlobalPosition = GlobalMousePosition();
                Apply(_logic.OnLeftPress(new Vector2(e.button.x, e.button.y), uiWantsMouse));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP when e.button.button == SDL_BUTTON_LEFT:
                Apply(_logic.OnLeftRelease());
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                _logic.OnMouseMotion(new Vector2(e.motion.xrel, e.motion.yrel));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                _logic.OnWheel(e.wheel.y, uiWantsMouse);
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                Apply(_logic.OnFocusLost());
                break;
        }
    }

    public void Update(ref Camera camera, float dt)
    {
        var keys = SDL_GetKeyboardState(null);
        var move = new CameraMoveInput(
            Forward: Axis(keys, SDL_Scancode.SDL_SCANCODE_W, SDL_Scancode.SDL_SCANCODE_S),
            Right: Axis(keys, SDL_Scancode.SDL_SCANCODE_D, SDL_Scancode.SDL_SCANCODE_A),
            Up: Axis(keys, SDL_Scancode.SDL_SCANCODE_SPACE, SDL_Scancode.SDL_SCANCODE_C),
            Boost: keys[(int)SDL_Scancode.SDL_SCANCODE_LSHIFT]);
        _logic.Update(ref camera, move, dt);
    }

    private static float Axis(SDLBool* keys, SDL_Scancode positive, SDL_Scancode negative) =>
        (keys[(int)positive] ? 1f : 0f) - (keys[(int)negative] ? 1f : 0f);

    private void Apply(CursorActions actions)
    {
        if ((actions & CursorActions.EndDrag) != 0)
        {
            SetRelativeMode(false, cursorVisible: true);
            SDL_WarpMouseInWindow(_window, _logic.PressPosition.X, _logic.PressPosition.Y);
        }

        if ((actions & CursorActions.Release) != 0)
        {
            SetRelativeMode(false, cursorVisible: false);
        }

        if ((actions & CursorActions.Capture) != 0)
        {
            SetRelativeMode(true, cursorVisible: false);
        }

        if ((actions & CursorActions.BeginDrag) != 0)
        {
            // Relative mode with a visible cursor, from the press on: the OS keeps the pointer still
            // while motion keeps coming, so the view turns without any cursor travel.
            SetRelativeMode(true, cursorVisible: true);
            OsCursor.PinRelative(_pressGlobalPosition); // macOS recentres the cursor on relative mode.
        }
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
