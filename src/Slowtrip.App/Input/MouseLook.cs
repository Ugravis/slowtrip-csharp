using System.Numerics;
using SDL;
using Slowtrip.App.Platform;
using Slowtrip.Input;
using static SDL.SDL3;

namespace Slowtrip.App.Input;

/// <summary>
/// SDL side of the mouse-look cursor state machine of <see cref="FreeCameraLogic"/>, shared by the
/// cameras that look around with the mouse. Captured: motion looks, Esc frees the cursor. Free:
/// left-drag looks with the pointer pinned, a plain click captures again. Applies the cursor actions
/// (relative mode, warp, pinning). The owner reads <see cref="TakeLook"/> and handles the wheel.
/// </summary>
public sealed unsafe class MouseLook
{
    private readonly SDL_Window* _window;
    private Vector2 _pressGlobalPosition;

    public MouseLook(SDL_Window* window) => _window = window;

    /// <summary>Cursor state and, for the fly camera, movement.</summary>
    public FreeCameraLogic Logic { get; } = new();

    /// <inheritdoc cref="FreeCameraLogic.Captured"/>
    public bool Captured => Logic.Captured;

    /// <inheritdoc cref="FreeCameraLogic.OwnsMouse"/>
    public bool OwnsMouse => Logic.OwnsMouse;

    /// <inheritdoc cref="FreeCameraLogic.TakeLook"/>
    public Vector2 TakeLook() => Logic.TakeLook();

    /// <summary>
    /// Locks the cursor: motion drives the view. Re-applies relative mode when already captured:
    /// the OS may have ignored it (macOS, before the window has focus) while SDL believes it set.
    /// Brings the pointer over the window first when it is elsewhere.
    /// </summary>
    public void Capture()
    {
        var actions = Logic.Capture();
        if (actions == CursorActions.None && Logic.Captured)
        {
            SetRelativeMode(false, cursorVisible: true); // SDL skips setting the state it believes in.
            actions = CursorActions.Capture;
        }

        // macOS: relative mode only takes hold with the pointer over the window (mouse focus).
        if ((actions & CursorActions.Capture) != 0 && SDL_GetMouseFocus() != _window)
        {
            int w, h;
            SDL_GetWindowSize(_window, &w, &h);
            SDL_WarpMouseInWindow(_window, w * 0.5f, h * 0.5f);
        }

        Apply(actions);
    }

    /// <summary>Frees the cursor and ends any drag, e.g. when another controller takes over.</summary>
    public void ReleaseCursor() => Apply(Logic.OnFocusLost());

    /// <param name="uiWantsMouse">True when the cursor is over the UI: clicks then never capture.</param>
    public void ProcessEvent(in SDL_Event e, bool uiWantsMouse)
    {
        switch ((SDL_EventType)e.type)
        {
            case SDL_EventType.SDL_EVENT_KEY_DOWN when e.key.scancode == SDL_Scancode.SDL_SCANCODE_ESCAPE && !e.key.repeat:
                Apply(Logic.OnEscape());
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN when e.button.button == SDL_BUTTON_LEFT:
                _pressGlobalPosition = GlobalMousePosition();
                Apply(Logic.OnLeftPress(new Vector2(e.button.x, e.button.y), uiWantsMouse));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP when e.button.button == SDL_BUTTON_LEFT:
                Apply(Logic.OnLeftRelease());
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                Logic.OnMouseMotion(new Vector2(e.motion.xrel, e.motion.yrel));
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                Apply(Logic.OnFocusLost());
                break;
        }
    }

    private void Apply(CursorActions actions)
    {
        if ((actions & CursorActions.EndDrag) != 0)
        {
            SetRelativeMode(false, cursorVisible: true);
            SDL_WarpMouseInWindow(_window, Logic.PressPosition.X, Logic.PressPosition.Y);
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
