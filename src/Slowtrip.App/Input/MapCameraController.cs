using System.Numerics;
using SDL;
using Slowtrip.Input;
using Slowtrip.Render;
using static SDL.SDL3;

namespace Slowtrip.App.Input;

/// <summary>
/// SDL adapter of <see cref="MapCameraLogic"/>: left-drag orbits, shift + left-drag or right-drag pans, wheel zooms.
/// The cursor stays visible and free; SDL's auto-capture keeps drags alive outside the window.
/// </summary>
public sealed unsafe class MapCameraController
{
    private readonly SDL_Window* _window;
    private readonly MapCameraLogic _logic = new();

    public MapCameraController(SDL_Window* window) => _window = window;

    /// <inheritdoc cref="MapCameraLogic.OwnsMouse"/>
    public bool OwnsMouse => _logic.OwnsMouse;

    /// <summary>Top-down view of the whole map, north up.</summary>
    public void Frame(Vector2 min, Vector2 max, float height, float fovY)
    {
        int w, h;
        SDL_GetWindowSize(_window, &w, &h);
        _logic.Frame(min, max, height, fovY, h > 0 ? w / (float)h : 1f);
    }

    /// <inheritdoc cref="MapCameraLogic.GroundHeight"/>
    public Func<float, float, float>? GroundHeight
    {
        get => _logic.GroundHeight;
        set => _logic.GroundHeight = value;
    }

    /// <inheritdoc cref="MapCameraLogic.Pose"/>
    public MapCameraPose Pose
    {
        get => _logic.Pose;
        set => _logic.Pose = value;
    }

    /// <inheritdoc cref="MapCameraLogic.Cancel"/>
    public void Cancel() => _logic.Cancel();

    /// <param name="uiWantsMouse">True when the cursor is over the UI: presses and wheel are then ignored.</param>
    public void ProcessEvent(in SDL_Event e, bool uiWantsMouse)
    {
        switch ((SDL_EventType)e.type)
        {
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN when e.button.button == SDL_BUTTON_LEFT:
                _logic.OnLeftPress(uiWantsMouse, pan: (SDL_GetModState() & SDL_Keymod.SDL_KMOD_SHIFT) != 0);
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP when e.button.button == SDL_BUTTON_LEFT:
                _logic.OnLeftRelease();
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN when e.button.button == SDL_BUTTON_RIGHT:
                _logic.OnRightPress(uiWantsMouse);
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP when e.button.button == SDL_BUTTON_RIGHT:
                _logic.OnRightRelease();
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                _logic.OnMouseMotion(new Vector2(e.motion.xrel, e.motion.yrel));
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                _logic.OnWheel(e.wheel.y, uiWantsMouse);
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                _logic.Cancel();
                break;
        }
    }

    public void Update(ref Camera camera)
    {
        int w, h;
        SDL_GetWindowSize(_window, &w, &h); // Window coordinates: same units as mouse motion.
        _logic.Update(ref camera, h);
    }
}
