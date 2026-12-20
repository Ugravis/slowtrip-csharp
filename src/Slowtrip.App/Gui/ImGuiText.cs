using System.Runtime.CompilerServices;
using System.Text.Unicode;
using Hexa.NET.ImGui;

namespace Slowtrip.App.Gui;

/// <summary>Allocation-free ImGui text: interpolated strings format straight into a caller's UTF-8 buffer.</summary>
public static unsafe class ImGuiText
{
    public static void Line(Span<byte> buffer, [InterpolatedStringHandlerArgument(nameof(buffer))] ref Utf8.TryWriteInterpolatedStringHandler text)
    {
        Utf8.TryWrite(buffer, ref text, out var written);
        fixed (byte* p = buffer)
        {
            ImGui.TextUnformatted(p, p + written);
        }
    }
}
