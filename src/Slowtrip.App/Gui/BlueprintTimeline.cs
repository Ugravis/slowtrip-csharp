using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;

namespace Slowtrip.App.Gui;

/// <summary>Pause button and time bar of a <see cref="BlueprintFilm"/>: pressing or dragging along the bar goes to that moment. Allocation-free.</summary>
internal static unsafe class BlueprintTimeline
{
    /// <summary>Draws it across the current window.</summary>
    public static void Draw(BlueprintFilm film)
    {
        var side = ImGui.GetFrameHeight();
        ImGui.PushID("film"u8);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, Vector2.Zero); // The icon is centred in a square.
        if (ImGui.Button(film.Paused ? LucideIcons.Play : LucideIcons.Pause, new Vector2(side)))
        {
            film.Paused = !film.Paused;
        }

        ImGui.PopStyleVar();
        UiWidgets.Tooltip(UiText.Text(film.Paused ? TextId.BlueprintFilmPlay : TextId.BlueprintFilmPause));

        Span<byte> text = stackalloc byte[24];
        var (now, end) = ((int)film.Time, (int)film.Duration);
        Utf8.TryWrite(text, $"{now / 60}:{now % 60:00} / {end / 60}:{end % 60:00}", out var written);
        fixed (byte* p = text)
        {
            var room = ImGui.CalcTextSize("0:00 / 0:00"u8).X; // The bar keeps its length as digits change.
            var gap = UiTheme.Scaled(10f);
            ImGui.SameLine(0f, gap);
            Bar(film, ImGui.GetContentRegionAvail().X - room - gap, side);
            ImGui.SameLine(0f, gap);
            ImGui.AlignTextToFramePadding();
            ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDimU32);
            ImGui.TextUnformatted(p, p + written);
            ImGui.PopStyleColor();
        }

        ImGui.PopID();
    }

    private static void Bar(BlueprintFilm film, float width, float height)
    {
        var min = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##time"u8, new Vector2(width, height));
        film.Held = ImGui.IsItemActive(); // It waits under the mouse, then goes on.
        if (film.Held)
        {
            film.Seek(film.Duration * Math.Clamp((ImGui.GetMousePos().X - min.X) / width, 0f, 1f));
        }

        var lively = film.Held || ImGui.IsItemHovered();
        var half = UiTheme.Scaled(lively ? 3f : 2f);
        var middle = min.Y + (height * 0.5f);
        var at = min.X + (width * Math.Clamp(film.Time / film.Duration, 0f, 1f));
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(new Vector2(min.X, middle - half), new Vector2(min.X + width, middle + half), ImGui.GetColorU32(BlueprintColors.Line with { W = 0.2f }), half);
        list.AddRectFilled(new Vector2(min.X, middle - half), new Vector2(at, middle + half), ImGui.GetColorU32(BlueprintColors.Line), half);
        list.AddCircleFilled(new Vector2(at, middle), UiTheme.Scaled(lively ? 7f : 5f), ImGui.GetColorU32(Vector4.One), 20);
    }
}
