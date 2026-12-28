using System.Numerics;
using System.Text;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Localization;
using static SDL.SDL3;

namespace Slowtrip.App.Gui;

/// <summary>Set of commands the player can use now.</summary>
public enum ControlsContext
{
    Driving,
    OnFoot,
    Fly,
    Map,
}

/// <summary>Colors of a drawn key cap, ABGR.</summary>
public readonly record struct KeyCapColors(uint Edge, uint Face, uint Border, uint Text);

/// <summary>
/// The commands themselves, one per line, grouped, keys drawn as key caps: shared by the controls HUD
/// and the menus' controls page. Letter keys are bound by position: they are named after the keyboard
/// layout (WASD reads ZQSD on AZERTY). Draws in the current window. Allocation-free.
/// </summary>
public static unsafe class ControlsList
{
    /// <summary>Between a key and its label, unscaled.</summary>
    public const float LabelGap = 5f;

    /// <summary>Darker bottom edge of a key cap, unscaled: reads as a key.</summary>
    public const float CapDepth = 2f;

    private const float KeyColumn = 100f; // Where actions start, unscaled.
    private const float CapPadding = 4f;
    private const float CapGap = 2f;
    private const float CapRounding = 3f;
    private const float SectionGap = 12f; // Above and below the rule between player and dev commands.

    private static readonly KeyCapColors CapColors = new(0xFF0E0C0B, UiTheme.TrackU32, UiTheme.BorderU32, UiTheme.TextU32);

    private static readonly bool Mac = OperatingSystem.IsMacOS();

    /// <summary>The player's commands in <paramref name="context"/>, grouped.</summary>
    public static void Player(ControlsContext context)
    {
        Span<byte> keys = stackalloc byte[64];
        switch (context)
        {
            case ControlsContext.Driving:
                Group(TextId.GroupDriving);
                Row(Letters(keys), TextId.ControlDrive);
                Row("↑|←|↓|→"u8); // Same action as the letters above.
                Row("Shift"u8, TextId.ControlDrift);
                Row("↑|↓"u8, TextId.ControlLift);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_SPACE), TextId.ControlHop);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_I), TextId.ControlEngine);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_P), TextId.ControlHandbrake);
                Row(Join(keys, "Shift"u8, "|&|"u8, SDL_Scancode.SDL_SCANCODE_P), TextId.ControlOtherHandbrake);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_U), TextId.QuickTowBar);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_L), TextId.ControlHeadlights);
                Group(TextId.HudDriveline);
                Row("1"u8, TextId.HudFourWheelDrive);
                Row("2"u8, TextId.HudDiffLock);
                Row("3"u8, TextId.HudLowRange);
                Row("4"u8, TextId.HudRearSteer);
                Row("5"u8, TextId.HudBogieTracks);
                Group(TextId.GroupTurret);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_Q), TextId.HudTurretLock);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_Q), TextId.HudWorkMode);
                Row(TurretKeys(keys), TextId.ControlSwing);
                Group(TextId.HudTipper);
                Row(UiText.Text(TextId.KeyLeftClick), TextId.ControlTipUp);
                Row(UiText.Text(TextId.KeyRightClick), TextId.ControlTipDown);
                Group(TextId.GroupWinch);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_T), TextId.ControlWinch);
                Row(Join(keys, "Shift"u8, "|&|"u8, SDL_Scancode.SDL_SCANCODE_T), TextId.ControlWinchSelect);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_Y), TextId.WinchReelIn);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_H), TextId.WinchPayOut);
                Group(TextId.GroupVehicle);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_R), TextId.ControlRecover);
                Row("Tab"u8, TextId.ControlVehicle);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_G), TextId.ControlTrailer);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_K), TextId.ControlRamps);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_J), TextId.ControlStraps);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_E), TextId.FuelPumpFill);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_E), TextId.RepairVehicle);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_E), TextId.CargoOpen);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_Q), TextId.ControlNextAction);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_C), TextId.ControlExit);
                Row(Join(keys, "Shift"u8, "|&|"u8, SDL_Scancode.SDL_SCANCODE_C), TextId.ControlToRear);
                Group(TextId.GroupCamera);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_V), TextId.ControlView);
                Row(UiText.Text(TextId.KeyWheel), TextId.ControlZoom);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_F), TextId.CameraFly);
                break;
            case ControlsContext.OnFoot:
                Group(TextId.GroupMovement);
                Row(Letters(keys), TextId.ControlWalk);
                Row("↑|←|↓|→"u8); // Same action as the letters above.
                Row("Shift"u8, TextId.ControlRun);
                Row(UiText.Text(TextId.KeySpace), TextId.ControlJump);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_C), TextId.ControlCrouch);
                Row(Join(keys, "1"u8, "|/|"u8, SDL_Scancode.SDL_SCANCODE_L), TextId.ControlFlashlight);
                Group(TextId.GroupVehicle);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_E), TextId.InteractDrive);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_E), TextId.InteractUse);
                Row("Tab"u8, TextId.ControlVehicle);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_K), TextId.ControlRamps);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_J), TextId.ControlStraps);
                Row(Join(keys, "Shift"u8, "|&|"u8, SDL_Scancode.SDL_SCANCODE_P), TextId.ControlOtherHandbrake);
                Row(Join(keys, "2"u8, "|/|"u8, SDL_Scancode.SDL_SCANCODE_U), TextId.QuickTowBar);
                Group(TextId.GroupCamera);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_F), TextId.CameraFly);
                break;
            case ControlsContext.Fly:
                Group(TextId.GroupMovement);
                Row(Letters(keys), TextId.ControlMove);
                Row(Join(keys, UiText.Text(TextId.KeySpace), "|/|"u8, SDL_Scancode.SDL_SCANCODE_C), TextId.ControlUpDown);
                Row("Shift"u8, TextId.ControlBoost);
                Row(UiText.Text(TextId.KeyWheel), TextId.ControlFlySpeed);
                Row(Join(keys, "1"u8, "|/|"u8, SDL_Scancode.SDL_SCANCODE_L), TextId.ControlFlashlight);
                Group(TextId.GroupVehicle);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_E), TextId.InteractDrive);
                Row(Join(keys, "2"u8, "|/|"u8, SDL_Scancode.SDL_SCANCODE_U), TextId.QuickTowBar);
                Group(TextId.GroupCamera);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_F), TextId.ControlDrop);
                Row(Join(keys, "Shift"u8, "|&|"u8, SDL_Scancode.SDL_SCANCODE_F), TextId.ControlBackToPlayer);
                break;
            default:
                Group(TextId.GroupCamera);
                Row(UiText.Text(TextId.KeyLeftDrag), TextId.ControlOrbit);
                Row(UiText.Text(TextId.KeyRightDrag), TextId.ControlPan);
                Row(UiText.Text(TextId.KeyWheel), TextId.ControlZoom);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_F), TextId.ControlBackToPlayer);
                break;
        }

        Group(TextId.GroupGeneral);
        if (context != ControlsContext.Map)
        {
            Row(Key(keys, SDL_Scancode.SDL_SCANCODE_X), TextId.ControlQuickMenu);
        }

        Row(Key(keys, SDL_Scancode.SDL_SCANCODE_B), TextId.BlueprintTitle);

        Row(Join(keys, Mac ? "Cmd"u8 : "Ctrl"u8, "|&|"u8, SDL_Scancode.SDL_SCANCODE_R), TextId.MenuRestart);
        Row(Mac ? "Cmd|&|+|-|0"u8 : "Ctrl|&|+|-|0"u8, TextId.UiZoom);
    }

    /// <summary>Function keys: dev tools, debug views and performance.</summary>
    public static void Dev()
    {
        Group(TextId.GroupDevTools);
        Row("F2"u8, TextId.ControlDevPanel);
        Row("F6"u8, TextId.CameraMap);
        Group(TextId.GroupDebug);
        Row("F3"u8, TextId.ShowChunks);
        Row("F4"u8, TextId.ControlViewMode);
        Row("F5"u8, TextId.ContourLines);
        Row("F7"u8, TextId.ShowColliders);
        Row("F8"u8, TextId.ShowAnchors);
        Group(TextId.GroupPerf);
        Row("F1"u8, TextId.ControlPerf);
    }

    /// <summary>Thick rule between the player's commands and the dev ones, from edge to edge of the panel.</summary>
    /// <param name="bleed">Panel padding the rule crosses on each side of the contents, in pixels.</param>
    public static void SectionRule(float bleed)
    {
        var gap = UiTheme.Scaled(SectionGap);
        ImGui.Dummy(new Vector2(0f, gap));
        var at = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, MathF.Max(2f, MathF.Round(UiTheme.Scaled(2f))));
        var list = ImGui.GetWindowDrawList();
        var window = ImGui.GetWindowPos();
        var left = window.X - bleed;
        var right = window.X + ImGui.GetWindowWidth() + bleed;
        // Wider than the scrolling child: clipped to its height only.
        list.PushClipRect(new Vector2(left, window.Y), new Vector2(right, window.Y + ImGui.GetWindowHeight()), false);
        list.AddRectFilled(new Vector2(left, at.Y), new Vector2(right, at.Y + size.Y), UiTheme.GuideU32);
        list.PopClipRect();
        ImGui.Dummy(size);
        ImGui.Dummy(new Vector2(0f, gap));
    }

    /// <summary>Category title, ruled so that categories stand apart.</summary>
    private static void Group(TextId title)
    {
        ImGui.Spacing();
        ImGui.PushFont(UiFonts.Bold, 0f);
        ImGui.PushStyleColor(ImGuiCol.Separator, UiTheme.GuideU32);
        ImGui.SeparatorText(UiText.Text(title));
        ImGui.PopStyleColor();
        ImGui.PopFont();
    }

    /// <summary>One command per line: its keys, then its action, wrapped if too long.</summary>
    private static void Row(ReadOnlySpan<byte> keys, TextId? action = null)
    {
        var start = ImGui.GetCursorPos();
        var height = CapHeight();
        var width = Keys(ImGui.GetWindowDrawList(), keys, ImGui.GetCursorScreenPos(), draw: true);
        ImGui.Dummy(new Vector2(width, height));
        if (action is not { } named)
        {
            return;
        }

        ImGui.SameLine();
        var x = start.X + MathF.Max(UiTheme.Scaled(KeyColumn), width + UiTheme.Scaled(LabelGap));
        ImGui.SetCursorPos(new Vector2(x, start.Y + MathF.Round((height - ImGui.GetTextLineHeight() - UiTheme.Scaled(CapDepth)) * 0.5f)));

        var label = Label(named);
        ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDimU32);
        ImGui.PushTextWrapPos(0f);
        fixed (byte* p = label)
        {
            ImGui.TextUnformatted(p, p + label.Length);
        }

        ImGui.PopTextWrapPos();
        ImGui.PopStyleColor();
    }

    /// <summary>Action name; locale strings carrying their key, "(F4)", lose it.</summary>
    private static ReadOnlySpan<byte> Label(TextId action)
    {
        var text = UiText.Text(action);
        var hint = text.IndexOf(" ("u8);
        return hint < 0 ? text : text[..hint];
    }

    /// <summary>Height of a key cap in the current font, bottom edge included.</summary>
    public static float CapHeight() => ImGui.GetTextLineHeight() + UiTheme.Scaled(CapDepth + 1f);

    /// <summary>
    /// Lays out <paramref name="keys"/> from <paramref name="origin"/> and returns their width. Parts are
    /// separated by '|'; each is a key cap, except "/" (either) and "&amp;" (together, shown as "+").
    /// </summary>
    public static float Keys(ImDrawListPtr list, ReadOnlySpan<byte> keys, Vector2 origin, bool draw) => Keys(list, keys, origin, draw, CapColors);

    /// <inheritdoc cref="Keys(ImDrawListPtr, ReadOnlySpan{byte}, Vector2, bool)"/>
    public static float Keys(ImDrawListPtr list, ReadOnlySpan<byte> keys, Vector2 origin, bool draw, in KeyCapColors colors)
    {
        var x = 0f;
        var height = CapHeight();
        var depth = UiTheme.Scaled(CapDepth);
        var rounding = UiTheme.Scaled(CapRounding);
        foreach (var range in keys.Split((byte)'|'))
        {
            var key = keys[range];
            var cap = !key.SequenceEqual("/"u8) && !key.SequenceEqual("&"u8);
            if (key.SequenceEqual("&"u8))
            {
                key = "+"u8;
            }

            fixed (byte* p = key)
            {
                var size = ImGui.CalcTextSize(p, p + key.Length);
                var width = cap ? MathF.Max(MathF.Round(size.X + (2f * UiTheme.Scaled(CapPadding))), height - depth) : size.X;
                x += x > 0f ? UiTheme.Scaled(CapGap) : 0f;
                if (draw)
                {
                    var min = new Vector2(MathF.Round(origin.X + x), MathF.Round(origin.Y));
                    var face = new Vector2(width, height - depth);
                    if (cap)
                    {
                        list.AddRectFilled(min, min + new Vector2(width, height), colors.Edge, rounding);
                        list.AddRectFilled(min, min + face, colors.Face, rounding);
                        list.AddRect(min, min + face, colors.Border, rounding);
                    }

                    var at = min + ((face - size) * 0.5f);
                    list.AddText(new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), cap ? colors.Text : UiTheme.TextDimU32, p, p + key.Length);
                }

                x += width;
            }
        }

        return x;
    }

    private static ReadOnlySpan<byte> Letters(Span<byte> buf)
    {
        var length = Append(buf, 0, SDL_Scancode.SDL_SCANCODE_W);
        buf[length++] = (byte)'|';
        length = Append(buf, length, SDL_Scancode.SDL_SCANCODE_A);
        buf[length++] = (byte)'|';
        length = Append(buf, length, SDL_Scancode.SDL_SCANCODE_S);
        buf[length++] = (byte)'|';
        return Terminate(buf, Append(buf, length, SDL_Scancode.SDL_SCANCODE_D));
    }

    private static ReadOnlySpan<byte> TurretKeys(Span<byte> buf)
    {
        var length = Append(buf, 0, SDL_Scancode.SDL_SCANCODE_A);
        buf[length++] = (byte)'|';
        return Terminate(buf, Append(buf, length, SDL_Scancode.SDL_SCANCODE_D));
    }

    internal static ReadOnlySpan<byte> Key(Span<byte> buf, SDL_Scancode key) => Terminate(buf, Append(buf, 0, key));

    /// <summary>"<paramref name="prefix"/><paramref name="separator"/>K", e.g. "Shift+F".</summary>
    internal static ReadOnlySpan<byte> Join(Span<byte> buf, ReadOnlySpan<byte> prefix, ReadOnlySpan<byte> separator, SDL_Scancode key)
    {
        prefix.CopyTo(buf);
        separator.CopyTo(buf[prefix.Length..]);
        return Terminate(buf, Append(buf, prefix.Length + separator.Length, key));
    }

    /// <summary>Appends the upper-case character the current layout puts on <paramref name="key"/>; returns the new length.</summary>
    private static int Append(Span<byte> buf, int length, SDL_Scancode key)
    {
        var code = (uint)SDL_GetKeyFromScancode(key, SDL_Keymod.SDL_KMOD_NONE, false);
        return Rune.TryCreate(code, out var rune) ? length + Rune.ToUpperInvariant(rune).EncodeToUtf8(buf[length..]) : length;
    }

    /// <summary>ImGui reads up to the null terminator.</summary>
    private static ReadOnlySpan<byte> Terminate(Span<byte> buf, int length)
    {
        buf[length] = 0;
        return buf[..length];
    }
}
