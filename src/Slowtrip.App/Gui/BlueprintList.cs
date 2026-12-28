using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.App.Vehicles;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>The vehicles as small side views, all to one scale, under a search field and filters; and the way out. Allocation-free.</summary>
internal static unsafe class BlueprintList
{
    /// <summary>Of the panels over the hologram.</summary>
    public const ImGuiWindowFlags PanelFlags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove
        | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav;

    private const float PointsPerMeter = 14f; // Unscaled, as the ones below.
    private const float Pad = 7f;
    private const float Footer = 48f;

    /// <returns>True when Back is pressed.</returns>
    /// <param name="compared">Vehicle beside the selected one, -1 for none.</param>
    /// <param name="picked">Vehicle clicked, -1 for none.</param>
    /// <param name="toCompare">Vehicle whose compare button is clicked, -1 for none.</param>
    public static bool Draw(VehicleCatalog catalog, BlueprintFilter filter, int selected, int compared, Vector2 at, float width, float height, out int picked, out int toCompare)
    {
        picked = toCompare = -1;
        var back = false;
        ImGui.SetNextWindowPos(at);
        ImGui.SetNextWindowSize(new Vector2(width, height));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, BlueprintColors.Panel);
        if (ImGui.Begin("###blueprint-list"u8, PanelFlags))
        {
            MenuWidgets.Title(UiText.Text(TextId.BlueprintTitle), 1.4f);
            MenuWidgets.Gap(4f);
            BlueprintFilterBar.Draw(filter);
            MenuWidgets.Gap(2f);
            if (ImGui.BeginChild("##vehicles"u8, new Vector2(0f, -UiTheme.Scaled(Footer)), ImGuiChildFlags.None, ImGuiWindowFlags.NoNav))
            {
                var none = true;
                var section = (BlueprintSection)(-1);
                foreach (var i in filter.Order)
                {
                    if (!filter.Accepts(i))
                    {
                        continue;
                    }

                    var name = UiText.Text(catalog.NameOf(catalog.All[i]));
                    none = false;
                    if (section != filter.SectionOf(i))
                    {
                        section = filter.SectionOf(i);
                        ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDimU32);
                        ImGui.SeparatorText(UiText.Text(section switch
                        {
                            BlueprintSection.Trailers => TextId.BlueprintTrailers,
                            BlueprintSection.Cycles => TextId.BlueprintCycles,
                            _ => TextId.BlueprintVehicles,
                        }));
                        ImGui.PopStyleColor();
                    }

                    ImGui.PushID(i);
                    if (Item(catalog.All[i], name, i == selected, i == compared, out var compare))
                    {
                        picked = i;
                    }

                    toCompare = compare ? i : toCompare;
                    ImGui.PopID();
                }

                if (none)
                {
                    MenuWidgets.Centered(UiText.Text(TextId.BlueprintNoVehicle), UiTheme.TextDimU32);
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

    /// <returns>True when clicked, but on its compare button (<paramref name="compare"/>).</returns>
    private static bool Item(VehicleDefinition d, ReadOnlySpan<byte> name, bool selected, bool compared, out bool compare)
    {
        var scale = UiTheme.Scaled(PointsPerMeter);
        var pad = UiTheme.Scaled(Pad);
        var line = ImGui.GetFrameHeight(); // TruncatedText sits on a framed row.
        var drawing = (d.Trailer?.Deck is { Ramps.Stow: RampStow.Upright } upright ? d.Chassis.BeltHeight + upright.Ramps.Length : d.Chassis.OverallHeight) * scale;
        var size = new Vector2(ImGui.GetContentRegionAvail().X, (3f * pad) + line + drawing);
        var min = ImGui.GetCursorScreenPos();
        var hovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) && // Pressing the row must not unhover its button.
             ImGui.IsMouseHoveringRect(min, min + size);
        var list = ImGui.GetWindowDrawList();
        var tint = compared ? BlueprintColors.Dimension : BlueprintColors.Line;
        var shown = selected || compared;
        if (shown || hovered)
        {
            var fill = tint with { W = shown ? 0.16f : 0.07f };
            list.AddRectFilled(min, min + size, ImGui.GetColorU32(fill), UiTheme.Scaled(4f));
        }

        if (shown)
        {
            list.AddRectFilled(min, new Vector2(min.X + UiTheme.Scaled(3f), min.Y + size.Y), ImGui.GetColorU32(tint), UiTheme.Scaled(2f));
        }

        Span<byte> mass = stackalloc byte[16];
        var written = 0;
        if (d.Cycle != null)
        {
            Utf8.TryWrite(mass, $"{d.Mass:0.#} kg", out written);
        }
        else
        {
            Utf8.TryWrite(mass, $"{d.Mass / 1000f:F1} t", out written);
        }

        fixed (byte* m = mass)
        {
            var massWidth = ImGui.CalcTextSize(m, m + written).X;
            list.AddText(new Vector2(min.X + size.X - pad - massWidth, min.Y + pad + ImGui.GetStyle().FramePadding.Y), UiTheme.TextDimU32, m, m + written);
            ImGui.SetCursorScreenPos(min + new Vector2(1.6f * pad, pad));
            UiWidgets.TruncatedText(name, size.X - massWidth - (4f * pad), shown ? UiTheme.TextU32 : UiTheme.TextDimU32);
        }

        var color = ImGui.GetColorU32(tint with { W = shown ? 1f : hovered ? 0.8f : 0.5f });
        SideView(list, d, new Vector2(min.X + (1.6f * pad), min.Y + size.Y - pad), scale, color);

        // Compare button, bottom right: part of the row, told apart by where the mouse is.
        var button = ImGui.GetFrameHeight();
        var corner = min + size - new Vector2(button + (pad * 0.5f));
        var onButton = !selected && hovered && ImGui.IsMouseHoveringRect(corner, corner + new Vector2(button));
        if (!selected)
        {
            if (compared || onButton)
            {
                list.AddRectFilled(corner, corner + new Vector2(button), ImGui.GetColorU32(BlueprintColors.Dimension with { W = onButton ? 0.35f : 0.2f }), UiTheme.Scaled(3f));
            }

            var icon = LucideIcons.Columns;
            fixed (byte* p = icon)
            {
                var glyph = ImGui.CalcTextSize(p, p + icon.Length);
                list.AddText(corner + ((new Vector2(button) - glyph) * 0.5f), compared || onButton ? ImGui.GetColorU32(BlueprintColors.Dimension) : UiTheme.TextDimU32, p, p + icon.Length);
            }
        }

        ImGui.SetCursorScreenPos(min);
        var clicked = ImGui.InvisibleButton("##vehicle"u8, size); // Last: the whole row, name included.
        if (onButton)
        {
            UiWidgets.Tooltip(UiText.Text(compared ? TextId.BlueprintCompareStop : TextId.BlueprintCompare));
        }

        compare = clicked && onButton;
        return clicked && !onButton;
    }

    /// <summary>Side view, front on the left, standing on <paramref name="origin"/>'s height.</summary>
    private static void SideView(ImDrawListPtr list, VehicleDefinition d, Vector2 origin, float scale, uint color)
    {
        var c = d.Chassis;
        var front = c.BodyForward + (c.Length * 0.5f);
        front = d.Trailer != null ? MathF.Max(front, d.Trailer.CouplerForward) : d.Tracks != null || d.Articulation != null ? d.FrontEnd : front; // Belts may stick out, the hinged frame may be ahead.
        var thickness = MathF.Max(1f, UiTheme.Scaled(1f));
        if (d.IsOneVolume)
        {
            Van();
        }
        else if (d.Cycle == null)
        {
            Box(c.LowerForward, c.LowerLength, d.BodyBottom, c.BeltHeight);
            if (d.Trailer == null)
            {
                Box(c.BodyForward + c.CabForward, c.CabLength, c.BeltHeight, c.Height);
            }
        }

        if (d.Trailer is { } trailer)
        {
            var legs = trailer.Legs;
            list.AddLine(At(legs.Forward, legs.Top), At(legs.Forward, 0f), color, thickness);
            if (trailer.Coupling.HasDrawbar())
            {
                list.AddLine(At(trailer.DrawbarRoot?.Forward ?? trailer.FrameFront(c), trailer.DrawbarRoot?.Height ?? d.FrameTop), At(trailer.CouplerForward, trailer.CouplerHeight), color, thickness);
            }

            if (c.Neck is { } neck && !d.IsOneVolume)
            {
                Box(neck.RearForward(c) + (neck.Length * 0.5f), neck.Length, neck.Bottom, neck.Top);
            }

            if (trailer.Deck is { Ramps.Stow: RampStow.Upright } deck)
            {
                var rear = c.BodyForward - (c.Length * 0.5f);
                list.AddLine(At(rear, c.BeltHeight), At(rear, c.BeltHeight + deck.Ramps.Length), color, thickness);
            }
        }

        if (c.BareFrame > 0f)
        {
            Box(c.BodyForward - ((c.Length - c.BareFrame) * 0.5f), c.BareFrame, d.FrameBottom, d.FrameTop);
        }

        foreach (var box in c.Boxes)
        {
            Box(box.Forward, box.Length, box.Bottom, box.Top);
        }

        foreach (var box in (ReadOnlySpan<BodyBoxDefinition>)c.Undercarriage)
        {
            Box(box.Forward, box.Length, box.Bottom, box.Top);
        }

        foreach (var box in (ReadOnlySpan<BodyBoxDefinition>)(d.Articulation?.Boxes ?? []))
        {
            if (box.Offset <= 0f) // Its left side.
            {
                Box(box.Forward, box.Length, box.Bottom, box.Top);
            }
        }

        if (d.Tipper is { Bed: var bed })
        {
            Box(bed.Forward, bed.Length, bed.Bottom, bed.Top);
        }

        if (d.Tracks != null)
        {
            Belt();
        }

        foreach (var axle in d.Axles)
        {
            var center = At(axle.Forward, axle.Wheel.Radius + (d.Tracks?.BeltThickness ?? 0f));
            var radius = axle.Wheel.Radius * scale;
            list.AddCircleFilled(center, radius, ImGui.GetColorU32(BlueprintColors.Panel with { W = 1f }), 20);
            list.AddCircle(center, radius, color, 20, thickness);
            list.AddCircle(center, radius * (d.Cycle != null ? 0.88f : 0.5f), color, 20, thickness);
        }

        if (d.Cycle is { } bike)
        {
            Cycle(bike); // Over its wheels.
        }

        Vector2 At(float forward, float height) => origin + new Vector2((front - forward) * scale, -height * scale);

        void Cycle(CycleDefinition cycle)
        {
            var frame = cycle.Frame;
            var crank = At(-cycle.Middle.Z, cycle.Middle.Y);
            var rear = At(d.Axles[1].Forward, d.Axles[1].Wheel.Radius);
            var seat = At(frame.SeatTop.Forward, frame.SeatTop.Height);
            var (top, bottom) = (At(frame.HeadTop.Forward, frame.HeadTop.Height), At(frame.HeadBottom.Forward, frame.HeadBottom.Height));
            var saddle = At(frame.Saddle.Forward, frame.Saddle.Height);
            Span<(Vector2 A, Vector2 B)> tubes =
            [
                (top, seat), (bottom, crank), (seat, crank), (seat, rear), (crank, rear), (bottom, At(d.Axles[0].Forward, d.Axles[0].Wheel.Radius)),
                (bottom, At(cycle.Handlebar.Forward, cycle.Handlebar.Height)), (seat, saddle),
                (saddle - new Vector2(0.12f * scale, 0f), saddle + new Vector2(0.12f * scale, 0f)),
            ];
            foreach (var (a, b) in tubes)
            {
                list.AddLine(a, b, color, thickness);
            }
        }

        void Belt()
        {
            Span<WheelPose> wheels = stackalloc WheelPose[2 * TrackPath.MostCircles];
            for (var i = 0; i < d.WheelCount; i++)
            {
                wheels[i].Center = TrackPath.RestCenter(d, i);
            }

            Span<TrackCircle> circles = stackalloc TrackCircle[TrackPath.MostCircles];
            Span<Vector2> points = stackalloc Vector2[TrackPath.MostPoints];
            points = points[..TrackPath.Build(circles[..TrackPath.Circles(d, 0, wheels, 0f, circles)], d.Tracks!.BeltThickness, points)];
            foreach (ref var point in points)
            {
                point = At(point.X, point.Y);
            }

            fixed (Vector2* p = points)
            {
                list.AddConcavePolyFilled(p, points.Length, ImGui.GetColorU32(BlueprintColors.Panel with { W = 1f }));
                list.AddPolyline(p, points.Length, color, ImDrawFlags.Closed, thickness);
            }
        }

        // The lines of its left side.
        void Van()
        {
            Span<(Vector3 A, Vector3 B)> outline = stackalloc (Vector3, Vector3)[VanOutline.MostSegments];
            foreach (var (a, b) in outline[..VanOutline.Build(d, outline)])
            {
                if (a.X < 0f && a.X == b.X && a.X == -c.Width * 0.5f)
                {
                    list.AddLine(At(-a.Z, a.Y), At(-b.Z, b.Y), color, thickness);
                }
            }
        }

        void Box(float forward, float length, float bottom, float top) =>
            list.AddRect(At(forward + (length * 0.5f), top), At(forward - (length * 0.5f), bottom), color, UiTheme.Scaled(1.5f), thickness);
    }
}
