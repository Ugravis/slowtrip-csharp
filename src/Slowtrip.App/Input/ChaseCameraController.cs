using System.Numerics;
using SDL;
using Slowtrip.Input;
using Slowtrip.Render;

namespace Slowtrip.App.Input;

/// <summary>
/// SDL adapter of <see cref="ChaseCameraLogic"/>. Orbits with the mouse like the fly camera looks
/// around (<see cref="MouseLook"/>): captured, motion orbits; free, left-drag orbits. Wheel zooms.
/// </summary>
public sealed unsafe class ChaseCameraController
{
    private readonly ChaseCameraLogic _logic = new();
    private readonly MouseLook _mouse;

    public ChaseCameraController(SDL_Window* window) => _mouse = new MouseLook(window);

    /// <inheritdoc cref="FreeCameraLogic.Captured"/>
    public bool Captured => _mouse.Captured;

    /// <inheritdoc cref="FreeCameraLogic.OwnsMouse"/>
    public bool OwnsMouse => _mouse.OwnsMouse;

    /// <inheritdoc cref="ChaseCameraLogic.GroundHeight"/>
    public Func<float, float, float>? GroundHeight
    {
        get => _logic.GroundHeight;
        set => _logic.GroundHeight = value;
    }

    /// <inheritdoc cref="ChaseCameraLogic.Reset"/>
    public void Reset() => _logic.Reset();

    /// <inheritdoc cref="MouseLook.Capture"/>
    public void Capture() => _mouse.Capture();

    /// <inheritdoc cref="MouseLook.ReleaseCursor"/>
    public void ReleaseCursor() => _mouse.ReleaseCursor();

    /// <param name="uiWantsMouse">True when the cursor is over the UI: presses and wheel are then ignored.</param>
    public void ProcessEvent(in SDL_Event e, bool uiWantsMouse)
    {
        _mouse.ProcessEvent(e, uiWantsMouse);
        if ((SDL_EventType)e.type == SDL_EventType.SDL_EVENT_MOUSE_WHEEL && !uiWantsMouse)
        {
            _logic.Zoom(e.wheel.y);
        }
    }

    /// <inheritdoc cref="ChaseCameraLogic.Update"/>
    public void Update(ref Camera camera, Vector3 target, Vector3 forward, float speed, float dt)
    {
        var look = _mouse.TakeLook();
        if (look != Vector2.Zero)
        {
            _logic.Orbit(look);
        }

        _logic.Update(ref camera, target, forward, speed, dt);
    }
}
