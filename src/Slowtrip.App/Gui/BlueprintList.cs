using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.App.Vehicles;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.App.Gui;

/// <summary>Every vehicle as a small side view, all to one scale, and the way out. Allocation-free.</summary>
internal static unsafe class BlueprintList
{
    /// <summary>Of the panels over the hologram.</summary>
    public const ImGuiWindowFlags PanelFlags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove
        | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav;

    private const float PointsPerMeter = 14f; // Unscaled, as the ones below.
    private const float Pad = 7f;
    private const float Footer = 48f;

    /// <returns>True when Back is pressed.</returns>
    /// <param name="picked">Vehicle clicked, -1 for none.</param>
    public static bool Draw(VehicleCatalog catalog, int selected, Vector2 at, float width, float height, out int picked)
    {
        picked = -1;
        var back = false;
        ImGui.SetNextWindowPos(at);
        ImGui.SetNextWindowSize(new Vector2(width, height));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, BlueprintColors.Panel);
        if (ImGui.Begin("###blueprint-list"u8, PanelFlags))
        {
            MenuWidgets.Title(UiText.Text(TextId.BlueprintTitle), 1.4f);
            MenuWidgets.Gap(6f);
            if (ImGui.BeginChild("##vehicles"u8, new Vector2(0f, -UiTheme.Scaled(Footer)), ImGuiChildFlags.None, ImGuiWindowFlags.NoNav))
            {
                for (var i = 0; i < catalog.Definitions.Length; i++)
                {
                    ImGui.PushID(i);
                    if (Item(catalog.Definitions[i], UiText.Text(catalog.NameOf(catalog.Definitions[i])), i == selected))
                    {
                        picked = i;
                    }

                    ImGui.PopID();
                }
            }

            ImGui.EndChild();
            MenuWidgets.Gap(2f);
            back = MenuWidgets.Button(LucideIcons.ArrowLeft, UiText.Label(TextId.MenuBack));
        }

        ImGui.End();
        ImGui.PopStyleColor();
        return back;
    }

    private static bool Item(VehicleDefinition d, ReadOnlySpan<byte> name, bool selected)
    {
        var scale = UiTheme.Scaled(PointsPerMeter);
        var pad = UiTheme.Scaled(Pad);
        var line = ImGui.GetFrameHeight(); // TruncatedText sits on a framed row.
        var drawing = d.Chassis.OverallHeight * scale;
        var size = new Vector2(ImGui.GetContentRegionAvail().X, (3f * pad) + line + drawing);
        var min = ImGui.GetCursorScreenPos();
        var hovered = ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, min + size);
        var list = ImGui.GetWindowDrawList();
        if (selected || hovered)
        {
            var fill = BlueprintColors.Line with { W = selected ? 0.16f : 0.07f };
            list.AddRectFilled(min, min + size, ImGui.GetColorU32(fill), UiTheme.Scaled(4f));
        }

        if (selected)
        {
            list.AddRectFilled(min, new Vector2(min.X + UiTheme.Scaled(3f), min.Y + size.Y), ImGui.GetColorU32(BlueprintColors.Line), UiTheme.Scaled(2f));
        }

        Span<byte> mass = stackalloc byte[16];
        Utf8.TryWrite(mass, $"{d.Mass / 1000f:F1} t", out var written);
        fixed (byte* m = mass)
        {
            var massWidth = ImGui.CalcTextSize(m, m + written).X;
            list.AddText(new Vector2(min.X + size.X - pad - massWidth, min.Y + pad + ImGui.GetStyle().FramePadding.Y), UiTheme.TextDimU32, m, m + written);
            ImGui.SetCursorScreenPos(min + new Vector2(1.6f * pad, pad));
            UiWidgets.TruncatedText(name, size.X - massWidth - (4f * pad), selected ? UiTheme.TextU32 : UiTheme.TextDimU32);
        }

        var color = ImGui.GetColorU32(BlueprintColors.Line with { W = selected ? 1f : hovered ? 0.8f : 0.5f });
        SideView(list, d, new Vector2(min.X + (1.6f * pad), min.Y + size.Y - pad), scale, color);
        ImGui.SetCursorScreenPos(min);
        return ImGui.InvisibleButton("##vehicle"u8, size); // Last: the whole row, name included.
    }

    /// <summary>Side view, front on the left, standing on <paramref name="origin"/>'s height.</summary>
    private static void SideView(ImDrawListPtr list, VehicleDefinition d, Vector2 origin, float scale, uint color)
    {
        var c = d.Chassis;
        var front = c.BodyForward + (c.Length * 0.5f);
        var thickness = MathF.Max(1f, UiTheme.Scaled(1f));
        Box(c.BodyForward, c.Length, d.BodyBottom, c.BeltHeight);
        Box(c.BodyForward + c.CabForward, c.CabLength, c.BeltHeight, c.Height);
        foreach (var box in c.Boxes)
        {
            Box(box.Forward, box.Length, box.Bottom, box.Top);
        }

        foreach (var axle in d.Axles)
        {
            var center = At(axle.Forward, axle.Wheel.Radius);
            var radius = axle.Wheel.Radius * scale;
            list.AddCircleFilled(center, radius, ImGui.GetColorU32(BlueprintColors.Panel with { W = 1f }), 20);
            list.AddCircle(center, radius, color, 20, thickness);
            list.AddCircle(center, radius * 0.5f, color, 12, thickness);
        }

        Vector2 At(float forward, float height) => origin + new Vector2((front - forward) * scale, -height * scale);

        void Box(float forward, float length, float bottom, float top) =>
            list.AddRect(At(forward + (length * 0.5f), top), At(forward - (length * 0.5f), bottom), color, UiTheme.Scaled(1.5f), thickness);
    }
}
