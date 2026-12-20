using SDL;
using Slowtrip.App.Gui;

namespace Slowtrip.App.Input;

/// <summary>
/// Platform zoom shortcuts for the UI: Cmd (macOS) or Ctrl (elsewhere) with + / - / 0.
/// Keycodes follow the keyboard layout, so AZERTY and QWERTY both work.
/// </summary>
public static class UiZoomShortcuts
{
    private static readonly SDL_Keymod Modifier = OperatingSystem.IsMacOS() ? SDL_Keymod.SDL_KMOD_GUI : SDL_Keymod.SDL_KMOD_CTRL;

    /// <summary>Applies the shortcut carried by a key-down event. Returns true when it was one.</summary>
    public static bool TryHandle(in SDL_KeyboardEvent key, UiScale scale)
    {
        if ((key.mod & Modifier) == 0)
        {
            return false;
        }

        switch (key.key)
        {
            case SDL_Keycode.SDLK_EQUALS or SDL_Keycode.SDLK_PLUS or SDL_Keycode.SDLK_KP_PLUS:
                scale.ZoomIn();
                return true;
            case SDL_Keycode.SDLK_MINUS or SDL_Keycode.SDLK_KP_MINUS:
                scale.ZoomOut();
                return true;
            case SDL_Keycode.SDLK_0 or SDL_Keycode.SDLK_KP_0:
                scale.Reset();
                return true;
            default:
                return false;
        }
    }
}
