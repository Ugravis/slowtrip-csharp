using SDL;
using Slowtrip.Vehicles.Simulation;
using static SDL.SDL3;

namespace Slowtrip.App.Input;

/// <summary>
/// Reads driving keys into <see cref="VehicleControls"/>. Scancodes are physical positions: ZQSD on
/// AZERTY is WASD on QWERTY. Arrow keys work too. Either Shift, held, drifts, or sprints on a bicycle, or boosts a motorcycle; I, held, insists on the starter.
/// </summary>
public static unsafe class VehicleInput
{
    /// <param name="twoWheeler">Up and down arrows lift its wheels instead of driving, Space hops.</param>
    public static VehicleControls Read(bool twoWheeler)
    {
        var keys = SDL_GetKeyboardState(null);
        var shift = keys[(int)SDL_Scancode.SDL_SCANCODE_LSHIFT] || keys[(int)SDL_Scancode.SDL_SCANCODE_RSHIFT];
        var arrows = Axis(keys, SDL_Scancode.SDL_SCANCODE_UP, SDL_Scancode.SDL_SCANCODE_DOWN);
        return new VehicleControls
        {
            Drive = Math.Clamp(Axis(keys, SDL_Scancode.SDL_SCANCODE_W, SDL_Scancode.SDL_SCANCODE_S) + (twoWheeler ? 0f : arrows), -1f, 1f),
            Jump = twoWheeler && keys[(int)SDL_Scancode.SDL_SCANCODE_SPACE],
            Lift = twoWheeler ? -arrows : 0f,
            Steer = Math.Clamp(Axis(keys, SDL_Scancode.SDL_SCANCODE_D, SDL_Scancode.SDL_SCANCODE_A) + Axis(keys, SDL_Scancode.SDL_SCANCODE_RIGHT, SDL_Scancode.SDL_SCANCODE_LEFT), -1f, 1f),
            Ignition = keys[(int)SDL_Scancode.SDL_SCANCODE_I],
            Drift = shift,
            Sprint = shift,
            Boost = twoWheeler && shift, // Elsewhere it only drifts, for now.
        };
    }

    private static float Axis(SDLBool* keys, SDL_Scancode positive, SDL_Scancode negative) =>
        (keys[(int)positive] ? 1f : 0f) - (keys[(int)negative] ? 1f : 0f);
}
