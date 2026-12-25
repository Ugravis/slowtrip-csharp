using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Render.Holograms;

namespace Slowtrip.App.Gui;

/// <summary>Bar under the hologram: its views and its film with its time bar, what it does, how far it is taken apart. Allocation-free.</summary>
internal static unsafe class BlueprintControls
{
    private const float Quarter = MathF.PI * 0.5f;
    private const int Views = 5;
    private const float Gap = 16f; // Between boxes, unscaled.

    private static float _boxesEnd; // Of the boxes on the current line, screen x.

    /// <summary>Draws the bar, its bottom centre at <paramref name="bottom"/>. Returns its height.</summary>
    /// <param name="fourWheel">A vehicle on stage has selectable four-wheel drive.</param>
    /// <param name="unfolds">One has something to open, put down or raise; else the box is dim.</param>
    /// <param name="playing">The film is on. Edited in place; a view picked stops it.</param>
    public static float Draw(ref BlueprintOptions options, HologramView view, bool fourWheel, bool unfolds, BlueprintFilm shown, ref bool playing, Vector2 bottom, float width)
    {
        var height = 0f;
        ImGui.SetNextWindowPos(bottom, ImGuiCond.Always, new Vector2(0.5f, 1f));
        ImGui.SetNextWindowSize(new Vector2(width, 0f));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, BlueprintColors.Panel);
        if (ImGui.Begin("###blueprint-controls"u8, BlueprintList.PanelFlags | ImGuiWindowFlags.AlwaysAutoResize))
        {
            if (playing)
            {
                BlueprintTimeline.Draw(shown);
            }

            // Plans show the front on the left, as the list does.
            var film = playing;
            View(view, TextId.BlueprintView3d, 0, HologramView.Default.X, HologramView.Default.Y, flat: false, ref playing);
            View(view, TextId.BlueprintViewSide, 1, -Quarter, 0f, flat: true, ref playing);
            View(view, TextId.BlueprintViewFront, 2, MathF.PI, 0f, flat: true, ref playing);
            View(view, TextId.BlueprintViewTop, 3, -Quarter, -Quarter, flat: true, ref playing);
            if (FilmButton(film, UiWidgets.NextSegment(4, Views)))
            {
                playing = !film;
            }

            _boxesEnd = 0f;
            Box(TextId.BlueprintTurn, ref options.Turning);
            Box(TextId.BlueprintDimensions, ref options.Dimensions);
            Box(TextId.BlueprintRun, ref options.Running);
            Box(TextId.BlueprintLights, ref options.Lit);
            if (fourWheel)
            {
                Box(TextId.HudFourWheelDrive, ref options.FourWheel);
            }

            Box(TextId.BlueprintUnfold, ref options.Unfolded, unfolds);

            var percent = options.Explode * 100f;
            if (UiWidgets.Slider(UiText.Label(TextId.BlueprintExplode), ref percent, 0f, 100f, "F0") != SliderResult.None)
            {
                options.Explode = percent * 0.01f;
            }

            height = ImGui.GetWindowHeight();
        }

        ImGui.End();
        ImGui.PopStyleColor();
        return height;
    }

    /// <summary>The button at the top right corner <paramref name="corner"/> of the hologram: true when pressed.</summary>
    public static bool FullScreen(bool on, Vector2 corner)
    {
        ImGui.SetNextWindowPos(corner, ImGuiCond.Always, new Vector2(1f, 0f));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, BlueprintColors.Panel);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(UiTheme.Scaled(4f)));
        var pressed = false;
        if (ImGui.Begin("###blueprint-fullscreen"u8, BlueprintList.PanelFlags | ImGuiWindowFlags.AlwaysAutoResize))
        {
            pressed = ImGui.Button(on ? LucideIcons.Minimize : LucideIcons.Maximize);
            UiWidgets.Tooltip(UiText.Text(on ? TextId.BlueprintFullScreenExit : TextId.BlueprintFullScreen));
        }

        ImGui.End();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor();
        return pressed;
    }

    /// <summary>A checkbox after the one before, or on a new line when there is no room left.</summary>
    private static void Box(TextId name, ref bool value, bool enabled = true)
    {
        var label = UiText.Label(name);
        var text = UiText.Text(name);
        fixed (byte* p = text)
        {
            var width = ImGui.GetFontSize() + ImGui.GetStyle().ItemInnerSpacing.X + ImGui.CalcTextSize(p, p + text.Length).X;
            var right = ImGui.GetWindowPos().X + ImGui.GetWindowWidth() - ImGui.GetStyle().WindowPadding.X;
            if (_boxesEnd > 0f && _boxesEnd + UiTheme.Scaled(Gap) + width <= right)
            {
                ImGui.SameLine(0f, UiTheme.Scaled(Gap));
            }
        }

        UiWidgets.Checkbox(label, ref value, enabled);
        _boxesEnd = ImGui.GetItemRectMax().X;
        if (enabled)
        {
            return;
        }

        // Struck out, and hardly there: a dim box still looks like one to tick.
        var (min, max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(min, max, ImGui.GetColorU32(BlueprintColors.Panel with { W = 0.62f }));
        var middle = MathF.Round((min.Y + max.Y) * 0.5f);
        list.AddLine(min with { Y = middle }, max with { Y = middle }, ImGui.GetColorU32(BlueprintColors.Line with { W = 0.45f }), MathF.Max(UiTheme.Scaled(1f), 1f));
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip(UiText.Text(TextId.BlueprintNothingToUnfold));
        }
    }

    private static void View(HologramView view, TextId name, int index, float yaw, float pitch, bool flat, ref bool playing)
    {
        var active = flat
            ? view.Flatness > 0.5f && MathF.Abs(view.Pitch - pitch) < 0.3f && MathF.Abs(MathF.IEEERemainder(view.Yaw - yaw, MathF.Tau)) < 0.3f
            : view.Flatness <= 0.5f;
        if (UiWidgets.Segment(UiText.Label(name), active && !playing, index, Views))
        {
            playing = false;
            view.Look(yaw, pitch, flat);
        }
    }

    /// <summary>Not like the others: its colours flow. True when clicked.</summary>
    private static bool FilmButton(bool on, float width)
    {
        var size = new Vector2(width, ImGui.GetFrameHeight());
        var min = ImGui.GetCursorScreenPos();
        var max = min + size;
        ImGui.PushID("film"u8);
        var pressed = ImGui.InvisibleButton("##start"u8, size);
        ImGui.PopID();
        var list = ImGui.GetWindowDrawList();
        var time = (float)(ImGui.GetTime() % 1000d);
        var rounding = ImGui.GetStyle().FrameRounding;
        var strength = on || ImGui.IsItemHovered() ? 1f : 0.75f;

        // One rounded shape, coloured corner by corner afterwards.
        var first = list.VtxBuffer.Size;
        list.AddRectFilled(min, max, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, strength)), rounding);
        ImGuiP.ShadeVertsLinearColorGradientKeepAlpha(list, first, list.VtxBuffer.Size, min, new Vector2(max.X, min.Y), ImGui.GetColorU32(Hue(time, 0f)), ImGui.GetColorU32(Hue(time, 1f)));

        var icon = LucideIcons.Clapperboard;
        var name = UiText.Text(TextId.BlueprintShow);
        fixed (byte* i = icon)
        fixed (byte* n = name)
        {
            var gap = UiTheme.Scaled(6f);
            var iconSize = ImGui.CalcTextSize(i, i + icon.Length);
            var nameSize = ImGui.CalcTextSize(n, n + name.Length);
            var x = MathF.Round(min.X + ((width - iconSize.X - gap - nameSize.X) * 0.5f));
            list.AddText(new Vector2(x, MathF.Round(min.Y + ((size.Y - iconSize.Y) * 0.5f))), uint.MaxValue, i, i + icon.Length);
            list.AddText(new Vector2(x + iconSize.X + gap, MathF.Round(min.Y + ((size.Y - nameSize.Y) * 0.5f))), uint.MaxValue, n, n + name.Length);
        }

        return pressed;

        // From violet to cyan, by way of pink at times.
        static Vector4 Hue(float time, float share)
        {
            var wave = 0.5f + (0.5f * MathF.Sin((share * 2.6f) - (time * 0.9f)));
            var pink = 0.5f + (0.5f * MathF.Sin((share * 1.7f) + (time * 0.55f)));
            var color = Vector3.Lerp(new Vector3(0.42f, 0.20f, 0.92f), new Vector3(0.05f, 0.55f, 0.90f), wave);
            return new Vector4(Vector3.Lerp(color, new Vector3(0.88f, 0.22f, 0.62f), pink * 0.55f), 1f);
        }
    }
}
