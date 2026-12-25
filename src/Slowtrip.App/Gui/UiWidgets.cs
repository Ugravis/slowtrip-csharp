using System.Globalization;
using System.Numerics;
using Hexa.NET.ImGui;

namespace Slowtrip.App.Gui;

/// <summary>What a slider did this frame.</summary>
[Flags]
public enum SliderResult
{
    None = 0,

    /// <summary>The value changed this frame.</summary>
    Changed = 1,

    /// <summary>An edit ended: drag released or typed value validated after a change.</summary>
    Committed = 2,
}

/// <summary>
/// Themed widgets on top of ImGui (see <see cref="UiTheme"/>): labelled rows whose values line up on
/// one column, thin sliders with an editable value box, segmented buttons, sections with a guide line.
/// UI thread only. Allocation-free.
/// </summary>
public static unsafe class UiWidgets
{
    private const int MaxSectionDepth = 8;

    private static readonly Vector2[] SectionStarts = new Vector2[MaxSectionDepth];
    private static int _sectionDepth;
    private static float _segmentWidth;
    private static bool _dragEdited;
    private static uint _editingId;
    private static bool _focusEditing;

    /// <summary>Panel title, centered, with a collapse arrow. Returns true while the panel is open.</summary>
    public static bool PanelHeader(ReadOnlySpan<byte> title, ref bool collapsed)
    {
        var pos = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight());
        if (ImGui.InvisibleButton("##panel-header"u8, size))
        {
            collapsed = !collapsed;
        }

        var drawList = ImGui.GetWindowDrawList();
        var color = ImGui.IsItemHovered() ? UiTheme.TextU32 : UiTheme.TextDimU32;
        Arrow(drawList, pos + new Vector2(ImGui.GetFontSize() * 0.5f, size.Y * 0.5f), !collapsed, color);

        ImGui.PushFont(UiFonts.Bold, 0f);
        fixed (byte* p = title)
        {
            var textSize = ImGui.CalcTextSize(p, p + title.Length);
            // Centered on the window, not the content region: a scrollbar appearing does not move it.
            var x = ImGui.GetWindowPos().X + ((ImGui.GetWindowWidth() - textSize.X) * 0.5f);
            drawList.AddText(new Vector2(x, pos.Y + ((size.Y - textSize.Y) * 0.5f)), UiTheme.TextU32, p, p + title.Length);
        }

        ImGui.PopFont();
        return !collapsed;
    }

    /// <summary>
    /// Collapsible section: bold title, contents indented along a vertical guide line. When it returns
    /// true, call <see cref="EndSection"/> after the contents.
    /// </summary>
    public static bool BeginSection(ReadOnlySpan<byte> label, bool defaultOpen = true)
    {
        var start = ImGui.GetCursorScreenPos();
        var flags = ImGuiTreeNodeFlags.SpanAvailWidth | (defaultOpen ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None);
        ImGui.PushFont(UiFonts.Bold, 0f);
        var open = ImGui.TreeNodeEx(label, flags);
        ImGui.PopFont();
        if (open && _sectionDepth < MaxSectionDepth)
        {
            // Under the arrow, from the first content line.
            SectionStarts[_sectionDepth] = new Vector2(start.X + (ImGui.GetFontSize() * 0.5f), ImGui.GetCursorScreenPos().Y);
        }

        if (open)
        {
            _sectionDepth++;
        }

        return open;
    }

    public static void EndSection()
    {
        _sectionDepth--;
        if (_sectionDepth < MaxSectionDepth)
        {
            var start = SectionStarts[_sectionDepth];
            var bottom = ImGui.GetCursorScreenPos().Y - ImGui.GetStyle().ItemSpacing.Y;
            if (bottom > start.Y)
            {
                ImGui.GetWindowDrawList().AddLine(start, new Vector2(start.X, bottom), UiTheme.GuideU32, UiTheme.Scaled(1.5f));
            }
        }

        ImGui.TreePop();
    }

    /// <summary>
    /// Starts a labelled row: dimmed label, cut with an ellipsis (full text in a tooltip) when longer
    /// than its column. Text from "##" on is an ID, not shown. The cursor is left on the value column.
    /// </summary>
    public static void RowLabel(ReadOnlySpan<byte> label)
    {
        var valueX = ImGui.GetStyle().WindowPadding.X + UiTheme.Scaled(UiTheme.ValueColumnX);
        var width = valueX - ImGui.GetCursorPosX() - ImGui.GetStyle().ItemSpacing.X;
        var hidden = label.IndexOf("##"u8);
        TruncatedText(hidden < 0 ? label : label[..hidden], width, UiTheme.TextDimU32);
        ImGui.SameLine(valueX);
    }

    /// <summary>One line of text, vertically aligned with framed widgets, cut to <paramref name="maxWidth"/>.</summary>
    public static void TruncatedText(ReadOnlySpan<byte> text, float maxWidth, uint color)
    {
        var pos = ImGui.GetCursorScreenPos() + new Vector2(0f, ImGui.GetStyle().FramePadding.Y);
        var drawList = ImGui.GetWindowDrawList();
        maxWidth = MathF.Max(maxWidth, 1f);
        var truncated = false;
        fixed (byte* p = text)
        {
            var end = p + text.Length;
            if (ImGui.CalcTextSize(p, end).X <= maxWidth)
            {
                drawList.AddText(pos, color, p, end);
            }
            else
            {
                truncated = true;
                var ellipsis = "…"u8;
                fixed (byte* e = ellipsis)
                {
                    var room = maxWidth - ImGui.CalcTextSize(e, e + ellipsis.Length).X;
                    var cut = FitPrefix(text, room);
                    drawList.AddText(pos, color, p, p + cut);
                    var x = cut > 0 ? ImGui.CalcTextSize(p, p + cut).X : 0f;
                    drawList.AddText(pos + new Vector2(x, 0f), color, e, e + ellipsis.Length);
                }
            }
        }

        ImGui.Dummy(new Vector2(maxWidth, ImGui.GetFrameHeight()));
        if (truncated && ImGui.IsItemHovered())
        {
            ImGui.BeginTooltip();
            ImGui.TextUnformatted(text);
            ImGui.EndTooltip();
        }
    }

    /// <summary>Tooltip of the last item, while hovered. The text is shown as is, never read as a printf format.</summary>
    public static void Tooltip(ReadOnlySpan<byte> text, ImGuiHoveredFlags flags = ImGuiHoveredFlags.None)
    {
        if (ImGui.IsItemHovered(flags))
        {
            ImGui.BeginTooltip();
            ImGui.TextUnformatted(text);
            ImGui.EndTooltip();
        }
    }

    /// <summary>
    /// Labelled slider: thin track, grab, and a value box on the right; click the box to type a value.
    /// A label that is only an ID ("##...") gives the track the whole row.
    /// The value always stays in [<paramref name="min"/>, <paramref name="max"/>].
    /// </summary>
    /// <param name="format">.NET numeric format of the value box, e.g. "F1".</param>
    /// <param name="logarithmic">Track maps logarithmically; requires <paramref name="min"/> &gt; 0.</param>
    public static SliderResult Slider(ReadOnlySpan<byte> label, ref float value, float min, float max,
        ReadOnlySpan<char> format, bool logarithmic = false)
    {
        var result = SliderResult.None;
        ImGui.PushID(label);
        if (!label.StartsWith("##"u8))
        {
            RowLabel(label);
        }

        var style = ImGui.GetStyle();
        var valueWidth = UiTheme.Scaled(UiTheme.ValueBoxWidth);
        var trackWidth = MathF.Max(ImGui.GetContentRegionAvail().X - valueWidth - style.ItemSpacing.X, UiTheme.Scaled(24f));
        var height = ImGui.GetFrameHeight();
        var pos = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##track"u8, new Vector2(trackWidth, height));

        var grabWidth = UiTheme.Scaled(10f);
        var usable = trackWidth - grabWidth;
        if (ImGui.IsItemActivated())
        {
            _dragEdited = false;
        }

        if (ImGui.IsItemActive())
        {
            var t = Math.Clamp((ImGui.GetIO().MousePos.X - pos.X - (grabWidth * 0.5f)) / usable, 0f, 1f);
            var dragged = FromT(t, min, max, logarithmic);
            if (dragged != value)
            {
                value = dragged;
                result |= SliderResult.Changed;
                _dragEdited = true;
            }
        }

        if (ImGui.IsItemDeactivated() && _dragEdited)
        {
            result |= SliderResult.Committed;
            _dragEdited = false;
        }

        DrawTrack(pos, trackWidth, height, grabWidth, ToT(value, min, max, logarithmic), ImGui.IsItemHovered() || ImGui.IsItemActive());

        ImGui.SameLine();
        result |= ValueBox(ref value, min, max, format, valueWidth);
        ImGui.PopID();
        return result;
    }

    /// <summary>Integer variant of <see cref="Slider(ReadOnlySpan{byte}, ref float, float, float, ReadOnlySpan{char}, bool)"/>.</summary>
    public static SliderResult Slider(ReadOnlySpan<byte> label, ref int value, int min, int max)
    {
        float f = value;
        var result = Slider(label, ref f, min, max, "F0");
        var rounded = (int)MathF.Round(f);
        if (rounded == value)
        {
            result &= ~SliderResult.Changed;
        }

        value = rounded;
        return result;
    }

    /// <summary>
    /// One button of a row of <paramref name="count"/> equal-width buttons filling the available width;
    /// the <paramref name="active"/> one is accent-filled. Call with index 0 to count - 1, in order.
    /// </summary>
    public static bool Segment(ReadOnlySpan<byte> label, bool active, int index, int count)
    {
        var width = NextSegment(index, count);
        return active
            ? ColoredButton(label, UiTheme.Accent, UiTheme.AccentHovered, UiTheme.AccentActive, width)
            : ImGui.Button(label, new Vector2(width, 0f));
    }

    /// <summary>Goes to the place of a button of such a row, for one drawn otherwise. Returns its width.</summary>
    public static float NextSegment(int index, int count)
    {
        if (index == 0)
        {
            var spacing = ImGui.GetStyle().ItemSpacing.X;
            _segmentWidth = (ImGui.GetContentRegionAvail().X - (spacing * (count - 1))) / count;
        }
        else
        {
            ImGui.SameLine();
        }

        return _segmentWidth;
    }

    /// <summary>
    /// Small themed checkbox, vertically centered on a framed row. Text after "##" in
    /// <paramref name="label"/> only makes the ID; the visible part is drawn right of the box.
    /// A disabled box is drawn dim and ignores clicks; <paramref name="textColor"/> (0: theme text)
    /// colours the visible part.
    /// </summary>
    public static bool Checkbox(ReadOnlySpan<byte> label, ref bool value, bool enabled = true, uint textColor = 0u)
    {
        var hidden = label.IndexOf("##"u8);
        var visible = hidden < 0 ? label : label[..hidden];
        var box = MathF.Round(ImGui.GetFontSize() * 0.85f);
        var height = ImGui.GetFrameHeight();
        var spacing = ImGui.GetStyle().ItemInnerSpacing.X;
        var textWidth = 0f;
        fixed (byte* p = visible)
        {
            if (visible.Length > 0)
            {
                textWidth = spacing + ImGui.CalcTextSize(p, p + visible.Length).X;
            }

            var pos = ImGui.GetCursorScreenPos();
            ImGui.BeginDisabled(!enabled);
            var clicked = ImGui.InvisibleButton(label, new Vector2(box + textWidth, height));
            ImGui.EndDisabled();
            if (clicked)
            {
                value = !value;
            }

            var drawList = ImGui.GetWindowDrawList();
            var min = new Vector2(pos.X, pos.Y + MathF.Round((height - box) * 0.5f));
            var max = min + new Vector2(box, box);
            var rounding = UiTheme.Scaled(2f);
            var hovered = enabled && ImGui.IsItemHovered();
            if (value && enabled)
            {
                drawList.AddRectFilled(min, max, hovered ? UiTheme.AccentHoveredU32 : UiTheme.AccentU32, rounding);
                var thickness = MathF.Max(UiTheme.Scaled(1.5f), 1f);
                var a = min + new Vector2(box * 0.22f, box * 0.52f);
                var b = min + new Vector2(box * 0.42f, box * 0.72f);
                var c = min + new Vector2(box * 0.78f, box * 0.30f);
                drawList.AddLine(a, b, 0xFFFFFFFFu, thickness);
                drawList.AddLine(b, c, 0xFFFFFFFFu, thickness);
            }
            else
            {
                drawList.AddRectFilled(min, max, UiTheme.FrameU32, rounding);
                drawList.AddRect(min, max, hovered ? UiTheme.AccentHoveredU32 : UiTheme.BorderU32, rounding);
            }

            if (visible.Length > 0)
            {
                var textPos = new Vector2(pos.X + box + spacing, pos.Y + ImGui.GetStyle().FramePadding.Y);
                var color = !enabled ? UiTheme.TextDimU32 : textColor != 0u ? textColor : UiTheme.TextU32;
                drawList.AddText(textPos, color, p, p + visible.Length);
            }

            return clicked;
        }
    }

    /// <summary>Accent-filled button, full available width.</summary>
    public static bool PrimaryButton(ReadOnlySpan<byte> label) =>
        ColoredButton(label, UiTheme.Accent, UiTheme.AccentHovered, UiTheme.AccentActive, ImGui.GetContentRegionAvail().X);

    /// <summary>The same, <paramref name="width"/> pixels wide.</summary>
    public static bool PrimaryButton(ReadOnlySpan<byte> label, float width) =>
        ColoredButton(label, UiTheme.Accent, UiTheme.AccentHovered, UiTheme.AccentActive, width);

    /// <summary>Discreet button for a destructive action, filling the available width: red outline and text, no fill until hovered.</summary>
    public static bool DangerOutlineButton(ReadOnlySpan<byte> label)
    {
        var fill = UiTheme.Danger;
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
        ImGui.PushStyleColor(ImGuiCol.Border, UiTheme.Danger);
        ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.DangerHovered);
        var clicked = ColoredButton(label, Vector4.Zero, fill with { W = 0.18f }, fill with { W = 0.32f }, ImGui.GetContentRegionAvail().X);
        ImGui.PopStyleColor(2);
        ImGui.PopStyleVar();
        return clicked;
    }

    private static bool ColoredButton(ReadOnlySpan<byte> label, Vector4 color, Vector4 hovered, Vector4 pressed, float width)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, color);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, hovered);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, pressed);
        var clicked = ImGui.Button(label, new Vector2(width, 0f));
        ImGui.PopStyleColor(3);
        return clicked;
    }

    /// <summary>Formatted value in a frame; a click turns it into a text field until validated or left.</summary>
    private static SliderResult ValueBox(ref float value, float min, float max, ReadOnlySpan<char> format, float width)
    {
        var result = SliderResult.None;
        var id = ImGui.GetID("##value"u8);
        if (_editingId == id)
        {
            if (_focusEditing)
            {
                ImGui.SetKeyboardFocusHere();
                _focusEditing = false;
            }

            ImGui.SetNextItemWidth(width);
            var typed = value;
            if (ImGui.InputFloat("##value"u8, ref typed, 0f, 0f, "%g"u8, ImGuiInputTextFlags.AutoSelectAll))
            {
                value = Math.Clamp(typed, min, max);
                result |= SliderResult.Changed;
            }

            if (ImGui.IsItemDeactivated())
            {
                _editingId = 0;
                if (ImGui.IsItemDeactivatedAfterEdit())
                {
                    result |= SliderResult.Committed;
                }
            }

            return result;
        }

        // "<value>##value": the number is the button's text, the suffix its stable ID.
        Span<byte> text = stackalloc byte[48];
        value.TryFormat(text, out var written, format, CultureInfo.InvariantCulture);
        "##value"u8.CopyTo(text[written..]);
        text[written + 7] = 0; // ImGui reads up to the null terminator.
        ImGui.PushStyleVar(ImGuiStyleVar.ButtonTextAlign, new Vector2(1f, 0.5f));
        // Styled as a field, not a button.
        ImGui.PushStyleColor(ImGuiCol.Button, UiTheme.Frame);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, UiTheme.FrameHovered);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, UiTheme.FrameHovered);
        if (ImGui.Button(text[..(written + 7)], new Vector2(width, 0f)))
        {
            _editingId = id;
            _focusEditing = true;
        }

        ImGui.PopStyleColor(3);
        ImGui.PopStyleVar();
        return result;
    }

    private static void DrawTrack(Vector2 pos, float width, float height, float grabWidth, float t, bool hot)
    {
        var drawList = ImGui.GetWindowDrawList();
        var midY = pos.Y + (height * 0.5f);
        var half = UiTheme.Scaled(1f);
        var x0 = pos.X + (grabWidth * 0.5f);
        var x1 = pos.X + width - (grabWidth * 0.5f);
        var grabX = x0 + ((x1 - x0) * t);
        drawList.AddRectFilled(new Vector2(x0, midY - half), new Vector2(x1, midY + half), UiTheme.TrackU32, half);
        drawList.AddRectFilled(new Vector2(x0, midY - half), new Vector2(grabX, midY + half), UiTheme.AccentU32, half);

        var grabHalf = new Vector2(grabWidth * 0.5f, height * 0.35f);
        var grabColor = hot ? UiTheme.AccentHoveredU32 : UiTheme.AccentU32;
        drawList.AddRectFilled(new Vector2(grabX, midY) - grabHalf, new Vector2(grabX, midY) + grabHalf, grabColor, UiTheme.Scaled(2f));
    }

    /// <summary>Small filled triangle: pointing down when open, right when closed.</summary>
    private static void Arrow(ImDrawListPtr drawList, Vector2 center, bool open, uint color)
    {
        var r = ImGui.GetFontSize() * 0.3f;
        if (open)
        {
            drawList.AddTriangleFilled(center + new Vector2(-r, -r * 0.5f), center + new Vector2(r, -r * 0.5f), center + new Vector2(0f, r * 0.6f), color);
        }
        else
        {
            drawList.AddTriangleFilled(center + new Vector2(-r * 0.5f, -r), center + new Vector2(r * 0.6f, 0f), center + new Vector2(-r * 0.5f, r), color);
        }
    }

    /// <summary>Byte length of the longest prefix of <paramref name="text"/> narrower than <paramref name="width"/>, cut on a UTF-8 character boundary.</summary>
    private static int FitPrefix(ReadOnlySpan<byte> text, float width)
    {
        fixed (byte* p = text)
        {
            var fit = 0;
            for (var i = 1; i <= text.Length; i++)
            {
                if (i < text.Length && (text[i] & 0xC0) == 0x80)
                {
                    continue; // Inside a multi-byte character.
                }

                if (ImGui.CalcTextSize(p, p + i).X > width)
                {
                    break;
                }

                fit = i;
            }

            return fit;
        }
    }

    private static float ToT(float value, float min, float max, bool logarithmic)
    {
        var t = logarithmic
            ? (MathF.Log(value) - MathF.Log(min)) / (MathF.Log(max) - MathF.Log(min))
            : (value - min) / (max - min);
        return Math.Clamp(t, 0f, 1f);
    }

    private static float FromT(float t, float min, float max, bool logarithmic) =>
        logarithmic ? MathF.Exp(MathF.Log(min) + ((MathF.Log(max) - MathF.Log(min)) * t)) : min + ((max - min) * t);
}
