using System.Numerics;
using System.Runtime.InteropServices;
using static SDL.SDL3;

namespace Slowtrip.App.Platform;

/// <summary>
/// Cursor control SDL lacks. On macOS, enabling relative mode always recentres the cursor, and
/// SDL_WarpMouseInWindow only moves SDL's internal position while relative mode is on.
/// </summary>
public static partial class OsCursor
{
    private const int Success = 0; // kCGErrorSuccess.
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    /// <summary>
    /// Call right after enabling relative mode: moves the visible cursor to a global position
    /// (SDL global coordinates) and keeps it detached from the hardware mouse.
    /// </summary>
    /// <returns>True when the cursor was moved.</returns>
    public static bool PinRelative(Vector2 globalPosition)
    {
        // Through SDL, not CGWarpMouseCursorPosition directly: SDL records the warp target and
        // would otherwise drop every motion event for 250 ms as "queued before the warp".
        if (!SDL_WarpMouseGlobal(globalPosition.X, globalPosition.Y))
        {
            return false;
        }

        // Re-detach right after the warp, as SDL does when it enables relative mode: this also
        // cancels macOS's post-warp local event suppression (another 250 ms freeze).
        // The reset only happens on an actual state change, hence the attach/detach pair.
        return !OperatingSystem.IsMacOS()
            || (CGAssociateMouseAndMouseCursorPosition(1) == Success && CGAssociateMouseAndMouseCursorPosition(0) == Success);
    }

    [LibraryImport(CoreGraphics)]
    private static partial int CGAssociateMouseAndMouseCursorPosition(int connected);
}
