using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Localization;
using Slowtrip.App.Vehicles;
using Slowtrip.Input;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Winching;

namespace Slowtrip.App.Gui;

/// <summary>What the player did on the winch panel this frame.</summary>
public struct WinchHudResult
{
    /// <summary>Index of the winch clicked, or -1.</summary>
    public int Picked { get; set; }

    /// <summary>A button held down.</summary>
    public WinchCommand Held { get; set; }

    /// <summary>Unhook or close, like T.</summary>
    public bool Toggled { get; set; }

    /// <summary>All, or the next one, like Shift+T.</summary>
    public bool Cycled { get; set; }

    /// <summary>Hooked vehicle whose parking brake light was clicked.</summary>
    public Vehicle? Handbrake { get; set; }
}

/// <summary>How a <see cref="WinchHud"/> panel shows.</summary>
/// <param name="Hooked">Winches of other vehicles, hooked to the driven one, instead of its own.</param>
/// <param name="CommandKeys">Y and H act on it.</param>
/// <param name="ToggleKey">T and Shift+T act on it.</param>
public readonly record struct WinchHudMode(bool Hooked, bool CommandKeys, bool ToggleKey);

/// <summary>
/// Winch panel, bottom centre, above the vehicle's. One card per winch: its name (the box selects it) and, once hooked,
/// what to do with a hooked vehicle's parking brake, how hard it is going, the pull in kN, the cable out. Under them, the
/// actions with their keys. The winches others have hooked to the driven vehicle get the same panel, orange, headed by
/// whose winch it is. Allocation-free.
/// </summary>
public static unsafe class WinchHud
{
    private const ImGuiWindowFlags PanelFlags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;

    // Unscaled.
    private const float Space = 8f;
    private const float Gap = 6f; // To the vehicle panel.
    private const float CardWidth = 300f;
    private const float CardPadding = 10f;
    private const float RowGap = 5f;
    private const float BarHeight = 9f;
    private const float LightSize = 20f;
    private const float ButtonPadding = 8f;
    private const float BlinkHz = 3f;

    internal const uint BrakeOnU32 = 0xFF3A47C0u; // The vehicle panel's parking brake red (#C0473A), ABGR.
    private const uint HookedU32 = 0xFF1A7AF2u; // Winches of others: the orange of the straps (#F27A1A).
    private const uint HookedHeadU32 = 0x331A7AF2u;
    private const uint LowU32 = 0xFF80DE4Au; // Pull, from nothing (#4ADE80)...
    private const uint MiddleU32 = 0xFF15CCFAu; // ...over half (#FACC15)...
    private const uint HighU32 = 0xFF4444EFu; // ...to the most the motor can do (#EF4444).

    /// <summary>Screen y of the panel's top, as last drawn.</summary>
    public static float Top { get; private set; }

    /// <summary>What blinks is lit now.</summary>
    internal static bool BlinkOn => (ImGui.GetTime() * BlinkHz * 2.0 % 2.0) < 1.0;

    /// <summary>Of an <see cref="ActionButton"/>, px.</summary>
    internal static float ButtonHeight => ControlsList.CapHeight() + UiTheme.Scaled(ButtonPadding);

    /// <param name="pulling">The player pulls on the cables: a hooked vehicle's parking brake blinks.</param>
    /// <param name="bottom">Screen y the panel stands on.</param>
    public static WinchHudResult Draw(ReadOnlySpan<Winch> winches, WinchPanelLogic panel, VehicleCatalog catalog, bool pulling, float bottom, in WinchHudMode mode)
    {
        var result = new WinchHudResult { Picked = -1 };
        ImGui.SetNextWindowPos(new Vector2(ImGui.GetIO().DisplaySize.X * 0.5f, bottom - UiTheme.Scaled(Gap)), ImGuiCond.Always, new Vector2(0.5f, 1f));
        ImGui.SetNextWindowBgAlpha(0.72f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(UiTheme.Scaled(Space)));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, UiTheme.Scaled(6f));
        if (ImGui.Begin(mode.Hooked ? "hooked-winch-hud"u8 : "winch-hud"u8, PanelFlags))
        {
            Top = ImGui.GetWindowPos().Y;
            var space = UiTheme.Scaled(Space);
            var origin = ImGui.GetCursorScreenPos();
            var size = new Vector2(UiTheme.Scaled(CardWidth), 0f);
            var commanded = false;
            var attached = false;
            foreach (var winch in winches)
            {
                attached |= winch.Attached;
            }

            for (var i = 0; i < winches.Length; i++)
            {
                ImGui.PushID(i);
                size.Y = Card(origin + new Vector2(i * (size.X + space), 0f), size.X, winches[i], i, panel, catalog, attached, pulling, mode.Hooked, ref result);
                ImGui.PopID();
                commanded |= winches[i].Attached && panel.IsSelected(i);
            }

            var width = (winches.Length * (size.X + space)) - space;
            ImGui.SetCursorScreenPos(origin);
            ImGui.Dummy(new Vector2(width, size.Y));
            Actions(new Vector2(origin.X, origin.Y + size.Y + space), width, winches.Length, attached, commanded, mode, ref result);
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
        return result;
    }

    /// <summary>What it is hooked to: a vehicle's name, or the kind of anchor.</summary>
    private static ReadOnlySpan<byte> TargetName(in WinchTarget target, VehicleCatalog catalog) =>
        UiText.Text(target.Vehicle is { } vehicle ? catalog.NameOf(vehicle.Definition) : UiNames.Anchor(target.Anchor));

    /// <summary>One winch, in a frame lit when it is selected; only its name while it is not hooked. Returns the card's height.</summary>
    /// <param name="tall">One of the cards has a hooked winch to show: all are as high.</param>
    private static float Card(Vector2 min, float width, Winch winch, int index, WinchPanelLogic panel, VehicleCatalog catalog, bool tall, bool pulling, bool hooked, ref WinchHudResult result)
    {
        var draw = ImGui.GetWindowDrawList();
        var padding = UiTheme.Scaled(CardPadding);
        var gap = UiTheme.Scaled(RowGap);
        var row = ImGui.GetFrameHeight();
        var line = ImGui.GetTextLineHeight();
        var bar = UiTheme.Scaled(BarHeight);
        var height = (2f * padding) + row + (tall ? row + bar + line + (3f * gap) : 0f);
        var selected = panel.IsSelected(index);
        draw.AddRectFilled(min, min + new Vector2(width, height), ImGui.GetColorU32(ImGuiCol.FrameBg, 0.55f), UiTheme.Scaled(5f));
        draw.AddRect(min, min + new Vector2(width, height), selected ? hooked ? HookedU32 : UiTheme.AccentU32 : UiTheme.BorderU32, UiTheme.Scaled(5f), ImDrawFlags.None, UiTheme.Scaled(selected ? 1.5f : 1f));

        var left = min.X + padding;
        var right = min.X + width - padding;
        var y = min.Y + padding;
        ImGui.SetCursorScreenPos(new Vector2(left, y));
        var side = winch.Vehicle.IsTrailer ? TextId.WinchTrailer : winch.Definition.Side == VehicleSide.Front ? TextId.WinchFront : TextId.WinchRear;
        if (hooked)
        {
            draw.AddRectFilled(min, new Vector2(min.X + width, y + row + (gap * 0.5f)), HookedHeadU32, UiTheme.Scaled(5f), ImDrawFlags.RoundCornersTop);
            Text(draw, new Vector2(right, y + ImGui.GetStyle().FramePadding.Y), UiText.Text(side), UiTheme.TextDimU32, alignRight: true);
            ImGui.PushFont(UiFonts.Bold, 0f);
        }

        if (UiWidgets.Checkbox(UiText.Label(hooked ? TextId.WinchFrom : side), ref selected))
        {
            result.Picked = index;
        }

        if (hooked)
        {
            ImGui.PopFont();
        }

        if (!winch.Attached)
        {
            return height;
        }

        y += row + gap;
        var textRight = right;
        if ((hooked ? winch.Vehicle : winch.Target.Vehicle) is { } vehicle)
        {
            var light = UiTheme.Scaled(LightSize);
            var lit = vehicle.HandbrakeEngaged && (!pulling || !panel.IsSelected(index) || BlinkOn);
            ImGui.SetCursorScreenPos(new Vector2(right - light, y + MathF.Round((row - light) * 0.5f)));
            if (VehicleHud.Light("##brake"u8, "P"u8, lit ? BrakeOnU32 : 0u, light, UiText.Text(TextId.WinchTargetHandbrake)))
            {
                result.Handbrake = vehicle;
            }

            textRight -= light + gap;
        }

        ImGui.SetCursorScreenPos(new Vector2(left, y));
        UiWidgets.TruncatedText(hooked ? UiText.Text(catalog.NameOf(winch.Vehicle.Definition)) : TargetName(winch.Target, catalog), textRight - left, UiTheme.TextU32);

        y += row + gap;
        EffortBar(draw, new Vector2(left, y), new Vector2(right, y + bar), winch);

        y += bar + gap;
        Span<byte> text = stackalloc byte[64];
        Text(draw, new Vector2(left, y), Load(text, winch.Load), UiTheme.TextU32, alignRight: false);
        Utf8.TryWrite(text, $"{winch.Length:F1} / {winch.Definition.CableLength:F0} m", out var length);
        var cable = Text(draw, new Vector2(right, y), text[..length], UiTheme.TextU32, alignRight: true);
        Text(draw, new Vector2(right - cable - gap, y), UiText.Text(TextId.WinchCable), UiTheme.TextDimU32, alignRight: true);
        return height;
    }

    /// <summary>A pull in kN, written into <paramref name="buffer"/>.</summary>
    internal static ReadOnlySpan<byte> Load(Span<byte> buffer, float newtons)
    {
        var load = newtons / 1000f;
        int length;
        if (load < 9.95f)
        {
            Utf8.TryWrite(buffer, $"{load:F1} kN", out length);
        }
        else
        {
            Utf8.TryWrite(buffer, $"{load:F0} kN", out length);
        }

        return buffer[..length];
    }

    /// <summary>How hard the winch is going, green to red: full when it stalls, or when the vehicle can do no more against the cable.</summary>
    private static void EffortBar(ImDrawListPtr draw, Vector2 min, Vector2 max, Winch winch)
    {
        draw.AddRectFilled(min, max, UiTheme.TrackU32);
        var share = Math.Clamp(winch.Effort, 0f, 1f);
        if (winch.Load < 1f)
        {
            return;
        }

        var middle = (min.X + max.X) * 0.5f;
        var end = MathF.Max(min.X + ((max.X - min.X) * share), min.X + UiTheme.Scaled(3f));
        draw.PushClipRect(min, new Vector2(end, max.Y), true);
        draw.AddRectFilledMultiColor(min, new Vector2(middle, max.Y), LowU32, MiddleU32, MiddleU32, LowU32);
        draw.AddRectFilledMultiColor(new Vector2(middle, min.Y), max, MiddleU32, HighU32, HighU32, MiddleU32);
        draw.PopClipRect();
    }

    /// <summary>Working the cable on the left, hooking and choosing on the right.</summary>
    private static void Actions(Vector2 at, float width, int winches, bool attached, bool commanded, in WinchHudMode mode, ref WinchHudResult result)
    {
        var gap = UiTheme.Scaled(RowGap);
        var columns = winches > 1 ? 4 : 3;
        var size = new Vector2((width - ((columns - 1) * gap)) / columns, ButtonHeight);
        var step = new Vector2(size.X + gap, 0f);
        Span<byte> keys = stackalloc byte[64];
        ActionButton("##reel-in"u8, at, size, mode.CommandKeys ? ControlsList.Key(keys, SDL_Scancode.SDL_SCANCODE_Y) : default, TextId.WinchReelIn, commanded, out var held);
        result.Held = held ? WinchCommand.ReelIn : result.Held;
        ActionButton("##pay-out"u8, at + step, size, mode.CommandKeys ? ControlsList.Key(keys, SDL_Scancode.SDL_SCANCODE_H) : default, TextId.WinchPayOut, commanded, out held);
        result.Held = held ? WinchCommand.PayOut : result.Held;
        result.Toggled = ActionButton("##toggle"u8, at + (2f * step), size, mode.ToggleKey ? ControlsList.Key(keys, SDL_Scancode.SDL_SCANCODE_T) : default, attached ? TextId.WinchDetach : TextId.WinchClose, true, out _);
        if (winches > 1)
        {
            result.Cycled = ActionButton("##cycle"u8, at + (3f * step), size, mode.ToggleKey ? ControlsList.Join(keys, "Shift"u8, "|&|"u8, SDL_Scancode.SDL_SCANCODE_T) : default, TextId.WinchNext, true, out _);
        }
    }

    /// <summary>Returns its width.</summary>
    internal static float Text(ImDrawListPtr draw, Vector2 at, ReadOnlySpan<byte> text, uint color, bool alignRight)
    {
        fixed (byte* p = text)
        {
            var width = ImGui.CalcTextSize(p, p + text.Length).X;
            draw.AddText(new Vector2(MathF.Round(alignRight ? at.X - width : at.X), MathF.Round(at.Y)), color, p, p + text.Length);
            return width;
        }
    }

    /// <summary>Button showing its key, if any, both centred; true when clicked, <paramref name="held"/> while pressed.</summary>
    internal static bool ActionButton(ReadOnlySpan<byte> id, Vector2 min, Vector2 size, ReadOnlySpan<byte> keys, TextId label, bool enabled, out bool held)
    {
        var draw = ImGui.GetWindowDrawList();
        var text = UiText.Text(label);
        var gap = keys.IsEmpty ? 0f : UiTheme.Scaled(ControlsList.LabelGap);
        var keysWidth = keys.IsEmpty ? 0f : ControlsList.Keys(draw, keys, default, draw: false);
        fixed (byte* p = text)
        {
            var textSize = ImGui.CalcTextSize(p, p + text.Length);
            ImGui.SetCursorScreenPos(min);
            ImGui.BeginDisabled(!enabled);
            var clicked = ImGui.InvisibleButton(id, size);
            held = enabled && ImGui.IsItemActive();
            var hovered = enabled && ImGui.IsItemHovered();
            ImGui.EndDisabled();
            draw.AddRectFilled(min, min + size, ImGui.GetColorU32(held ? ImGuiCol.ButtonActive : hovered ? ImGuiCol.ButtonHovered : ImGuiCol.Button, enabled ? 1f : 0.4f), UiTheme.Scaled(3f));
            var x = min.X + MathF.Round((size.X - keysWidth - gap - textSize.X) * 0.5f);
            if (!keys.IsEmpty)
            {
                ControlsList.Keys(draw, keys, new Vector2(x, min.Y + MathF.Round((size.Y - ControlsList.CapHeight()) * 0.5f)), draw: true);
            }

            draw.AddText(new Vector2(MathF.Round(x + keysWidth + gap), MathF.Round(min.Y + ((size.Y - textSize.Y) * 0.5f))), enabled ? UiTheme.TextU32 : UiTheme.TextDimU32, p, p + text.Length);
            return clicked;
        }
    }
}
