using System.Numerics;
using Hexa.NET.ImGui;
using SDL;
using static SDL.SDL3;

namespace Slowtrip.App.Gui;

/// <summary>Feeds SDL window and mouse state to Dear ImGui. Keyboard input is not wired yet.</summary>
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
        io.Fonts.AddFontDefault();
        LucideIcons.MergeInto(io.Fonts);
        ImGui.StyleColorsDark();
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
    }

    public void Dispose() => ImGui.DestroyContext(_context);
}
