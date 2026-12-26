using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Sim.Cargo;

namespace Slowtrip.App.Gui;

/// <summary>
/// What the driven vehicle carries, in the left column: how full it is (<see cref="CargoGauge"/>), which limit is reached if any,
/// and the goods, kind by kind, with their weight. Allocation-free.
/// </summary>
public static class CargoHud
{
    private const float ListGap = 4f;
    private const float IconSize = 12f;
    private const float ListScale = 0.86f; // The longest name fits next to its weight.

    /// <summary>Draws the panel in the left column (<see cref="HudPanel.BeginColumn"/>).</summary>
    /// <param name="taken">A trailer's gooseneck stands in the bed: no goods.</param>
    public static void Draw(CargoHold hold, bool taken)
    {
        if (HudPanel.Begin("hud-cargo"u8, TextId.HudCargo))
        {
            if (taken)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDim);
                ImGui.TextUnformatted(UiText.Text(TextId.CargoBedTaken));
                ImGui.PopStyleColor();
            }
            else
            {
                DrawHold(hold);
            }
        }

        HudPanel.End();
    }

    /// <summary>What goes in the panel: also part of a trailer's (<see cref="TrailerHud"/>).</summary>
    public static void DrawHold(CargoHold hold)
    {
        var width = UiTheme.Scaled(UiTheme.HudPanelWidth);
        CargoGauge.Draw(hold, width);
        if (hold.VolumeFull || hold.WeightFull)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.DangerHovered);
            ImGui.TextUnformatted(UiText.Text(hold.WeightFull ? TextId.CargoWeightFull : TextId.CargoVolumeFull));
            ImGui.PopStyleColor();
        }

        ImGui.Dummy(new Vector2(0f, UiTheme.Scaled(ListGap) - ImGui.GetStyle().ItemSpacing.Y));
        ImGui.PushFont(UiFonts.Regular, UiFonts.Size * ListScale);
        DrawGoods(hold.Contents, width);
        ImGui.PopFont();
    }

    private static void DrawGoods(CargoStock goods, float width)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDim);
        if (goods.Units == 0)
        {
            ImGui.TextUnformatted(UiText.Text(TextId.CargoEmpty));
        }

        Span<byte> buf = stackalloc byte[96];
        var left = ImGui.GetCursorPosX();
        for (var i = 0; i < CargoCatalog.Count; i++)
        {
            var kind = (CargoKind)i;
            var units = goods[kind];
            if (units == 0)
            {
                continue;
            }

            CargoIcon.Draw(kind, UiTheme.Scaled(IconSize), ImGui.GetTextLineHeight());
            ImGuiText.Line(buf, $"{units}× {UiText.Text(UiNames.Cargo(kind))}");
            Utf8.TryWrite(buf, $"{units * CargoCatalog.Of(kind).Weight} kg\0", out var n);
            ReadOnlySpan<byte> weight = buf[..(n - 1)];
            ImGui.SameLine();
            ImGui.SetCursorPosX(left + width - InteractionPrompt.TextSize(weight).X);
            ImGui.TextUnformatted(weight);
        }

        ImGui.PopStyleColor();
    }
}
