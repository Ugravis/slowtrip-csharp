using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>
/// Driving HUD, bottom centre, one compact row: vehicle name | mass, and with its trailer or the vehicle on its tow bar | speed | engine, parking-brake
/// and headlight lights, blueprint button; the first two blink when the driver asks to move but they forbid it, and stay red if the vehicle is strapped. Every
/// element is centred on the same line, with the same space between neighbours. The lights are
/// buttons, like their keys. Allocation-free.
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
    private static readonly uint HeadlightsOnU32 = Rgb(0xE0A91E); // Amber-yellow, like a dashboard telltale.
    private static readonly uint LightOffU32 = Rgb(0x6A707C);
    private static readonly uint WhiteU32 = Rgb(0xFFFFFF);

    /// <summary>Screen y of the panel's top edge, as last drawn: others stack above it.</summary>
    public static float Top { get; private set; }

    /// <returns>The lights clicked this frame, to apply like their keys.</returns>
    public static VehicleHudActions Draw(Vehicle vehicle, ReadOnlySpan<byte> name)
    {
        var actions = VehicleHudActions.None;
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
            Span<byte> mass = stackalloc byte[48];
            Span<byte> speed = stackalloc byte[16];
            var bike = vehicle.IsCycle;
            var massLength = 0;
            if (bike)
            {
                System.Text.Unicode.Utf8.TryWrite(mass, $"{vehicle.Definition.Mass:0.#} kg", out massLength);
            }
            else
            {
                System.Text.Unicode.Utf8.TryWrite(mass, $"{vehicle.Mass / 1000f:F1} t", out massLength);
            }

            var onBar = vehicle.TowBar is { } bar && bar.Tow == vehicle ? bar.Towed.TotalMass : 0f;
            if (vehicle.Trailer != null || onBar > 0f)
            {
                System.Text.Unicode.Utf8.TryWrite(mass, $"{vehicle.Mass / 1000f:F1} t · {UiText.Text(TextId.HudTotalMass)} {(vehicle.TotalMass + onBar) / 1000f:F1} t", out massLength);
            }

            var kmh = MathF.Round(MathF.Abs(vehicle.ForwardSpeed) * 3.6f);
            System.Text.Unicode.Utf8.TryWrite(speed, $"{kmh:F0} km/h", out var speedLength);
            var speedText = speed[..speedLength];

            var nameWidth = TextWidth(name);
            var massWidth = TextWidth(mass[..massLength]);
            var speedWidth = TextWidth(speedText);
            var lights = vehicle.Definition.HasEngine ? 4f : 3f;
            var width = nameWidth + massWidth + speedWidth + (lights * chip) + (3f * gap) + ((lights - 1f) * space);

            // Lights blink while the driver asks to move but the engine is off or the handbrake on; steady red when nothing can be done about it, strapped.
            var asking = vehicle.Controls.Drive != 0f;
            var blinkOn = vehicle.StrappedTo != null || (ImGui.GetTime() * BlinkHz * 2.0 % 2.0) < 1.0;
            var engineFill = vehicle.EngineRunning ? EngineOnU32
                : vehicle.Cranking ? (IgnitionFlicker.Level(vehicle) < 0.5f ? 0u : vehicle.EngineBroken ? HandbrakeOnU32 : EngineOnU32)
                : asking && blinkOn ? HandbrakeOnU32 : 0u; // Blinks red while off.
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
            if (!vehicle.Definition.HasEngine)
            {
                x -= chip + space;
            }
            else
            {
                ImGui.SetCursorScreenPos(new Vector2(x, lightY));
                actions |= Light("##hud-engine"u8, LucideIcons.Engine, engineFill, chip, UiText.Text(TextId.HudEngine)) ? VehicleHudActions.Engine : 0;
            }

            ImGui.SetCursorScreenPos(new Vector2(x + chip + space, lightY));
            actions |= Light("##hud-handbrake"u8, "P"u8, handbrakeLit ? HandbrakeOnU32 : 0u, chip, UiText.Text(TextId.HudHandbrake)) ? VehicleHudActions.Handbrake : 0;
            ImGui.SetCursorScreenPos(new Vector2(x + (2f * (chip + space)), lightY));
            actions |= Light("##hud-headlights"u8, "L"u8, vehicle.HeadlightsOn ? HeadlightsOnU32 : 0u, chip, UiText.Text(TextId.HudHeadlights)) ? VehicleHudActions.Headlights : 0;

            ImGui.SetCursorScreenPos(new Vector2(x + (3f * (chip + space)), lightY));
            actions |= Light("##hud-blueprints"u8, LucideIcons.DraftingCompass, 0u, chip, UiText.Text(TextId.BlueprintOpenHint)) ? VehicleHudActions.Blueprints : 0;

            // Reserves the row, so the window fits it.
            ImGui.SetCursorScreenPos(origin);
            ImGui.Dummy(new Vector2(width, height));
            Top = ImGui.GetWindowPos().Y;
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
        return actions;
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

    /// <summary>
    /// Rounded square button with an icon (Lucide) or a letter (bold): filled with <paramref name="fill"/>
    /// when lit, outlined when 0. Returns true when clicked.
    /// </summary>
    internal static bool Light(ReadOnlySpan<byte> id, ReadOnlySpan<byte> icon, uint fill, float size, ReadOnlySpan<byte> tooltip)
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
        var letter = rune.Value < 0x80;
        if (letter)
        {
            ImGui.PushFont(UiFonts.Bold, 0f);
        }

        var glyph = new ImFontGlyphPtr(ImGui.GetFontBaked().FindGlyph((uint)rune.Value));
        var glyphCenter = new Vector2((glyph.X0 + glyph.X1) * 0.5f, (glyph.Y0 + glyph.Y1) * 0.5f);
        fixed (byte* text = icon)
        {
            var at = p + new Vector2(size * 0.5f) - glyphCenter;
            var color = fill != 0u ? WhiteU32 : LightOffU32;
            var pos = new Vector2(MathF.Round(at.X), MathF.Round(at.Y));
            draw.AddText(pos, color, text, text + icon.Length);
            if (letter)
            {
                // Heavier than the SemiBold face: drawn again, a pixel or so to the right.
                draw.AddText(pos + new Vector2(MathF.Max(1f, MathF.Round(size * 0.05f)), 0f), color, text, text + icon.Length);
            }
        }

        if (letter)
        {
            ImGui.PopFont();
        }

        var clicked = ImGui.InvisibleButton(id, new Vector2(size));
        if (ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }

        UiWidgets.Tooltip(tooltip);
        return clicked;
    }

    private static uint Rgb(uint rgb) => 0xFF000000u | ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | ((rgb >> 16) & 0xFF);
}

/// <summary>HUD lights clicked in a frame.</summary>
[Flags]
public enum VehicleHudActions
{
    None = 0,
    Engine = 1,
    Handbrake = 2,
    Headlights = 4,
    Blueprints = 8,
}
