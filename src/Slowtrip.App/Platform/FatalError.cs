using SDL;
using static SDL.SDL3;

namespace Slowtrip.App.Platform;

/// <summary>Last-resort error report: released builds have no console to print to.</summary>
public static unsafe class FatalError
{
    public static void Show(Exception exception)
    {
        Console.Error.WriteLine(exception);
        SDL_ShowSimpleMessageBox(
            SDL_MessageBoxFlags.SDL_MESSAGEBOX_ERROR,
            "slowtrip",
            $"slowtrip has to close.\n\n{exception.Message}\n\nIf this happens at startup, update your graphics driver.",
            null);
    }
}
