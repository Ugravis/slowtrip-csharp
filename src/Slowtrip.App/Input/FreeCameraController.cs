using SDL;
using Slowtrip.Input;
using Slowtrip.Render;
using static SDL.SDL3;

namespace Slowtrip.App.Input;

/// <summary>
/// SDL adapter of <see cref="FreeCameraLogic"/>: mouse look through <see cref="MouseLook"/>, keyboard
/// state into movement. WASD moves on the horizontal plane, Space up, C down, Shift boosts, mouse
/// wheel sets base speed.
/// </summary>
public sealed unsafe class FreeCameraController
{
    private readonly MouseLook _mouse;

    public FreeCameraController(SDL_Window* window)
    {
        _mouse = new MouseLook(window);
        _mouse.Capture();
    }

    /// <summary>Base speed, in m/s, clamped like the mouse wheel.</summary>
    public float Speed
    {
        get => _mouse.Logic.Speed;
        set => _mouse.Logic.Speed = Math.Clamp(value, FreeCameraLogic.MinSpeed, FreeCameraLogic.MaxSpeed);
    }

    /// <inheritdoc cref="FreeCameraLogic.Captured"/>
    public bool Captured => _mouse.Captured;

    /// <inheritdoc cref="FreeCameraLogic.OwnsMouse"/>
    public bool OwnsMouse => _mouse.OwnsMouse;

    /// <inheritdoc cref="MouseLook.ReleaseCursor"/>
    public void ReleaseCursor() => _mouse.ReleaseCursor();

    /// <inheritdoc cref="MouseLook.Capture"/>
    public void Capture() => _mouse.Capture();

    /// <param name="uiWantsMouse">True when the cursor is over the UI: clicks then never capture.</param>
    public void ProcessEvent(in SDL_Event e, bool uiWantsMouse)
    {
        _mouse.ProcessEvent(e, uiWantsMouse);
        if ((SDL_EventType)e.type == SDL_EventType.SDL_EVENT_MOUSE_WHEEL)
        {
            _mouse.Logic.OnWheel(e.wheel.y, uiWantsMouse);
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
        _mouse.Logic.Update(ref camera, move, dt);
    }

    private static float Axis(SDLBool* keys, SDL_Scancode positive, SDL_Scancode negative) =>
        (keys[(int)positive] ? 1f : 0f) - (keys[(int)negative] ? 1f : 0f);
}
