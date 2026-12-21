using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>
/// Driving HUD, bottom centre, one compact row: vehicle name | mass | speed | engine and
/// parking-brake lights, which blink when the driver asks to move but they forbid it. Every
/// element is centred on the same line, with the same space between neighbours. Allocation-free.
/// </summary>
public static unsafe class VehicleHud
{
    private const ImGuiWindowFlags PanelFlags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;

    private const float BottomMargin = 10f; // Same as the other overlays.
    private const float Chip = 20f; // Light size, unscaled.
    private const float Space = 7f; // Every visible space, unscaled: padding, text to divider, light to light.
    private const float BlinkHz = 3f;

    private static readonly uint EngineOnU32 = Rgb(0x3B6FD8);
    private static readonly uint HandbrakeOnU32 = Rgb(0xC0473A);
    private static readonly uint LightOffU32 = Rgb(0x6A707C);
    private static readonly uint WhiteU32 = Rgb(0xFFFFFF);

    public static void Draw(Vehicle vehicle, ReadOnlySpan<byte> name)
    {
        var display = ImGui.GetIO().DisplaySize;
        ImGui.SetNextWindowPos(new Vector2(display.X * 0.5f, display.Y - BottomMargin), ImGuiCond.Always, new Vector2(0.5f, 1f));
        ImGui.SetNextWindowBgAlpha(0.72f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(UiTheme.Scaled(Space)));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, UiTheme.Scaled(6f));
        if (ImGui.Begin("vehicle-hud"u8, PanelFlags))
        {
            var chip = UiTheme.Scaled(Chip);
            var space = UiTheme.Scaled(Space);
            var gap = 2f * space; // Between grouped elements, a divider in the middle.
            var height = MathF.Max(chip, ImGui.GetTextLineHeight());
            Span<byte> mass = stackalloc byte[16];
            Span<byte> speed = stackalloc byte[16];
            System.Text.Unicode.Utf8.TryWrite(mass, $"{vehicle.Definition.Mass / 1000f:F1} t", out var massLength);
            var kmh = MathF.Round(MathF.Abs(vehicle.ForwardSpeed) * 3.6f);
            System.Text.Unicode.Utf8.TryWrite(speed, $"{kmh:F0} km/h", out var speedLength);
            var speedText = speed[..speedLength];

            var nameWidth = TextWidth(name);
            var massWidth = TextWidth(mass[..massLength]);
            var speedWidth = TextWidth(speedText);
            var width = nameWidth + massWidth + speedWidth + (2f * chip) + (3f * gap) + space;

            // Lights blink while the driver asks to move but the engine is off or the handbrake on.
            var asking = vehicle.Controls.Drive != 0f;
            var blinkOn = (ImGui.GetTime() * BlinkHz * 2.0 % 2.0) < 1.0;
            var engineLit = vehicle.EngineRunning || (asking && blinkOn);
            var handbrakeLit = vehicle.HandbrakeEngaged && (!asking || blinkOn);

            var origin = ImGui.GetCursorScreenPos();
            var draw = ImGui.GetWindowDrawList();
            var x = origin.X;
            x = Text(draw, name, x, origin.Y, height, nameWidth) + gap;
            Divider(draw, x - (gap * 0.5f), origin.Y, height);
            x = Text(draw, mass[..massLength], x, origin.Y, height, massWidth) + gap;
            Divider(draw, x - (gap * 0.5f), origin.Y, height);
            x = Text(draw, speedText, x, origin.Y, height, speedWidth) + gap;
            Divider(draw, x - (gap * 0.5f), origin.Y, height);

            var lightY = origin.Y + ((height - chip) * 0.5f);
            ImGui.SetCursorScreenPos(new Vector2(x, lightY));
            Light(LucideIcons.Engine, engineLit ? EngineOnU32 : 0u, chip, UiText.Text(TextId.HudEngine));
            ImGui.SetCursorScreenPos(new Vector2(x + chip + space, lightY));
            Light(LucideIcons.CircleLetterP, handbrakeLit ? HandbrakeOnU32 : 0u, chip, UiText.Text(TextId.HudHandbrake));

            // Reserves the row, so the window fits it.
            ImGui.SetCursorScreenPos(origin);
            ImGui.Dummy(new Vector2(width, height));
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
    }

    private static float TextWidth(ReadOnlySpan<byte> text)
    {
        fixed (byte* p = text)
        {
            return ImGui.CalcTextSize(p, p + text.Length).X;
        }
    }

    /// <summary>Draws <paramref name="text"/> centred on the row; returns the x after <paramref name="width"/> (or the text, if wider).</summary>
    private static float Text(ImDrawListPtr draw, ReadOnlySpan<byte> text, float x, float top, float height, float width)
    {
        fixed (byte* p = text)
        {
            var size = ImGui.CalcTextSize(p, p + text.Length);
            draw.AddText(new Vector2(x, top + ((height - size.Y) * 0.5f)), ImGui.GetColorU32(ImGuiCol.Text), p, p + text.Length);
            return x + MathF.Max(width, size.X);
        }
    }

    /// <summary>Thin vertical rule at <paramref name="x"/>.</summary>
    private static void Divider(ImDrawListPtr draw, float x, float top, float height)
    {
        var inset = height * 0.2f;
        draw.AddLine(new Vector2(x, top + inset), new Vector2(x, top + height - inset), UiTheme.BorderU32, 1f);
    }

    /// <summary>Rounded square with an icon: filled with <paramref name="fill"/> when lit, outlined when 0.</summary>
    private static void Light(ReadOnlySpan<byte> icon, uint fill, float size, ReadOnlySpan<byte> tooltip)
    {
        var p = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        var max = p + new Vector2(size);
        var rounding = size * 0.22f;
        if (fill != 0u)
        {
            draw.AddRectFilled(p, max, fill, rounding);
        }
        else
        {
            draw.AddRect(p, max, LightOffU32, rounding, ImDrawFlags.None, 1.5f);
        }

        // Centred on the glyph's own bounds: the font's line box and glyph offset would shift it.
        System.Text.Rune.DecodeFromUtf8(icon, out var rune, out _);
        var glyph = new ImFontGlyphPtr(ImGui.GetFontBaked().FindGlyph((uint)rune.Value));
        var glyphCenter = new Vector2((glyph.X0 + glyph.X1) * 0.5f, (glyph.Y0 + glyph.Y1) * 0.5f);
        fixed (byte* text = icon)
        {
            var at = p + new Vector2(size * 0.5f) - glyphCenter;
            draw.AddText(new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), fill != 0u ? WhiteU32 : LightOffU32, text, text + icon.Length);
        }

        ImGui.Dummy(new Vector2(size));
        UiWidgets.Tooltip(tooltip);
    }

    private static uint Rgb(uint rgb) => 0xFF000000u | ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | ((rgb >> 16) & 0xFF);
}
