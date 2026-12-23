using SDL;
using Slowtrip.Vehicles.Simulation;
using static SDL.SDL3;

namespace Slowtrip.App.Input;

/// <summary>
/// Reads driving keys into <see cref="VehicleControls"/>. Scancodes are physical positions: ZQSD on
/// AZERTY is WASD on QWERTY. Arrow keys work too. Either Shift, held, drifts; I, held, insists on the starter.
/// </summary>
public static unsafe class VehicleInput
{
    public static VehicleControls Read()
    {
        var keys = SDL_GetKeyboardState(null);
        return new VehicleControls
        {
            Drive = Math.Clamp(Axis(keys, SDL_Scancode.SDL_SCANCODE_W, SDL_Scancode.SDL_SCANCODE_S) + Axis(keys, SDL_Scancode.SDL_SCANCODE_UP, SDL_Scancode.SDL_SCANCODE_DOWN), -1f, 1f),
            Steer = Math.Clamp(Axis(keys, SDL_Scancode.SDL_SCANCODE_D, SDL_Scancode.SDL_SCANCODE_A) + Axis(keys, SDL_Scancode.SDL_SCANCODE_RIGHT, SDL_Scancode.SDL_SCANCODE_LEFT), -1f, 1f),
            Ignition = keys[(int)SDL_Scancode.SDL_SCANCODE_I],
            Drift = keys[(int)SDL_Scancode.SDL_SCANCODE_LSHIFT] || keys[(int)SDL_Scancode.SDL_SCANCODE_RSHIFT],
        };
    }

    private static float Axis(SDLBool* keys, SDL_Scancode positive, SDL_Scancode negative) =>
        (keys[(int)positive] ? 1f : 0f) - (keys[(int)negative] ? 1f : 0f);
}
