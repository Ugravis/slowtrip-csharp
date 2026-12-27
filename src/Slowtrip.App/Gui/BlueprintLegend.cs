using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.App.Gui;

/// <summary>
/// Legend of the hologram: its layers, which unfold into their kinds of parts. The eye of a row hides and shows it, its
/// name shows it alone, pointing at it brings it out on the hologram. Allocation-free.
/// </summary>
internal sealed unsafe class BlueprintLegend
{
    private static readonly ulong Mechanics = VehicleBlueprint.MaskOf(BlueprintLayer.Engine) | VehicleBlueprint.MaskOf(BlueprintLayer.Drivetrain)
        | VehicleBlueprint.MaskOf(BlueprintLayer.RunningGear);

    private uint _unfolded; // Bit per layer.

    public void Reset() => _unfolded = 0;

    /// <summary>Draws it in the current window.</summary>
    /// <param name="present">Bit per kind of part on stage.</param>
    /// <returns>Bit per kind pointed at.</returns>
    /// <param name="partner">What it is hitched to, whose parts are counted along; null for none.</param>
    public ulong Draw(VehicleBlueprint blueprint, VehicleBlueprint? partner, ulong present, ref BlueprintOptions options)
    {
        var shown = options.Kinds & present;
        if (UiWidgets.Segment(UiText.Label(TextId.BlueprintAll), shown == present, 0, 3))
        {
            options.Kinds = VehicleBlueprint.AllKinds;
        }

        if (UiWidgets.Segment(UiText.Label(TextId.BlueprintMechanics), shown == (Mechanics & present), 1, 3))
        {
            options.Kinds = Mechanics;
        }

        if (UiWidgets.Segment(UiText.Label(TextId.BlueprintNothing), shown == 0, 2, 3))
        {
            options.Kinds = 0;
        }

        MenuWidgets.Gap(2f);
        var pointed = 0UL;
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, 0f));
        for (var i = 0; i < VehicleBlueprint.LayerCount; i++)
        {
            var layer = (BlueprintLayer)i;
            var mask = VehicleBlueprint.MaskOf(layer) & present;
            if (mask == 0)
            {
                continue;
            }

            var several = BitOperations.PopCount(mask) > 1;
            ImGui.PushID(i);
            pointed |= Row(UiText.Text(UiNames.BlueprintLayer(layer)), BlueprintColors.Of(layer), mask, present, 0, several ? i : -1, ref options);
            if (several && (_unfolded & (1u << i)) != 0)
            {
                pointed |= Kinds(blueprint, partner, mask, present, ref options);
            }

            ImGui.PopID();
        }

        ImGui.PopStyleVar();
        MenuWidgets.Gap(4f);
        var ghost = options.Ghost * 100f;
        if (UiWidgets.Slider(UiText.Label(TextId.BlueprintGhost), ref ghost, 0f, 100f, "F0") != SliderResult.None)
        {
            options.Ghost = ghost * 0.01f;
        }

        UiWidgets.Checkbox(UiText.Label(TextId.BlueprintLabels), ref options.Labels);
        return pointed;
    }

    private ulong Kinds(VehicleBlueprint blueprint, VehicleBlueprint? partner, ulong mask, ulong present, ref BlueprintOptions options)
    {
        var pointed = 0UL;
        Span<byte> text = stackalloc byte[64];
        for (var k = 0; k < VehicleBlueprint.KindCount; k++)
        {
            if ((mask & (1UL << k)) == 0)
            {
                continue;
            }

            var kind = (BlueprintPartKind)k;
            scoped var name = UiText.Text(UiNames.BlueprintPart(blueprint.Definition, kind));
            var count = blueprint.CountOf(kind) + (partner?.CountOf(kind) ?? 0);
            if (count > 1 && Utf8.TryWrite(text, $"{name} ×{count}", out var written))
            {
                name = text[..written];
            }

            ImGui.PushID(k);
            pointed |= Row(name, BlueprintColors.Of(kind), 1UL << k, present, 1, -1, ref options);
            ImGui.PopID();
        }

        return pointed;
    }

    /// <param name="layer">Layer the arrow unfolds, -1 for no arrow.</param>
    /// <returns><paramref name="mask"/> if pointed at.</returns>
    private ulong Row(ReadOnlySpan<byte> name, Vector3 color, ulong mask, ulong present, int depth, int layer, ref BlueprintOptions options)
    {
        var height = ImGui.GetFrameHeight();
        var width = ImGui.GetContentRegionAvail().X;
        var min = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton("##row"u8, new Vector2(width, height));
        var hovered = ImGui.IsItemHovered();
        var list = ImGui.GetWindowDrawList();
        if (hovered)
        {
            list.AddRectFilled(min, min + new Vector2(width, height), ImGui.GetColorU32(BlueprintColors.Line with { W = 0.12f }), UiTheme.Scaled(3f));
        }

        var shown = options.Kinds & mask;
        var x = min.X + (depth * UiTheme.Scaled(16f));
        var mouse = ImGui.GetIO().MousePos.X;
        var onArrow = layer >= 0 && mouse < x + height;
        var onEye = mouse >= min.X + width - height;
        if (layer >= 0)
        {
            Icon(list, (_unfolded & (1u << layer)) != 0 ? LucideIcons.ChevronDown : LucideIcons.ChevronRight, x, min.Y, height, hovered && onArrow ? UiTheme.TextU32 : UiTheme.TextDimU32);
        }

        x += height;
        var swatch = MathF.Round(ImGui.GetFontSize() * (depth == 0 ? 0.7f : 0.5f));
        var corner = new Vector2(x, min.Y + MathF.Round((height - swatch) * 0.5f));
        list.AddRectFilled(corner, corner + new Vector2(swatch), ImGui.GetColorU32(new Vector4(color, shown != 0 ? 1f : 0.3f)), UiTheme.Scaled(2f));
        x += UiTheme.Scaled(18f);
        fixed (byte* p = name)
        {
            list.AddText(new Vector2(x, min.Y + ImGui.GetStyle().FramePadding.Y), shown != 0 ? UiTheme.TextU32 : UiTheme.TextDimU32, p, p + name.Length);
        }

        var partly = shown != 0 && shown != mask;
        var eye = ImGui.GetColorU32(new Vector4(shown == 0 ? new Vector3(0.45f) : color, hovered && onEye ? 1f : partly ? 0.45f : 0.85f));
        Icon(list, shown != 0 ? LucideIcons.Eye : LucideIcons.EyeOff, min.X + width - height, min.Y, height, eye);
        if (clicked)
        {
            if (onArrow)
            {
                _unfolded ^= 1u << layer;
            }
            else if (onEye)
            {
                options.Kinds = shown == mask ? options.Kinds & ~mask : options.Kinds | mask;
            }
            else
            {
                options.Kinds = (options.Kinds & present) == mask ? VehicleBlueprint.AllKinds : mask;
            }
        }

        return hovered ? mask : 0UL;
    }

    private static void Icon(ImDrawListPtr list, ReadOnlySpan<byte> icon, float x, float y, float size, uint color)
    {
        fixed (byte* p = icon)
        {
            var text = ImGui.CalcTextSize(p, p + icon.Length);
            list.AddText(new Vector2(MathF.Round(x + ((size - text.X) * 0.5f)), MathF.Round(y + ((size - text.Y) * 0.5f))), color, p, p + icon.Length);
        }
    }
}
