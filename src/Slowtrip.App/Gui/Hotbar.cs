using System.Numerics;
using System.Text;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Localization;

namespace Slowtrip.App.Gui;

/// <summary>
/// What someone on foot or flying has at hand, bottom centre: per item, its icon and the top-row digit that takes it, in a thin
/// frame, brighter around the one held. With the cursor free, a click does the same. To add an item, add its
/// <see cref="QuickAction"/> to <see cref="Items"/>. Allocation-free.
/// </summary>
public static unsafe class Hotbar
{
    private const ImGuiWindowFlags BarFlags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;

    // Unscaled.
    private const float BottomMargin = 14f;
    private const float Padding = 6f; // Around the slots, and between them.
    private const float BarRounding = 4f;
    private const float BarAlpha = 0.35f; // Light, but white reads on it over light ground.
    private const float SlotSize = 40f;
    private const float IconSize = 20f;
    private const float DigitSize = 11f;
    private const float DigitInset = 4f;
    private const float Rounding = 2f;
    private const float FrameWidth = 1f;

    // ABGR.
    private const uint HeldU32 = 0xFFFFFFFF;
    private const uint IdleU32 = 0xB8FFFFFF;
    private const uint IdleFrameU32 = 0x50FFFFFF;
    private const uint HeldFillU32 = 0x30FFFFFF;

    /// <summary>In digit order: the first one is on 1. Nine at most.</summary>
    private static readonly QuickAction[] Items = [QuickAction.Flashlight, QuickAction.TowBar];

    /// <summary>Screen y of the bar's top edge, as last drawn: others stack above it.</summary>
    public static float Top { get; private set; }

    /// <summary>The item a top-row digit takes, by position; null for none.</summary>
    public static QuickAction? ItemOn(SDL_Scancode key)
    {
        var index = key - SDL_Scancode.SDL_SCANCODE_1;
        return index >= 0 && index < Items.Length ? Items[index] : null;
    }

    /// <param name="held">The one in hand; null for none.</param>
    /// <returns>The item clicked this frame, to run like its key; null for none.</returns>
    public static QuickAction? Draw(QuickAction? held)
    {
        QuickAction? clicked = null;
        var display = ImGui.GetIO().DisplaySize;
        ImGui.SetNextWindowPos(new Vector2(display.X * 0.5f, display.Y - UiTheme.Scaled(BottomMargin)), ImGuiCond.Always, new Vector2(0.5f, 1f));
        ImGui.SetNextWindowBgAlpha(BarAlpha);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(UiTheme.Scaled(Padding)));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, UiTheme.Scaled(BarRounding));
        if (ImGui.Begin("hotbar"u8, BarFlags))
        {
            Top = ImGui.GetWindowPos().Y;
            var draw = ImGui.GetWindowDrawList();
            var size = new Vector2(UiTheme.Scaled(SlotSize));
            for (var i = 0; i < Items.Length; i++)
            {
                if (i > 0)
                {
                    ImGui.SameLine(0f, UiTheme.Scaled(Padding));
                }

                var item = Items[i];
                var min = ImGui.GetCursorScreenPos();
                ImGui.PushID(i);
                if (ImGui.InvisibleButton("##slot"u8, size))
                {
                    clicked = item;
                }

                ImGui.PopID();
                var hovered = ImGui.IsItemHovered();
                if (hovered)
                {
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                }

                UiWidgets.Tooltip(UiText.Text(QuickActions.Label(item, item == held)));
                var color = item == held || hovered ? HeldU32 : IdleU32;
                if (item == held)
                {
                    draw.AddRectFilled(min, min + size, HeldFillU32, UiTheme.Scaled(Rounding));
                }

                draw.AddRect(min, min + size, item == held ? HeldU32 : IdleFrameU32, UiTheme.Scaled(Rounding), ImDrawFlags.None, UiTheme.Scaled(FrameWidth));

                ImGui.PushFont(UiFonts.Regular, IconSize);
                Icon(draw, min + (size * 0.5f), QuickActions.Icon(item), color);
                ImGui.PopFont();

                ReadOnlySpan<byte> digit = [(byte)('1' + i)];
                ImGui.PushFont(UiFonts.Bold, DigitSize);
                InteractionPrompt.AddText(draw, InteractionPrompt.Round(min + new Vector2(UiTheme.Scaled(DigitInset), UiTheme.Scaled(DigitInset * 0.5f))), color, digit);
                ImGui.PopFont();
            }
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
        return clicked;
    }

    /// <summary>Centred on the glyph's own bounds: the font's line box and glyph offset would shift it.</summary>
    private static void Icon(ImDrawListPtr draw, Vector2 center, ReadOnlySpan<byte> icon, uint color)
    {
        Rune.DecodeFromUtf8(icon, out var rune, out _);
        var glyph = new ImFontGlyphPtr(ImGui.GetFontBaked().FindGlyph((uint)rune.Value));
        InteractionPrompt.AddText(draw, InteractionPrompt.Round(center - new Vector2((glyph.X0 + glyph.X1) * 0.5f, (glyph.Y0 + glyph.Y1) * 0.5f)), color, icon);
    }
}
