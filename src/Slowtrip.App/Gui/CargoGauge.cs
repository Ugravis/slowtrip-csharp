using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Sim.Cargo;

namespace Slowtrip.App.Gui;

/// <summary>
/// Volume and weight of a load on one bar, both as shares of their limits: the volume fills it, the weight is a needle over
/// it. Whichever reaches the end first stops the loading, and turns red. Above it, each with the mark it has on the
/// bar, its value out of the limit. Allocation-free.
/// </summary>
public static class CargoGauge
{
    private const float BarHeight = 8f;
    private const float NeedleWidth = 3f;
    private const float NeedleOverhang = 3f; // Above and below the bar.
    private const float SwatchSize = 8f;

    private const uint VolumeU32 = 0xFF1480F5u; // Of the goods in the vehicle (#F58014), ABGR.
    private const uint WeightU32 = 0xFFFFFFFFu;
    private const uint AlertU32 = 0xFF4444EFu; // UiTheme.DangerHovered.

    public static void Draw(CargoHold hold, float width)
    {
        var volumeFull = hold.VolumeFull;
        var weightFull = hold.WeightFull;
        Span<byte> buf = stackalloc byte[32];
        Utf8.TryWrite(buf, $"{hold.Contents.Volume} / {hold.MaxVolume} L", out var n);
        Row(UiText.Text(TextId.CargoVolume), buf[..n], width, SwatchSize, volumeFull ? AlertU32 : VolumeU32, volumeFull);
        Utf8.TryWrite(buf, $"{hold.Contents.Weight} / {hold.MaxWeight} kg", out n);
        Row(UiText.Text(TextId.CargoWeight), buf[..n], width, NeedleWidth, weightFull ? AlertU32 : WeightU32, weightFull);

        var overhang = MathF.Round(UiTheme.Scaled(NeedleOverhang));
        var bar = new Vector2(width, MathF.Round(UiTheme.Scaled(BarHeight)));
        var origin = ImGui.GetCursorScreenPos();
        var min = origin + new Vector2(0f, overhang);
        var draw = ImGui.GetWindowDrawList();
        var rounding = bar.Y * 0.5f;
        draw.AddRectFilled(min, min + bar, UiTheme.FrameU32, rounding);
        if (hold.VolumeShare > 0f)
        {
            draw.AddRectFilled(min, min + new Vector2(MathF.Round(width * MathF.Min(hold.VolumeShare, 1f)), bar.Y), volumeFull ? AlertU32 : VolumeU32, rounding);
        }

        var needle = MathF.Round(UiTheme.Scaled(NeedleWidth));
        var x = min.X + MathF.Round((width - needle) * Math.Clamp(hold.WeightShare, 0f, 1f));
        draw.AddRectFilled(new Vector2(x - 1f, origin.Y - 1f), new Vector2(x + needle + 1f, min.Y + bar.Y + overhang + 1f), 0xFF000000u); // Outline: reads on the fill.
        draw.AddRectFilled(new Vector2(x, origin.Y), new Vector2(x + needle, min.Y + bar.Y + overhang), weightFull ? AlertU32 : WeightU32);
        ImGui.Dummy(new Vector2(width, bar.Y + (2f * overhang)));
    }

    /// <summary>The mark it has on the bar, its name, and its value on the right.</summary>
    private static void Row(ReadOnlySpan<byte> label, ReadOnlySpan<byte> value, float width, float markWidth, uint mark, bool alert)
    {
        var pos = ImGui.GetCursorScreenPos();
        var size = UiTheme.Scaled(SwatchSize);
        var line = ImGui.GetTextLineHeight();
        var markSize = new Vector2(MathF.Round(UiTheme.Scaled(markWidth)), MathF.Round(size));
        var at = InteractionPrompt.Round(pos + (new Vector2(size, line) - markSize) * 0.5f);
        var draw = ImGui.GetWindowDrawList();
        var color = alert ? AlertU32 : UiTheme.TextU32;
        draw.AddRectFilled(at, at + markSize, mark, markWidth == SwatchSize ? UiTheme.Scaled(2f) : 0f);
        InteractionPrompt.AddText(draw, pos + new Vector2(size * 1.8f, 0f), color, label);
        ImGui.PushFont(UiFonts.Bold, 0f);
        InteractionPrompt.AddText(draw, pos + new Vector2(width - InteractionPrompt.TextSize(value).X, 0f), color, value);
        ImGui.PopFont();
        ImGui.Dummy(new Vector2(width, line));
    }
}
