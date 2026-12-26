using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Localization;
using Slowtrip.Input;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>What the player just asked for in the quick menu.</summary>
public readonly record struct QuickMenuCommand(QuickAction? Run, float? Pressure);

/// <summary>
/// Quick actions, centred on the screen while X is held: mechanics, general actions, tire pressure. A
/// glass panel (blurred scene, edges bowed in) that leans towards the cursor. The cursor is the real one
/// when free, a stand-in dot moved by the mouse when captured. Behaviour: <see cref="HoldMenuLogic"/>.
/// Laid out and drawn flat, then the vertices are leaned, so nothing costs anything while closed.
/// Allocation-free.
/// </summary>
public sealed unsafe class QuickMenu
{
    // Glass: the two settings of its look.

    /// <summary>Blur of the scene behind the panel: 0 sharp, 1 strongest.</summary>
    public const float GlassBlur = 0.5f;

    /// <summary>Light the panel lets through: 0 black, 1 no tint at all.</summary>
    private const float GlassClarity = 0.72f;

    // Layout, unscaled.
    private const float Padding = 12f;
    private const float TitleSize = 11f;
    private const float SectionGap = 9f;
    private const float LabelGap = 5f;
    private const float TileGap = 5f;
    private const float TileWidth = 124f;
    private const float WideTileWidth = 190f;
    private const float MechanicsHeight = 42f;
    private const float GeneralHeight = 36f;
    private const float TilePadding = 8f;
    private const float KeySize = 11f;
    private const float HeaderHeight = 18f;
    private const float SliderHeight = 22f;
    private const float ThumbRadius = 6f;
    private const float TickHeight = 5f;
    private const float ChipHeight = 24f;
    private const int MechanicsColumns = 3;
    private const int GeneralColumns = 4;

    private const float Perspective = 900f; // Eye to panel, unscaled.
    private const float Bow = 0.01f; // Control point of each edge, as a share of the edge's length.
    private const float CornerRadius = 10f;
    private const int EdgeSegments = 12;
    private const int CornerSegments = 6;
    private const int OutlinePoints = 4 * (EdgeSegments + CornerSegments);

    private const float PopSeconds = 0.14f;
    private const float PopScale = 0.94f;
    private const float HoverGrowth = 0.04f;
    private const float HoverSeconds = 0.04f; // Time constant.
    private const float BlinkHz = 3f;
    private const float PressureStep = 0.1f;
    private const int MaxTiles = 32;

    // ABGR.
    private const uint Glass = 0xFF000000 | ((uint)(GlassClarity * 255f) * 0x010101); // Multiplies the blurred scene.
    private const uint Outline = 0x40FFFFFF;
    private const uint TileFill = 0x14FFFFFF;
    private const uint TileBorder = 0x2EFFFFFF;
    private const uint TileHover = 0x38FFFFFF;
    private const uint TileHoverBorder = 0xB3FFFFFF;
    private const uint OnFill = 0x8CF6823B; // UiTheme accent.
    private const uint OnHoverFill = 0xBFF6823B;
    private const uint OnBorder = 0xFFF6823B;
    private const uint PendingFill = 0x8C0B9EF5; // UiTheme warning.
    private const uint TextBright = 0xF5FFFFFF;
    private const uint TextDim = 0x99FFFFFF;
    private const uint Track = 0x38FFFFFF;
    private const uint Tick = 0x80FFFFFF;
    private const uint Preview = 0xFFFFB07F;

    private static readonly KeyCapColors CapColors = new(Edge: 0x8C000000, Face: 0x40FFFFFF, Border: 0x33FFFFFF, Text: TextBright);
    private static readonly KeyCapColors OnCapColors = new(Edge: 0xB35A2A10, Face: 0x80FBA560, Border: 0x66FDC593, Text: TextBright); // Blues, on a lit option.

    private readonly float[] _growth = new float[HoldMenuLogic.MaxItems]; // 0..1 per action, eased.
    private readonly HoldMenuLogic _logic = new();
    private readonly Tile[] _tiles = new Tile[MaxTiles]; // Of the last drawn frame, for hit testing.
    private int _tileCount;
    private bool _hasSlider;
    private PressureDefinition _pressures = new(); // Of the tires on the slider.
    private Rect _slider; // The track: from the lowest to the highest pressure.
    private PanelTilt _tilt = PanelTilt.Flat(Perspective);
    private Vector2 _centre;
    private ulong _shown;

    private readonly record struct Rect(Vector2 Min, Vector2 Max)
    {
        public bool Contains(Vector2 p) => p.X >= Min.X && p.X < Max.X && p.Y >= Min.Y && p.Y < Max.Y;
    }

    private readonly record struct Tile(QuickAction Action, Rect Rect);

    public bool IsOpen => _logic.IsOpen;

    /// <param name="cursor">Where the cursor starts, in display units.</param>
    public void Open(Vector2 cursor)
    {
        _logic.Open(cursor);
        _tilt = PanelTilt.Flat(Perspective);
        _tileCount = 0; // Nothing to hit until drawn.
        _hasSlider = false;
        _shown = 0;
        Array.Clear(_growth);
    }

    /// <summary>Closes without running anything.</summary>
    public void Cancel() => _logic.Cancel();

    /// <summary>
    /// While open: the mouse, X let go, Escape (cancels). False when the event is not for the menu, so
    /// driving and shortcut keys keep working.
    /// </summary>
    /// <param name="captured">The mouse is captured: its motion moves the stand-in cursor.</param>
    public bool ProcessEvent(in SDL_Event e, bool captured, out QuickMenuCommand command)
    {
        command = default;
        switch ((SDL_EventType)e.type)
        {
            case SDL_EventType.SDL_EVENT_KEY_UP when e.key.scancode == SDL_Scancode.SDL_SCANCODE_X:
                command = Run(_logic.Close());
                return true;
            case SDL_EventType.SDL_EVENT_KEY_DOWN when e.key.scancode == SDL_Scancode.SDL_SCANCODE_X:
                return true; // Repeats.
            case SDL_EventType.SDL_EVENT_KEY_DOWN when e.key.scancode == SDL_Scancode.SDL_SCANCODE_ESCAPE:
                _logic.Cancel();
                return true;
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                var cursor = captured
                    ? Vector2.Clamp(_logic.Cursor + new Vector2(e.motion.xrel, e.motion.yrel), Vector2.Zero, ImGui.GetIO().DisplaySize)
                    : new Vector2(e.motion.x, e.motion.y);
                command = Run(_logic.Move(cursor, HitTest(cursor)));
                return true;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN when e.button.button == 1:
                command = Run(_logic.Press(HitTest(_logic.Cursor)));
                return true;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP when e.button.button == 1:
                _logic.Release();
                return true;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN or SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP or SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                return true;
            default:
                return false;
        }
    }

    /// <param name="content">What to offer now.</param>
    /// <param name="backdrop">Blurred scene covering the window, as an ImGui texture id.</param>
    /// <param name="standIn">Draws the stand-in cursor: the real one is hidden.</param>
    public void Draw(in QuickMenuContent content, ulong backdrop, bool standIn)
    {
        var io = ImGui.GetIO();
        _logic.Advance(io.DeltaTime);
        if (content.Shown != _shown)
        {
            _shown = content.Shown;
            _logic.Disarm(); // Another option may now be under the cursor.
        }

        // Flat layout, shrunk to the screen if it does not fit.
        var mechanics = BitOperations.PopCount(content.Shown & Below(QuickActions.FirstGeneral));
        var general = BitOperations.PopCount(content.Shown & Below(QuickActions.FirstPreset)) - mechanics;
        var wide = (content.Shown & (1UL << (int)QuickAction.BackToPlayer)) != 0; // Its key takes room.
        var generalColumns = wide ? 2 : GeneralColumns;
        var size = Measure(mechanics, general, content.Tires, generalColumns, wide ? WideTileWidth : TileWidth);
        var s = UiTheme.Scale;
        s = MathF.Min(s, MathF.Min((io.DisplaySize.X - 24f) / size.X, (io.DisplaySize.Y - 24f) / size.Y));
        size *= s;
        _centre = Round(io.DisplaySize * 0.5f);
        var min = _centre - Round(size * 0.5f);
        _tilt.Update(_logic.Cursor - _centre, size * 0.5f, Perspective * s, io.DeltaTime);

        var list = ImGui.GetForegroundDrawList();
        var firstVertex = list.VtxBuffer.Size;
        DrawGlass(list, min, size, s, backdrop);
        var glassVertices = OutlinePoints + 1;

        _tileCount = 0;
        var left = min.X + (Padding * s);
        var width = size.X - (2f * Padding * s);
        var y = min.Y + (Padding * 0.7f * s);
        var title = UiText.Text(TextId.QuickTitle);
        var titleWidth = MeasureText(UiFonts.Regular, TitleSize * s, title).X;
        Text(list, UiFonts.Regular, TitleSize * s, new Vector2(_centre.X - (titleWidth * 0.5f), y), TextDim, title);
        y += TitleSize * s;
        if (mechanics > 0)
        {
            y = Grid(list, content, 0, (int)QuickActions.FirstGeneral, TextId.QuickMechanics, MechanicsColumns, MechanicsHeight, 12f, new Vector2(left, y), width, s);
        }

        if (general > 0)
        {
            y = Grid(list, content, (int)QuickActions.FirstGeneral, (int)QuickActions.FirstPreset, TextId.QuickGeneral, generalColumns, GeneralHeight, 11f, new Vector2(left, y), width, s);
        }

        _hasSlider = content.Tires;
        if (content.Tires)
        {
            Tires(list, content, new Vector2(left, y), width, s);
        }

        Lean(list, firstVertex, glassVertices, io.DisplaySize);
        if (standIn)
        {
            Crosshair.Draw(_logic.Cursor); // The very pointer of the captured mouse.
        }
    }

    private static ulong Below(QuickAction action) => (1UL << (int)action) - 1;

    private static QuickMenuCommand RunCommand(int item) => new((QuickAction)item, null);

    /// <summary>The item the logic wants run, or the pressure while the slider is dragged.</summary>
    private QuickMenuCommand Run(int item)
    {
        if (item != HoldMenuLogic.None)
        {
            if (_logic.IsOpen && !QuickActions.IsToggle((QuickAction)item) && (QuickAction)item < QuickActions.FirstPreset)
            {
                _logic.Disarm(); // The view or the vehicle changes: letting go of X must not chain another action.
            }

            return RunCommand(item);
        }

        if (!_logic.Sliding)
        {
            return default;
        }

        var x = Flatten(_logic.Cursor).X;
        var share = Math.Clamp((x - _slider.Min.X) / (_slider.Max.X - _slider.Min.X), 0f, 1f);
        var bar = _pressures.Min + (share * (_pressures.Max - _pressures.Min));
        return new QuickMenuCommand(null, MathF.Round(bar / PressureStep) * PressureStep);
    }

    /// <summary>Screen point to the flat layout.</summary>
    private Vector2 Flatten(Vector2 screen) => _centre + _tilt.Unproject(screen - _centre);

    private MenuHit HitTest(Vector2 cursor)
    {
        var p = Flatten(cursor);
        for (var i = 0; i < _tileCount; i++)
        {
            if (_tiles[i].Rect.Contains(p))
            {
                return new MenuHit((int)_tiles[i].Action, QuickActions.IsToggle(_tiles[i].Action));
            }
        }

        return MenuHit.Nothing with { Slider = _hasSlider && _slider.Contains(p) };
    }

    /// <summary>Unscaled panel size.</summary>
    private static Vector2 Measure(int mechanics, int general, bool tires, int generalColumns, float tileWidth)
    {
        var columns = generalColumns;
        if (mechanics > 0 || tires)
        {
            columns = GeneralColumns; // Room for the wide rows.
        }

        var width = (columns * tileWidth) + ((columns - 1) * TileGap) + (2f * Padding);
        var height = (Padding * 0.7f) + TitleSize + Padding
            + GridHeight(mechanics, MechanicsColumns, MechanicsHeight) + GridHeight(general, generalColumns, GeneralHeight);
        if (tires)
        {
            height += (2f * SectionGap) + HeaderHeight + SliderHeight + TickHeight + LabelGap + ChipHeight;
        }

        return new Vector2(width, height);
    }

    private static float GridHeight(int count, int maxColumns, float tileHeight)
    {
        var rows = (count + maxColumns - 1) / maxColumns;
        return rows == 0 ? 0f : SectionGap + TitleSize + LabelGap + (rows * tileHeight) + ((rows - 1) * TileGap);
    }

    /// <summary>A titled group of tiles, options <paramref name="first"/> to <paramref name="end"/>; returns its bottom. Tiles keep their size, however few.</summary>
    private float Grid(ImDrawListPtr list, in QuickMenuContent content, int first, int end, TextId title, int columns, float tileHeight, float textSize, Vector2 at, float width, float s)
    {
        var y = at.Y + (SectionGap * s);
        Text(list, UiFonts.Regular, TitleSize * s, new Vector2(at.X, y), TextDim, UiText.Text(title));
        y += (TitleSize + LabelGap) * s;

        var gap = TileGap * s;
        var tile = new Vector2((width - ((columns - 1) * gap)) / columns, tileHeight * s);
        var index = 0;
        for (var id = first; id < end; id++)
        {
            if ((content.Shown & (1UL << id)) == 0)
            {
                continue;
            }

            var min = new Vector2(at.X + ((index % columns) * (tile.X + gap)), y + ((index / columns) * (tile.Y + gap)));
            ActionTile(list, content, (QuickAction)id, new Rect(min, min + tile), textSize * s, s);
            index++;
        }

        return y + ((((index - 1) / columns) + 1) * (tile.Y + gap)) - gap;
    }

    private void ActionTile(ImDrawListPtr list, in QuickMenuContent content, QuickAction action, Rect rect, float textSize, float s)
    {
        var firstVertex = list.VtxBuffer.Size;
        Frame(list, content, action, rect, 7f * s);
        var middle = (rect.Min.Y + rect.Max.Y) * 0.5f;
        var padding = TilePadding * s;

        var iconSize = textSize * 1.1f; // Placed a touch low: the glyphs sit high in their line.
        var icon = QuickActions.Icon(action);
        var iconBox = MeasureText(UiFonts.Regular, iconSize, icon);
        var x = rect.Min.X + padding;
        Text(list, UiFonts.Regular, iconSize, new Vector2(x, middle - (iconBox.Y * 0.42f)), TextBright, icon);
        x += iconBox.X + (6f * s);

        var on = (content.On & (1UL << (int)action)) != 0;
        var pending = (content.Pending & (1UL << (int)action)) != 0;

        // Key cap on the right; the label wraps in what is left.
        var right = rect.Max.X - (7f * s);
        Span<byte> buffer = stackalloc byte[32];
        var key = KeyName(action, content, buffer);
        if (key.Length > 0)
        {
            ImGui.PushFont(UiFonts.Regular, KeySize * s / UiTheme.Scale);
            right -= ControlsList.Keys(list, key, default, draw: false);
            ControlsList.Keys(list, key, new Vector2(right, middle - (ControlsList.CapHeight() * 0.5f)), draw: true, on && !pending ? OnCapColors : CapColors);
            ImGui.PopFont();
            right -= 3f * s;
        }

        var label = UiText.Text(action == QuickAction.Use ? content.UseLabel : QuickActions.Label(action, on));
        var wrap = right - x;
        var box = MeasureText(UiFonts.Regular, textSize, label, wrap);
        Text(list, UiFonts.Regular, textSize, Round(new Vector2(x, middle - (box.Y * 0.5f))), TextBright, label, wrap);
        Grow(list, firstVertex, action, rect);
    }

    private static ReadOnlySpan<byte> KeyName(QuickAction action, in QuickMenuContent content, Span<byte> buffer)
    {
        if (action == QuickAction.NextVehicle && (content.Shown & (1UL << (int)QuickAction.Fly)) != 0 && !content.Tires)
        {
            return default; // On foot, Tab does nothing: from the menu only.
        }

        var scancode = QuickActions.Key(action, out var name);
        if (name.Length > 0 || scancode == SDL_Scancode.SDL_SCANCODE_UNKNOWN)
        {
            return name;
        }

        return action is QuickAction.BackToPlayer or QuickAction.ToRear or QuickAction.OtherHandbrake
            ? ControlsList.Join(buffer, "Shift"u8, "|&|"u8, scancode)
            : ControlsList.Key(buffer, scancode);
    }

    /// <summary>Header, slider with a tick per preset, presets. While a preset is hovered, the slider previews it.</summary>
    private void Tires(ImDrawListPtr list, in QuickMenuContent content, Vector2 at, float width, float s)
    {
        var y = at.Y + (SectionGap * s);
        list.AddRectFilled(new Vector2(at.X, y), new Vector2(at.X + width, y + MathF.Max(1f, s)), TileBorder);
        y += SectionGap * s;

        _pressures = content.Pressures!;
        var hovered = _logic.Hovered - (int)QuickActions.FirstPreset;
        var previewing = hovered is >= 0 and < QuickActions.PresetCount;
        var target = previewing ? _pressures.Of((TirePressurePreset)hovered) : content.PressureTarget;

        var textSize = 12f * s;
        var icon = LucideIcons.Gauge;
        Text(list, UiFonts.Regular, textSize * 1.2f, new Vector2(at.X, y - s), TextBright, icon);
        Text(list, UiFonts.Regular, textSize, new Vector2(at.X + (22f * s), y), TextBright, UiText.Text(TextId.QuickTires));
        Span<byte> buffer = stackalloc byte[48];
        int length;
        if (MathF.Abs(content.Pressure - target) < 0.05f)
        {
            Utf8.TryWrite(buffer, $"{target:F1} bar", out length);
        }
        else
        {
            Utf8.TryWrite(buffer, $"{content.Pressure:F1} → {target:F1} bar", out length); // Inflating takes a while.
        }

        var value = (ReadOnlySpan<byte>)buffer[..length];
        var valueWidth = MeasureText(UiFonts.Bold, textSize, value).X;
        Text(list, UiFonts.Bold, textSize, new Vector2(at.X + width - valueWidth, y), previewing ? Preview : TextBright, value);
        y += HeaderHeight * s;

        // The whole row grabs; the track stops half a thumb from its ends.
        var radius = ThumbRadius * s;
        _slider = new Rect(new Vector2(at.X + radius, y), new Vector2(at.X + width - radius, y + (SliderHeight * s)));
        var middle = (_slider.Min.Y + _slider.Max.Y) * 0.5f;
        var half = 2f * s;
        var thumb = new Vector2(SliderX(target), middle);
        list.AddRectFilled(new Vector2(at.X, middle - half), new Vector2(at.X + width, middle + half), Track, half);
        list.AddRectFilled(new Vector2(at.X, middle - half), new Vector2(thumb.X, middle + half), OnBorder, half);
        list.AddCircleFilled(thumb, radius, OnBorder);
        y = _slider.Max.Y;

        var gap = TileGap * s;
        var chip = new Vector2((width - ((QuickActions.PresetCount - 1) * gap)) / QuickActions.PresetCount, ChipHeight * s);
        var chipsTop = y + ((TickHeight + LabelGap) * s);
        for (var i = 0; i < QuickActions.PresetCount; i++)
        {
            var x = MathF.Round(SliderX(_pressures.Of((TirePressurePreset)i)));
            list.AddRectFilled(new Vector2(x, y), new Vector2(x + MathF.Max(1f, s), y + (TickHeight * s)), Tick);

            var action = QuickActions.FirstPreset + i;
            var min = new Vector2(at.X + (i * (chip.X + gap)), chipsTop);
            var rect = new Rect(min, min + chip);
            var firstVertex = list.VtxBuffer.Size;
            Frame(list, content, action, rect, 5f * s);
            var label = UiText.Text(QuickActions.Label(action, false));
            var box = MeasureText(UiFonts.Regular, textSize, label);
            Text(list, UiFonts.Regular, textSize, Round(min + ((chip - box) * 0.5f)), TextBright, label);
            Grow(list, firstVertex, action, rect);
        }
    }

    /// <summary>Enlarges an option drawn since <paramref name="first"/> while it is hovered. Hit testing keeps its resting size.</summary>
    private void Grow(ImDrawListPtr list, int first, QuickAction action, Rect rect)
    {
        ref var growth = ref _growth[(int)action];
        var target = _logic.Hovered == (int)action ? 1f : 0f;
        growth += (target - growth) * (1f - MathF.Exp(-ImGui.GetIO().DeltaTime / HoverSeconds));
        if (growth < 0.01f)
        {
            return;
        }

        var centre = (rect.Min + rect.Max) * 0.5f;
        var scale = 1f + (HoverGrowth * growth);
        var vertices = list.VtxBuffer.Data;
        for (var i = first; i < list.VtxBuffer.Size; i++)
        {
            vertices[i].Pos = centre + ((vertices[i].Pos - centre) * scale);
        }
    }

    private float SliderX(float bar) =>
        _slider.Min.X + ((bar - _pressures.Min) / (_pressures.Max - _pressures.Min) * (_slider.Max.X - _slider.Min.X));

    /// <summary>Background and border of an option, by state; registers it for hit testing.</summary>
    private void Frame(ImDrawListPtr list, in QuickMenuContent content, QuickAction action, Rect rect, float rounding)
    {
        _tiles[_tileCount++] = new Tile(action, rect);
        var bit = 1UL << (int)action;
        var hovered = _logic.Hovered == (int)action;
        var fill = hovered ? TileHover : TileFill;
        var border = hovered ? TileHoverBorder : TileBorder;
        if ((content.Pending & bit) != 0)
        {
            fill = (ImGui.GetTime() * BlinkHz % 1.0) < 0.5 ? PendingFill : fill;
        }
        else if ((content.On & bit) != 0)
        {
            fill = hovered ? OnHoverFill : OnFill;
            border = hovered ? TileHoverBorder : OnBorder;
        }

        list.AddRectFilled(rect.Min, rect.Max, fill, rounding);
        list.AddRect(rect.Min, rect.Max, border, rounding);
    }

    /// <summary>
    /// The panel's glass: the blurred scene cut to a slight pincushion, then its outline, which also
    /// smooths the edge. Texture coordinates are set by <see cref="Lean"/>.
    /// </summary>
    private void DrawGlass(ImDrawListPtr list, Vector2 min, Vector2 size, float s, ulong backdrop)
    {
        Span<Vector2> points = stackalloc Vector2[OutlinePoints];
        Pincushion(points, min, size, CornerRadius * s);
        list.PushTexture(new ImTextureRef(null, new ImTextureID(backdrop)));
        list.PrimReserve(OutlinePoints * 3, OutlinePoints + 1);
        var first = (ushort)list.VtxCurrentIdx;
        list.PrimWriteVtx(min + (size * 0.5f), Vector2.Zero, Glass);
        for (var i = 0; i < OutlinePoints; i++)
        {
            list.PrimWriteVtx(points[i], Vector2.Zero, Glass);
            list.PrimWriteIdx(first);
            list.PrimWriteIdx((ushort)(first + 1 + i));
            list.PrimWriteIdx((ushort)(first + 1 + ((i + 1) % OutlinePoints)));
        }

        list.PopTexture();
        fixed (Vector2* p = points)
        {
            list.AddPolyline(p, OutlinePoints, Outline, ImDrawFlags.Closed, MathF.Max(1f, 1.2f * s));
        }
    }

    /// <summary>Clockwise outline of a rectangle whose edges bow in towards the centre, with rounded corners.</summary>
    private static void Pincushion(Span<Vector2> points, Vector2 min, Vector2 size, float radius)
    {
        ReadOnlySpan<Vector2> corners = [Vector2.Zero, new(size.X, 0f), size, new(0f, size.Y)];
        var n = 0;
        for (var i = 0; i < 4; i++)
        {
            var corner = corners[i];
            var next = corners[(i + 1) % 4];
            var length = Vector2.Distance(corner, next);
            var along = (next - corner) / length;
            var inwards = new Vector2(-along.Y, along.X);
            var from = corner + (along * radius);
            var to = next - (along * radius);
            var control = ((from + to) * 0.5f) + (inwards * (Bow * length));
            for (var k = 0; k < EdgeSegments; k++)
            {
                points[n++] = min + Quadratic(from, control, to, k / (float)EdgeSegments);
            }

            var turned = next + (inwards * radius); // Where the next edge starts.
            for (var k = 0; k < CornerSegments; k++)
            {
                points[n++] = min + Quadratic(to, next, turned, k / (float)CornerSegments);
            }
        }
    }

    private static Vector2 Quadratic(Vector2 a, Vector2 control, Vector2 b, float t) =>
        Vector2.Lerp(Vector2.Lerp(a, control, t), Vector2.Lerp(control, b, t), t);

    /// <summary>
    /// Leans everything drawn since <paramref name="first"/> towards the cursor, with the opening pop.
    /// The glass (first vertices) then samples the scene right behind where it ended up.
    /// </summary>
    private void Lean(ImDrawListPtr list, int first, int glassVertices, Vector2 display)
    {
        var t = Math.Clamp(_logic.HeldSeconds / PopSeconds, 0f, 1f);
        t = 1f - ((1f - t) * (1f - t));
        var scale = PopScale + ((1f - PopScale) * t);
        var alpha = (uint)(t * 256f);
        var vertices = list.VtxBuffer.Data;
        for (var i = first; i < list.VtxBuffer.Size; i++)
        {
            var v = &vertices[i];
            v->Pos = _centre + (_tilt.Project(v->Pos - _centre) * scale);
            v->Col = (v->Col & 0x00FFFFFFu) | ((((v->Col >> 24) * alpha) >> 8) << 24);
            if (i < first + glassVertices)
            {
                v->Uv = v->Pos / display;
            }
        }
    }

    private static Vector2 MeasureText(ImFontPtr font, float size, ReadOnlySpan<byte> text, float wrap = -1f)
    {
        ImGui.PushFont(font, size / UiTheme.Scale); // PushFont takes unscaled sizes.
        Vector2 box;
        fixed (byte* p = text)
        {
            box = ImGui.CalcTextSize(p, p + text.Length, false, wrap);
        }

        ImGui.PopFont();
        return box;
    }

    private static void Text(ImDrawListPtr list, ImFontPtr font, float size, Vector2 at, uint color, ReadOnlySpan<byte> text, float wrap = 0f)
    {
        fixed (byte* p = text)
        {
            list.AddText(font, size, at, color, p, p + text.Length, wrap);
        }
    }

    private static Vector2 Round(Vector2 v) => new(MathF.Round(v.X), MathF.Round(v.Y));
}
