using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;

namespace Slowtrip.App.Gui;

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
    private const float HintSize = 0.85f; // Of the UI font: the title row holds it all.
    private const float HeaderGap = 8f;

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
                        ControlsList.Player(context);
                    }

                    if (_dev)
                    {
                        ControlsList.SectionRule(ImGui.GetStyle().WindowPadding.X);
                        ControlsList.Dev();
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
        ImGui.SetCursorPosY(rowY + MathF.Round((rowHeight - ControlsList.CapHeight()) * 0.5f));
        var origin = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        var x = ControlsList.Keys(list, key, origin, draw: true) + UiTheme.Scaled(ControlsList.LabelGap);
        fixed (byte* p = label)
        {
            var size = ImGui.CalcTextSize(p, p + label.Length);
            var at = origin + new Vector2(x, (ControlsList.CapHeight() - UiTheme.Scaled(ControlsList.CapDepth) - size.Y) * 0.5f);
            list.AddText(new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), UiTheme.TextDimU32, p, p + label.Length);
            ImGui.Dummy(new Vector2(x + size.X, ControlsList.CapHeight()));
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
}
