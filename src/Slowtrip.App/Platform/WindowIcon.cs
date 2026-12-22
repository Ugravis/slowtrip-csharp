using SDL;
using static SDL.SDL3;

namespace Slowtrip.App.Platform;

/// <summary>Window and taskbar icon. macOS uses the bundle's icon instead (slowtrip.icns).</summary>
public static unsafe class WindowIcon
{
    private const string Resource = "Icon/slowtrip.png";

    /// <summary>Best effort: a window without its icon is still playable.</summary>
    public static void Apply(SDL_Window* window)
    {
        if (OperatingSystem.IsMacOS())
        {
            return;
        }

        using var stream = typeof(WindowIcon).Assembly.GetManifestResourceStream(Resource)
            ?? throw new InvalidOperationException($"Embedded icon {Resource} not found.");
        var png = new byte[stream.Length];
        stream.ReadExactly(png);
        fixed (byte* data = png)
        {
            var surface = SDL_LoadPNG_IO(SDL_IOFromConstMem((nint)data, (nuint)png.Length), true);
            if (surface != null)
            {
                SDL_SetWindowIcon(window, surface); // Copies the pixels.
                SDL_DestroySurface(surface);
            }
        }
    }
}
