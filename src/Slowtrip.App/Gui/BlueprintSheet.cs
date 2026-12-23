using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.App.Gui;

/// <summary>Data sheet of a vehicle, then the layers of its hologram, which it hides and shows. Allocation-free.</summary>
internal static class BlueprintSheet
{
    public static void Draw(VehicleBlueprint blueprint, TextId name, ref uint layers, Vector2 at, float width, float maxHeight)
    {
        ImGui.SetNextWindowPos(at);
        ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0f), new Vector2(width, maxHeight)); // Scrolls past that.
        ImGui.PushStyleColor(ImGuiCol.WindowBg, BlueprintColors.Panel);
        if (ImGui.Begin("###blueprint-sheet"u8, BlueprintList.PanelFlags | ImGuiWindowFlags.AlwaysAutoResize))
        {
            ImGui.PushFont(UiFonts.Bold, 0f);
            MenuWidgets.Paragraph(UiText.Text(name));
            ImGui.PopFont();
            Rows(blueprint);
            Header(TextId.BlueprintLayers);
            for (var i = 0; i < VehicleBlueprint.LayerCount; i++)
            {
                Layer((BlueprintLayer)i, ref layers);
            }

            MenuWidgets.Gap(4f);
            ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDimU32);
            MenuWidgets.Paragraph(UiText.Text(TextId.BlueprintHint));
            ImGui.PopStyleColor();
        }

        ImGui.End();
        ImGui.PopStyleColor();
    }

    private static void Rows(VehicleBlueprint blueprint)
    {
        var d = blueprint.Definition;
        var size = blueprint.Size;
        var wheel = d.Axles[0].Wheel;
        var p = d.Powertrain;
        Span<byte> buf = stackalloc byte[48];
        int n;
        Header(TextId.BlueprintDimensions);
        Utf8.TryWrite(buf, $"{size.Z:F2} × {size.X:F2} × {size.Y:F2} m", out n);
        MenuWidgets.ValueRow(UiText.Text(TextId.BlueprintSize), buf[..n]);
        Utf8.TryWrite(buf, $"{d.Wheelbase:F2} m", out n);
        MenuWidgets.ValueRow(UiText.Text(TextId.BlueprintWheelbase), buf[..n]);
        Utf8.TryWrite(buf, $"{d.Axles[0].Track:F2} m", out n);
        MenuWidgets.ValueRow(UiText.Text(TextId.BlueprintTrack), buf[..n]);
        Utf8.TryWrite(buf, $"{blueprint.Clearance * 100f:F0} cm", out n);
        MenuWidgets.ValueRow(UiText.Text(TextId.BlueprintClearance), buf[..n]);
        Utf8.TryWrite(buf, $"Ø {wheel.Radius * 200f:F0} × {wheel.Width * 100f:F0} cm", out n);
        MenuWidgets.ValueRow(UiText.Text(TextId.BlueprintPartWheel), buf[..n]);
        Utf8.TryWrite(buf, $"{d.Mass:F0} kg", out n);
        MenuWidgets.ValueRow(UiText.Text(TextId.BlueprintMass), buf[..n]);

        Header(TextId.BlueprintMechanics);
        Utf8.TryWrite(buf, $"{p.MaxTorque:F0} N·m", out n);
        MenuWidgets.ValueRow(UiText.Text(TextId.BlueprintTorque), buf[..n]);
        Utf8.TryWrite(buf, $"{p.IdleRpm:F0} – {p.MaxRpm:F0}", out n);
        MenuWidgets.ValueRow(UiText.Text(TextId.BlueprintRevs), buf[..n]);
        Utf8.TryWrite(buf, $"{p.Gears.Length}", out n);
        MenuWidgets.ValueRow(UiText.Text(TextId.BlueprintGears), buf[..n]);
        if (blueprint.MaxDrivenWheels > blueprint.DrivenWheels)
        {
            Utf8.TryWrite(buf, $"{d.WheelCount}×{blueprint.DrivenWheels} / {d.WheelCount}×{blueprint.MaxDrivenWheels}", out n);
        }
        else
        {
            Utf8.TryWrite(buf, $"{d.WheelCount}×{blueprint.DrivenWheels}", out n);
        }

        MenuWidgets.ValueRow(UiText.Text(TextId.BlueprintDrive), buf[..n]);

        Header(TextId.BlueprintLayerStorage);
        Utf8.TryWrite(buf, $"{d.Fuel.Capacity:F0} L", out n);
        MenuWidgets.ValueRow(UiText.Text(TextId.HudFuel), buf[..n]);
        Utf8.TryWrite(buf, $"{d.Cargo.MaxWeight:F0} kg · {d.Cargo.MaxVolume} L", out n);
        MenuWidgets.ValueRow(UiText.Text(TextId.HudCargo), buf[..n]);
    }

    private static void Header(TextId title)
    {
        ImGui.Spacing();
        ImGui.PushFont(UiFonts.Bold, 0f);
        ImGui.PushStyleColor(ImGuiCol.Separator, BlueprintColors.Line with { W = 0.35f });
        ImGui.SeparatorText(UiText.Text(title));
        ImGui.PopStyleColor();
        ImGui.PopFont();
    }

    private static void Layer(BlueprintLayer layer, ref uint layers)
    {
        var bit = 1u << (int)layer;
        var shown = (layers & bit) != 0;
        var swatch = MathF.Round(ImGui.GetFontSize() * 0.7f);
        var at = ImGui.GetCursorScreenPos();
        at.Y += MathF.Round((ImGui.GetFrameHeight() - swatch) * 0.5f);
        ImGui.GetWindowDrawList().AddRectFilled(at, at + new Vector2(swatch), ImGui.GetColorU32(new Vector4(BlueprintColors.Of(layer), shown ? 1f : 0.3f)), UiTheme.Scaled(2f));
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + swatch + UiTheme.Scaled(8f));
        if (UiWidgets.Checkbox(UiText.Label(UiNames.BlueprintLayer(layer)), ref shown, textColor: shown ? 0u : UiTheme.TextDimU32))
        {
            layers ^= bit;
        }
    }
}
