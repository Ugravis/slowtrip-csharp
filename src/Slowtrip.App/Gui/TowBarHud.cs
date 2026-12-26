using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Localization;
using Slowtrip.App.Vehicles;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Towing;

namespace Slowtrip.App.Gui;

/// <summary>What the player clicked on the tow bar panel this frame.</summary>
[Flags]
public enum TowBarHudActions
{
    None = 0,

    /// <summary>Takes the bar away, or gives up choosing where it goes, like U.</summary>
    Close = 1,

    /// <summary>The parking brake of the other vehicle.</summary>
    Handbrake = 2,
}

/// <summary>
/// Tow bar panel, bottom centre, like the winches': while choosing, what to do and how many points there are; once fitted, the other vehicle with its parking
/// brake, the weight pulled, the force on the bar and its length. Allocation-free.
/// </summary>
public static unsafe class TowBarHud
{
    private const ImGuiWindowFlags PanelFlags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;

    // Unscaled.
    private const float Space = 8f;
    private const float Gap = 6f; // To the panel under it.
    private const float Width = 300f;
    private const float RowGap = 5f;
    private const float LightSize = 20f;

    /// <summary>Screen y of the panel's top, as last drawn.</summary>
    public static float Top { get; private set; }

    /// <param name="bar">Null while choosing where it goes.</param>
    /// <param name="other">The vehicle at the other end of the bar; null while choosing.</param>
    /// <param name="points">While choosing: how many are offered.</param>
    /// <param name="pulling">The driver asks to move: the parking brake of the other vehicle blinks.</param>
    /// <param name="bottom">Screen y the panel stands on.</param>
    public static TowBarHudActions Draw(TowBar? bar, Vehicle? other, int points, bool pulling, VehicleCatalog catalog, float bottom)
    {
        var actions = TowBarHudActions.None;
        ImGui.SetNextWindowPos(new Vector2(ImGui.GetIO().DisplaySize.X * 0.5f, bottom - UiTheme.Scaled(Gap)), ImGuiCond.Always, new Vector2(0.5f, 1f));
        ImGui.SetNextWindowBgAlpha(0.72f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(UiTheme.Scaled(Space)));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, UiTheme.Scaled(6f));
        if (ImGui.Begin("tow-bar-hud"u8, PanelFlags))
        {
            Top = ImGui.GetWindowPos().Y;
            var draw = ImGui.GetWindowDrawList();
            var origin = ImGui.GetCursorScreenPos();
            var gap = UiTheme.Scaled(RowGap);
            var line = ImGui.GetTextLineHeight();
            var row = ImGui.GetFrameHeight();
            Span<byte> hint = stackalloc byte[128];
            hint = Hint(hint, bar != null, points);
            var advice = bar == null && points == 0 ? UiText.Text(TextId.TowBarMoveCloser) : default;
            var width = MathF.Max(UiTheme.Scaled(Width), MathF.Max(TextWidth(hint), TextWidth(advice)));
            var right = origin.X + width;
            var y = origin.Y;
            var icon = WinchHud.Text(draw, new Vector2(origin.X, y), LucideIcons.Triangle, UiTheme.TextU32, alignRight: false);
            ImGui.PushFont(UiFonts.Bold, 0f);
            WinchHud.Text(draw, new Vector2(origin.X + icon + gap, y), UiText.Text(TextId.QuickTowBar), UiTheme.TextU32, alignRight: false);
            ImGui.PopFont();
            y += line + gap;
            if (bar != null && other != null)
            {
                var light = UiTheme.Scaled(LightSize);
                var lit = other.HandbrakeEngaged && (!pulling || WinchHud.BlinkOn);
                ImGui.SetCursorScreenPos(new Vector2(right - light, y + MathF.Round((row - light) * 0.5f)));
                if (VehicleHud.Light("##brake"u8, "P"u8, lit ? WinchHud.BrakeOnU32 : 0u, light, UiText.Text(TextId.TowBarHandbrake)))
                {
                    actions |= TowBarHudActions.Handbrake;
                }

                ImGui.SetCursorScreenPos(new Vector2(origin.X, y + MathF.Round((row - line) * 0.5f)));
                UiWidgets.TruncatedText(UiText.Text(catalog.NameOf(other.Definition)), width - light - gap, UiTheme.TextU32);
                y += row + gap;
                Span<byte> text = stackalloc byte[64];
                Utf8.TryWrite(text, $"{bar.Towed.TotalMass / 1000f:F1} t", out var weight);
                WinchHud.Text(draw, new Vector2(origin.X, y), UiText.Text(TextId.TrailerWeight), UiTheme.TextDimU32, alignRight: false);
                WinchHud.Text(draw, new Vector2(right, y), text[..weight], UiTheme.TextU32, alignRight: true);
                y += line + gap;
                WinchHud.Text(draw, new Vector2(origin.X, y), WinchHud.Load(text, bar.Load), UiTheme.TextU32, alignRight: false);
                Utf8.TryWrite(text, $"{bar.Fit.Length:F1} m", out var length);
                WinchHud.Text(draw, new Vector2(right, y), text[..length], UiTheme.TextU32, alignRight: true);
            }
            else
            {
                WinchHud.Text(draw, new Vector2(origin.X, y), hint, UiTheme.TextDimU32, alignRight: false);
                if (!advice.IsEmpty)
                {
                    y += line + gap;
                    WinchHud.Text(draw, new Vector2(origin.X, y), advice, UiTheme.TextDimU32, alignRight: false);
                }
            }

            y += line + UiTheme.Scaled(Space);
            var size = new Vector2(width, WinchHud.ButtonHeight);
            Span<byte> key = stackalloc byte[8];
            if (WinchHud.ActionButton("##close"u8, new Vector2(origin.X, y), size, ControlsList.Key(key, SDL_Scancode.SDL_SCANCODE_U), bar != null ? TextId.WinchDetach : TextId.WinchClose, true, out _))
            {
                actions |= TowBarHudActions.Close;
            }

            // Reserves the panel, so the window fits it.
            ImGui.SetCursorScreenPos(origin);
            ImGui.Dummy(new Vector2(width, y + size.Y - origin.Y));
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
        return actions;
    }

    /// <summary>While choosing: how many points there are, or between which distances one is looked for.</summary>
    private static Span<byte> Hint(Span<byte> buffer, bool fitted, int points)
    {
        var length = 0;
        if (!fitted && points > 0)
        {
            Utf8.TryWrite(buffer, $"{UiText.Text(TextId.TowBarChoose)} ({points})", out length);
        }
        else if (!fitted)
        {
            Utf8.TryWrite(buffer, $"{UiText.Text(TextId.TowBarNone)} {TowBarFit.MinLength:0.#}-{TowBarFit.MaxLength:0.#} m :", out length);
        }

        return buffer[..length];
    }

    private static float TextWidth(ReadOnlySpan<byte> text)
    {
        fixed (byte* p = text)
        {
            return text.IsEmpty ? 0f : ImGui.CalcTextSize(p, p + text.Length).X;
        }
    }
}
