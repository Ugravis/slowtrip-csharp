using System.Runtime.InteropServices;

namespace Slowtrip.App.Platform;

/// <summary>
/// macOS: AppKit builds the application menus lazily (Apple and Window menus, symbol images)
/// while routing the first key event, to look for key equivalents. That costs ~100 ms on the
/// first key press in game. Posting one harmless F19 press (backed by a CGEvent, like hardware
/// input: a plain NSEvent takes a cheaper path that builds nothing) through the app's own event
/// queue when the window first gains focus moves the cost there.
/// </summary>
public static unsafe partial class AppKitWarmup
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const ushort KeyCodeF19 = 0x50; // Not bound in game.

    /// <summary>
    /// Call once, on the first window focus gain: AppKit only builds the menus for an active app,
    /// and routes key events to the key window. No-op outside macOS.
    /// </summary>
    public static void PrewarmMenus()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var send = NativeLibrary.GetExport(NativeLibrary.Load(ObjC), "objc_msgSend");
        var msg = (delegate* unmanaged<nint, nint, nint>)send;
        var post = (delegate* unmanaged<nint, nint, nint, byte, void>)send;

        var pool = objc_autoreleasePoolPush();
        try
        {
            var app = msg(Class("NSApplication"), Sel("sharedApplication"));
            // Queued, not dispatched now: SDL's next event pump routes them like real key presses.
            post(app, Sel("postEvent:atStart:"), KeyEvent(send, keyDown: true), 0);
            post(app, Sel("postEvent:atStart:"), KeyEvent(send, keyDown: false), 0);
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    /// <summary>NSEvent backed by a real CGEvent, as hardware key presses are (AppKit routes them differently).</summary>
    private static nint KeyEvent(nint send, bool keyDown)
    {
        var cgEvent = CGEventCreateKeyboardEvent(0, KeyCodeF19, keyDown ? (byte)1 : (byte)0);
        var fromCg = (delegate* unmanaged<nint, nint, nint, nint>)send;
        var nsEvent = fromCg(Class("NSEvent"), Sel("eventWithCGEvent:"), cgEvent);
        CFRelease(cgEvent); // The NSEvent retains its own reference.
        return nsEvent;
    }

    private static nint Class(string name) => objc_getClass(name);

    private static nint Sel(string name) => sel_registerName(name);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGEventCreateKeyboardEvent(nint source, ushort virtualKey, byte keyDown);

    [LibraryImport(CoreGraphics)]
    private static partial void CFRelease(nint obj);

    [LibraryImport(ObjC)]
    private static partial nint objc_autoreleasePoolPush();

    [LibraryImport(ObjC)]
    private static partial void objc_autoreleasePoolPop(nint pool);

}
