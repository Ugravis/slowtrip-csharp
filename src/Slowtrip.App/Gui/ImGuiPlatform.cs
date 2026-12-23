using System.Numerics;
using Hexa.NET.ImGui;
using SDL;
using static SDL.SDL3;

namespace Slowtrip.App.Gui;

/// <summary>Feeds SDL window and mouse state to Dear ImGui, and the keyboard while a text field is edited: the rest of the time, keys are the game's.</summary>
public sealed unsafe class ImGuiPlatform : IDisposable
{
    private readonly SDL_Window* _window;
    private readonly ImGuiContextPtr _context;

    public ImGuiPlatform(SDL_Window* window)
    {
        _window = window;
        _context = ImGui.CreateContext();
        ImGui.SetCurrentContext(_context);

        var io = ImGui.GetIO();
        io.IniFilename = null; // No imgui.ini next to the executable.
        UiFonts.Load(io.Fonts);
        UiTheme.Apply(ImGui.GetStyle());
    }

    public static bool WantCaptureMouse => ImGui.GetIO().WantCaptureMouse;

    /// <param name="gameOwnsMouse">
    /// When true the game owns the mouse: motion, presses and wheel are not forwarded.
    /// Releases still are, so a press ImGui saw never stays stuck down.
    /// </param>
    public static void ProcessEvent(in SDL_Event e, bool gameOwnsMouse)
    {
        var io = ImGui.GetIO();
        switch ((SDL_EventType)e.type)
        {
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION or SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN
                or SDL_EventType.SDL_EVENT_MOUSE_WHEEL when gameOwnsMouse:
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                io.AddMousePosEvent(e.motion.x, e.motion.y);
                break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
                var button = e.button.button switch
                {
                    1 => 0, // Left
                    3 => 1, // Right
                    2 => 2, // Middle
                    _ => -1,
                };
                if (button >= 0)
                {
                    io.AddMouseButtonEvent(button, e.button.down);
                }

                break;
            case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                io.AddMouseWheelEvent(e.wheel.x, e.wheel.y);
                break;
            case SDL_EventType.SDL_EVENT_TEXT_INPUT when io.WantTextInput:
                io.AddInputCharactersUTF8(e.text.text);
                break;
            case SDL_EventType.SDL_EVENT_KEY_DOWN when io.WantTextInput:
            case SDL_EventType.SDL_EVENT_KEY_UP: // Always: a key ImGui saw pressed never stays stuck down.
                io.AddKeyEvent(ImGuiKey.ModCtrl, (e.key.mod & SDL_Keymod.SDL_KMOD_CTRL) != 0);
                io.AddKeyEvent(ImGuiKey.ModShift, (e.key.mod & SDL_Keymod.SDL_KMOD_SHIFT) != 0);
                io.AddKeyEvent(ImGuiKey.ModSuper, (e.key.mod & SDL_Keymod.SDL_KMOD_GUI) != 0);
                if (EditingKey(e.key.scancode) is var key and not ImGuiKey.None)
                {
                    io.AddKeyEvent(key, e.key.down);
                }

                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED:
                io.AddFocusEvent(true);
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                io.AddFocusEvent(false);
                break;
        }
    }

    public void NewFrame(float deltaSeconds, bool gameOwnsMouse)
    {
        int w, h, pw, ph;
        SDL_GetWindowSize(_window, &w, &h);
        SDL_GetWindowSizeInPixels(_window, &pw, &ph);

        var io = ImGui.GetIO();
        io.DisplaySize = new Vector2(w, h);
        io.DisplayFramebufferScale = w > 0 && h > 0 ? new Vector2(pw / (float)w, ph / (float)h) : Vector2.One;
        io.DeltaTime = deltaSeconds > 0f ? deltaSeconds : 1f / 60f;
        if (gameOwnsMouse)
        {
            io.AddMousePosEvent(-float.MaxValue, -float.MaxValue); // No hover while the game owns the mouse.
        }

        ImGui.NewFrame();
        if (io.WantTextInput != SDL_TextInputActive(_window))
        {
            if (io.WantTextInput)
            {
                SDL_StartTextInput(_window);
            }
            else
            {
                SDL_StopTextInput(_window);
            }
        }
    }

    /// <summary>The keys a text field knows, besides characters.</summary>
    private static ImGuiKey EditingKey(SDL_Scancode key) => key switch
    {
        SDL_Scancode.SDL_SCANCODE_RETURN => ImGuiKey.Enter,
        SDL_Scancode.SDL_SCANCODE_KP_ENTER => ImGuiKey.KeypadEnter,
        SDL_Scancode.SDL_SCANCODE_ESCAPE => ImGuiKey.Escape,
        SDL_Scancode.SDL_SCANCODE_BACKSPACE => ImGuiKey.Backspace,
        SDL_Scancode.SDL_SCANCODE_DELETE => ImGuiKey.Delete,
        SDL_Scancode.SDL_SCANCODE_LEFT => ImGuiKey.LeftArrow,
        SDL_Scancode.SDL_SCANCODE_RIGHT => ImGuiKey.RightArrow,
        SDL_Scancode.SDL_SCANCODE_HOME => ImGuiKey.Home,
        SDL_Scancode.SDL_SCANCODE_END => ImGuiKey.End,
        _ => ImGuiKey.None,
    };

    public void Dispose() => ImGui.DestroyContext(_context);
}
