using System.Numerics;
using SDL;
using Slowtrip.Render;
using static SDL.SDL3;

namespace Slowtrip.App.Input;

/// <summary>
/// Debug fly camera. Hold right mouse to look, WASD to move, Q/E down/up, Shift to go fast,
/// mouse wheel to change base speed.
/// </summary>
public sealed unsafe class FreeCameraController
{
    private const float LookSensitivity = 0.0025f;
    private const float PitchLimit = 1.55f;

    private readonly SDL_Window* _window;
    private Vector2 _lookDelta;
    private bool _looking;

    public FreeCameraController(SDL_Window* window) => _window = window;

    public float Speed { get; private set; } = 20f;

    public void ProcessEvent(in SDL_Event e, bool uiWantsMouse)
    {
        switch ((SDL_EventType)e.type)
        {
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN when e.button.button == 3 && !uiWantsMouse:
                SetLooking(true);
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP when e.button.button == 3:
                SetLooking(false);
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION when _looking:
                _lookDelta += new Vector2(e.motion.xrel, e.motion.yrel);
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_WHEEL when !uiWantsMouse:
                Speed = Math.Clamp(Speed * MathF.Pow(1.2f, e.wheel.y), 1f, 500f);
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                SetLooking(false);
                break;
        }
    }

    public void Update(ref Camera camera, float dt)
    {
        camera.Yaw -= _lookDelta.X * LookSensitivity;
        camera.Pitch = Math.Clamp(camera.Pitch - (_lookDelta.Y * LookSensitivity), -PitchLimit, PitchLimit);
        _lookDelta = Vector2.Zero;

        var keys = SDL_GetKeyboardState(null);
        var move = Vector3.Zero;
        if (keys[(int)SDL_Scancode.SDL_SCANCODE_W])
        {
            move += camera.Forward;
        }

        if (keys[(int)SDL_Scancode.SDL_SCANCODE_S])
        {
            move -= camera.Forward;
        }

        if (keys[(int)SDL_Scancode.SDL_SCANCODE_D])
        {
            move += camera.Right;
        }

        if (keys[(int)SDL_Scancode.SDL_SCANCODE_A])
        {
            move -= camera.Right;
        }

        if (keys[(int)SDL_Scancode.SDL_SCANCODE_E])
        {
            move += Vector3.UnitY;
        }

        if (keys[(int)SDL_Scancode.SDL_SCANCODE_Q])
        {
            move -= Vector3.UnitY;
        }

        if (move != Vector3.Zero)
        {
            var boost = keys[(int)SDL_Scancode.SDL_SCANCODE_LSHIFT] ? 4f : 1f;
            camera.Position += Vector3.Normalize(move) * (Speed * boost * dt);
        }
    }

    private void SetLooking(bool looking)
    {
        _looking = looking;
        SDL_SetWindowRelativeMouseMode(_window, looking);
    }
}
