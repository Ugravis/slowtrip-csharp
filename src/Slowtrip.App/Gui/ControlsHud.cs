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

/// <summary>
/// Commands of the current context, bottom right, as wide as the dev panel. Folded by default, on one
/// row: a title whose chevron unfolds the player's commands (like the other HUD panels) and folds
/// everything back, what Esc does, and a code button that unfolds everything, dev, debug and
/// performance commands included (pressed again, it folds those). One command per line, grouped;
/// keys are drawn as key caps. Letter keys are bound by position: they are named after the keyboard
/// layout (WASD reads ZQSD on AZERTY). Contents too tall scroll under the title row. The unfolded
/// state lasts for the session only. Styled like the dev panel above it. Allocation-free.
/// </summary>
public sealed unsafe class ControlsHud
{
    private const ImGuiWindowFlags PanelFlags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav
        | ImGuiWindowFlags.NoMove;

    private const float Margin = 10f; // Same as the other overlays.
    private const float ScrollbarWidth = 6f;
    private const float KeyColumn = 100f; // Where actions start, unscaled.
    private const float HintSize = 0.85f; // Of the UI font: the title row holds it all.
    private const float HeaderGap = 8f;

    // Key cap metrics, unscaled.
    private const float CapPadding = 4f;
    private const float CapDepth = 2f; // Darker bottom edge: reads as a key.
    private const float CapGap = 2f;
    private const float LabelGap = 5f;
    private const float CapRounding = 3f;

    private const uint CapEdgeU32 = 0xFF0E0C0B;
    private const float SectionGap = 8f; // Around the rule between player and dev commands.

    private static readonly bool Mac = OperatingSystem.IsMacOS();

    private bool _player;
    private bool _dev;

    /// <param name="cursorCaptured">True while the mouse drives the view: Esc then frees it, else pauses.</param>
    /// <param name="maxHeight">Height the panel may not exceed: beyond it, the commands scroll.</param>
    /// <returns>Y of the panel's top edge, in display coordinates: panels above must stop there.</returns>
    public float Draw(ControlsContext context, bool cursorCaptured, float maxHeight)
    {
        var display = ImGui.GetIO().DisplaySize;
        var top = display.Y - Margin;
        ImGui.SetNextWindowPos(new Vector2(display.X - Margin, top), ImGuiCond.Always, new Vector2(1f, 1f));
        var width = UiTheme.Scaled(UiTheme.PanelWidth);
        ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0f), new Vector2(width, float.MaxValue));
        ImGui.SetNextWindowBgAlpha(0.8f); // Padding and rounding: the style's, as the dev panel.
        ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, UiTheme.Scaled(ScrollbarWidth));
        if (ImGui.Begin("controls-hud"u8, PanelFlags))
        {
            Header(cursorCaptured);
            if (_player || _dev)
            {
                var available = maxHeight - ImGui.GetCursorPosY() - ImGui.GetStyle().WindowPadding.Y;
                ImGui.SetNextWindowSizeConstraints(Vector2.Zero, new Vector2(float.MaxValue, MathF.Max(available, UiTheme.Scaled(80f))));
                if (ImGui.BeginChild("##commands"u8, Vector2.Zero, ImGuiChildFlags.AutoResizeY, ImGuiWindowFlags.NoNav))
                {
                    if (_player)
                    {
                        Player(context);
                    }

                    if (_dev)
                    {
                        SectionRule();
                        Dev();
                    }
                }

                ImGui.EndChild();
            }

            top = ImGui.GetWindowPos().Y;
        }

        ImGui.End();
        ImGui.PopStyleVar();
        return top;
    }

    /// <summary>One row: folding title, Esc hint, and the dev commands' button against the right edge.</summary>
    private void Header(bool cursorCaptured)
    {
        var rowY = ImGui.GetCursorPosY();
        ImGui.AlignTextToFramePadding();
        ImGui.PushFont(UiFonts.Bold, 0f);
        ImGui.SetNextItemOpen(_player);
        _player = ImGui.TreeNodeEx(UiText.Label(TextId.ControlsTitle), ImGuiTreeNodeFlags.NoTreePushOnOpen);
        _dev &= _player; // The chevron folds everything.
        ImGui.PopFont();
        var rowHeight = ImGui.GetFrameHeight();

        ImGui.SameLine(0f, UiTheme.Scaled(HeaderGap));
        ImGui.PushFont(UiFonts.Regular, UiFonts.Size * HintSize);
        var key = UiText.Text(TextId.KeyEscape);
        var label = UiText.Text(cursorCaptured ? TextId.ControlFreeMouse : TextId.ControlPause);
        ImGui.SetCursorPosY(rowY + MathF.Round((rowHeight - CapHeight()) * 0.5f));
        var origin = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        var x = Keys(list, key, origin, draw: true) + UiTheme.Scaled(LabelGap);
        fixed (byte* p = label)
        {
            var size = ImGui.CalcTextSize(p, p + label.Length);
            var at = origin + new Vector2(x, (CapHeight() - UiTheme.Scaled(CapDepth) - size.Y) * 0.5f);
            list.AddText(new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), UiTheme.TextDimU32, p, p + label.Length);
            ImGui.Dummy(new Vector2(x + size.X, CapHeight()));
        }

        ImGui.PopFont();
        DevButton(rowY);
    }

    private void DevButton(float rowY)
    {
        var style = ImGui.GetStyle();
        var icon = LucideIcons.CodeXml;
        float width;
        fixed (byte* p = icon)
        {
            width = ImGui.CalcTextSize(p, p + icon.Length).X + (2f * style.FramePadding.X);
        }

        ImGui.SameLine();
        ImGui.SetCursorPos(new Vector2(ImGui.GetWindowWidth() - style.WindowPadding.X - width, rowY));
        var active = _dev;
        if (!active)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
            ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDimU32);
        }

        ImGui.PushID("controls-dev"u8);
        if (ImGui.Button(icon))
        {
            _dev = !_dev;
            _player |= _dev; // Everything at once.
        }

        ImGui.PopID();
        if (!active)
        {
            ImGui.PopStyleColor(2);
        }

        UiWidgets.Tooltip(UiText.Text(TextId.ControlsDev));
    }

    private static void Player(ControlsContext context)
    {
        Span<byte> keys = stackalloc byte[64];
        switch (context)
        {
            case ControlsContext.Driving:
                Group(TextId.GroupDriving);
                Row(Letters(keys), TextId.ControlDrive);
                Row("↑|←|↓|→"u8); // Same action as the letters above.
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_I), TextId.ControlEngine);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_P), TextId.ControlHandbrake);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_L), TextId.ControlHeadlights);
                Group(TextId.HudDriveline);
                Row("1"u8, TextId.HudFourWheelDrive);
                Row("2"u8, TextId.HudDiffLock);
                Row("3"u8, TextId.HudLowRange);
                Group(TextId.GroupVehicle);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_R), TextId.ControlRecover);
                Row("Tab"u8, TextId.ControlVehicle);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_C), TextId.ControlExit);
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
                Group(TextId.GroupVehicle);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_E), TextId.InteractDrive);
                Group(TextId.GroupCamera);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_F), TextId.CameraFly);
                break;
            case ControlsContext.Fly:
                Group(TextId.GroupMovement);
                Row(Letters(keys), TextId.ControlMove);
                Row(Join(keys, UiText.Text(TextId.KeySpace), "|/|"u8, SDL_Scancode.SDL_SCANCODE_C), TextId.ControlUpDown);
                Row("Shift"u8, TextId.ControlBoost);
                Row(UiText.Text(TextId.KeyWheel), TextId.ControlFlySpeed);
                Group(TextId.GroupVehicle);
                Row(Key(keys, SDL_Scancode.SDL_SCANCODE_E), TextId.InteractDrive);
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
        Row(Join(keys, Mac ? "Cmd"u8 : "Ctrl"u8, "|&|"u8, SDL_Scancode.SDL_SCANCODE_R), TextId.MenuRestart);
        Row(Mac ? "Cmd|&|+|-|0"u8 : "Ctrl|&|+|-|0"u8, TextId.UiZoom);
    }

    /// <summary>Function keys: dev tools, debug views and performance.</summary>
    private static void Dev()
    {
        Group(TextId.GroupDevTools);
        Row("F2"u8, TextId.ControlDevPanel);
        Row("F6"u8, TextId.CameraMap);
        Group(TextId.GroupDebug);
        Row("F3"u8, TextId.ShowChunks);
        Row("F4"u8, TextId.ControlViewMode);
        Row("F5"u8, TextId.ContourLines);
        Row("F7"u8, TextId.ShowColliders);
        Group(TextId.GroupPerf);
        Row("F1"u8, TextId.ControlPerf);
    }

    /// <summary>Thick rule between the player's commands and the dev ones.</summary>
    private static void SectionRule()
    {
        var gap = UiTheme.Scaled(SectionGap);
        ImGui.Dummy(new Vector2(0f, gap));
        var at = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, MathF.Max(2f, MathF.Round(UiTheme.Scaled(2f))));
        ImGui.GetWindowDrawList().AddRectFilled(at, at + size, UiTheme.TextDimU32);
        ImGui.Dummy(size);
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

    private static float CapHeight() => ImGui.GetTextLineHeight() + UiTheme.Scaled(CapDepth + 1f);

    /// <summary>
    /// Lays out <paramref name="keys"/> from <paramref name="origin"/> and returns their width. Parts are
    /// separated by '|'; each is a key cap, except "/" (either) and "&amp;" (together, shown as "+").
    /// </summary>
    private static float Keys(ImDrawListPtr list, ReadOnlySpan<byte> keys, Vector2 origin, bool draw)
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
                        list.AddRectFilled(min, min + new Vector2(width, height), CapEdgeU32, rounding);
                        list.AddRectFilled(min, min + face, UiTheme.TrackU32, rounding);
                        list.AddRect(min, min + face, UiTheme.BorderU32, rounding);
                    }

                    var at = min + ((face - size) * 0.5f);
                    list.AddText(new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), cap ? UiTheme.TextU32 : UiTheme.TextDimU32, p, p + key.Length);
                }

                x += width;
            }
        }

        return x;
    }

    /// <summary>The four movement letters, then the arrows.</summary>
    private static ReadOnlySpan<byte> Movement(Span<byte> buf)
    {
        var length = Letters(buf).Length;
        var arrows = "|/|↑|←|↓|→"u8;
        arrows.CopyTo(buf[length..]);
        return Terminate(buf, length + arrows.Length);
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

    private static ReadOnlySpan<byte> Key(Span<byte> buf, SDL_Scancode key) => Terminate(buf, Append(buf, 0, key));

    /// <summary>"<paramref name="prefix"/><paramref name="separator"/>K", e.g. "Shift+F".</summary>
    private static ReadOnlySpan<byte> Join(Span<byte> buf, ReadOnlySpan<byte> prefix, ReadOnlySpan<byte> separator, SDL_Scancode key)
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
