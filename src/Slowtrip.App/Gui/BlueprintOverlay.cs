using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Render.Holograms;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.App.Gui;

/// <summary>Over a hologram, under the panels: its dimensions, the names of its parts, the one pointed at. Allocation-free.</summary>
internal static unsafe class BlueprintOverlay
{
    private const float Near = 0.35f; // m from the vehicle to the first row of dimensions...
    public const float Far = 0.8f; // ...and to the second.

    /// <summary>Room the dimensions take round the vehicle, m, both sides together.</summary>
    public const float DimensionRoom = 2f * Far;

    /// <summary>How much the dimensions and their grid show, 0 to 1: they measure it assembled.</summary>
    public static float Assembled(float explode) => 1f - Math.Clamp(explode * 4f, 0f, 1f);

    /// <param name="name">Of the vehicle, over its hologram; null for none.</param>
    /// <param name="rig">What it stands in, null when alone...</param>
    /// <param name="partner">...with that one, whose dimensions and names are drawn along with its own.</param>
    public static void Draw(BlueprintStage stage, in BlueprintOptions options, float explode, TextId? name, Vector4 nameColor, BlueprintRig? rig = null, BlueprintStage? partner = null)
    {
        var list = ImGui.GetBackgroundDrawList();
        var (min, max) = (stage.Min, stage.Max);
        list.PushClipRect(min, max);
        if (options.Dimensions && stage.Formed)
        {
            DrawDimensions(list, stage, partner, rig?.Size ?? stage.Blueprint.Size, rig?.Middle ?? stage.Blueprint.Middle, Assembled(explode));
        }

        if (stage.GridShown > 0f)
        {
            DrawScale(list, stage);
        }

        if (options.Labels && stage.Formed)
        {
            stage.Labels.Draw(list, stage, partner, options.Kinds, explode);
        }

        var pointed = stage.Hovered >= 0 ? stage : partner;
        if (pointed is { Hovered: >= 0 })
        {
            DrawCallout(list, pointed, pointed.Blueprint.Parts[pointed.Hovered], explode);
        }

        if (name is { } title)
        {
            var text = UiText.Text(title);
            fixed (byte* p = text)
            {
                var width = ImGui.CalcTextSize(p, p + text.Length).X;
                list.AddText(new Vector2(MathF.Round(stage.Center.X - (width * 0.5f)), min.Y + UiTheme.Scaled(6f)), ImGui.GetColorU32(nameColor), p, p + text.Length);
            }
        }

        list.PopClipRect();
    }

    /// <param name="size">Overall width, height and length.</param>
    /// <param name="middle">Of the length, on the ground.</param>
    private static void DrawDimensions(ImDrawListPtr list, BlueprintStage stage, BlueprintStage? partner, Vector3 size, Vector3 middle, float alpha)
    {
        if (alpha <= 0.01f)
        {
            return;
        }

        var view = stage.View;
        var half = size * 0.5f;
        var side = view.Eye.X < 0f ? -1f : 1f; // On the ground, on the eye's side of the vehicle.
        var end = view.Eye.Z < middle.Z ? -1f : 1f;
        var last = partner != null && (partner.Placement.M43 - stage.Placement.M43) * end > 0f ? partner : stage; // The one at that end.
        var axle = end < 0f ? last.Blueprint.Definition.Axles[0] : last.Blueprint.Definition.Axles[^1];
        var drop = view.Flatness; // In a plan from the side, rows on the ground would hide each other: they go down instead.
        var near = new Vector3(0f, -Near * drop, 0f);
        var far = new Vector3(0f, -Far * drop, 0f);
        var apart = 0.2f * (1f - view.Flatness); // Values of two rows, off the middle in opposite directions: they never meet.
        Span<byte> buf = stackalloc byte[24];

        var x = side * half.X;
        Utf8.TryWrite(buf, $"{size.Z:F2} m", out var n);
        Dimension(list, view, new Vector3(x, 0f, middle.Z - half.Z), new Vector3(x, 0f, middle.Z + half.Z), new Vector3(side * Far, 0f, 0f) + far, buf[..n], 0.5f + apart, alpha);
        Wheelbase(stage, buf);
        if (partner != null)
        {
            Wheelbase(partner, buf);
        }

        var z = middle.Z + (end * half.Z);
        Utf8.TryWrite(buf, $"{size.X:F2} m", out n);
        Dimension(list, view, new Vector3(-half.X, 0f, z), new Vector3(half.X, 0f, z), new Vector3(0f, 0f, end * Far) + far, buf[..n], 0.5f + apart, alpha);
        if (axle.Track > 0f)
        {
            Utf8.TryWrite(buf, $"{axle.Track:F2} m", out n);
            Dimension(list, view, new Vector3(-axle.Track * 0.5f, 0f, z), new Vector3(axle.Track * 0.5f, 0f, z), new Vector3(0f, 0f, end * Near) + near, buf[..n], 0.5f - apart, alpha);
        }

        var corner = new Vector3(-side * half.X, 0f, z); // The other corner: clear of the rest.
        Utf8.TryWrite(buf, $"{size.Y:F2} m", out n);
        Dimension(list, view, corner, corner with { Y = size.Y }, new Vector3(-side * Near, 0f, end * Near), buf[..n], 0.5f, alpha);

        void Wheelbase(BlueprintStage of, Span<byte> text)
        {
            var d = of.Blueprint.Definition;
            var axles = d.Axles;
            if (axles.Length < 2)
            {
                return;
            }

            Utf8.TryWrite(text, $"{d.AxleBase:F2} m", out var written);
            var (from, to) = d.Articulation != null ? (of.Placement.M43 - d.SupportForward(0), of.Placement.M43 - d.SupportForward(axles.Length - 1))
                : (of.Placement.M43 - axles[0].Forward, of.Placement.M43 - axles[^1].Forward);
            Dimension(list, view, new Vector3(x, 0f, from), new Vector3(x, 0f, to), new Vector3(side * Near, 0f, 0f) + near, text[..written], 0.5f - apart, alpha);
        }
    }

    /// <summary>Metres along the top and the right of the graph paper, from the edges of the vehicle, and what its smallest squares measure.</summary>
    private static void DrawScale(ImDrawListPtr list, BlueprintStage stage)
    {
        var view = stage.View;
        var (min, max, origin) = (stage.Grid.Min, stage.Grid.Max, stage.GridOrigin);
        var towards = Vector3.Normalize(view.Eye - origin);

        // The sheet that faces the eye: its corner at the top left, across to the right, down.
        var (corner, across, down, zero) = MathF.Abs(towards.Y) > 0.7f ? (new Vector3(max.X, 0f, min.Z), Vector3.UnitZ, -Vector3.UnitX, new Vector2(-min.Z, max.X))
            : MathF.Abs(towards.X) > 0.7f ? (new Vector3(max.X, max.Y, min.Z), Vector3.UnitZ, -Vector3.UnitY, new Vector2(-min.Z, max.Y))
            : (new Vector3(max.X, max.Y, max.Z), -Vector3.UnitX, -Vector3.UnitY, new Vector2(max.X, max.Y));
        var extent = max - min;
        var width = MathF.Abs(Vector3.Dot(extent, across));
        var upright = down.Y != 0f; // Heights go up from the ground, the rest down from the edge of the vehicle.
        var rows = upright ? max.Y : -min.X;
        corner += origin;
        var color = ImGui.GetColorU32(BlueprintColors.Line with { W = 0.6f * stage.GridShown });
        var gap = UiTheme.Scaled(5f);
        Span<byte> buf = stackalloc byte[16];

        var last = (int)(width - zero.X + 0.01f);
        for (var i = 0; i <= last; i++)
        {
            Number(buf, i, i == last, corner + (across * (zero.X + i)), new Vector2(0.5f, 1f), new Vector2(0f, -gap));
        }

        last = (int)(rows + 0.01f);
        for (var i = 0; i <= last; i++)
        {
            Number(buf, i, i == last, corner + (across * width) + (down * (upright ? zero.Y - i : zero.Y + i)), new Vector2(0f, 0.5f), new Vector2(gap, 0f));
        }

        // One square, at its size, over the corner.
        var square = stage.GridFine > 0.5f ? GridHologram.Fine : GridHologram.Half;
        if (!view.Project(corner, out var at) || !view.Project(corner + (across * square), out var next))
        {
            return;
        }

        var side = Vector2.Distance(at, next);
        var text = square == GridHologram.Fine ? "= 10 cm"u8 : "= 50 cm"u8;
        fixed (byte* p = text)
        {
            var size = ImGui.CalcTextSize(p, p + text.Length);
            var line = MathF.Max(size.Y, side);
            var top = at.Y - (2f * gap) - ImGui.GetFontSize() - line; // Over the row of numbers.
            var box = new Vector2(at.X, top + ((line - side) * 0.5f));
            list.AddRect(box, box + new Vector2(side), color);
            list.AddText(new Vector2(MathF.Round(at.X + side + gap), MathF.Round(top + ((line - size.Y) * 0.5f))), color, p, p + text.Length);
        }

        void Number(Span<byte> text, int metres, bool unit, Vector3 point, Vector2 pivot, Vector2 offset)
        {
            var written = 0;
            _ = unit ? Utf8.TryWrite(text, $"{metres} m", out written) : Utf8.TryWrite(text, $"{metres}", out written);
            if (!view.Project(point, out var place))
            {
                return;
            }

            fixed (byte* p = text)
            {
                var size = ImGui.CalcTextSize(p, p + written);
                place += offset - (size * pivot);
                list.AddText(new Vector2(MathF.Round(place.X), MathF.Round(place.Y)), color, p, p + written);
            }
        }
    }

    /// <summary>A measure from <paramref name="a"/> to <paramref name="b"/>, drawn <paramref name="offset"/> away. Seen end-on, it is left out.</summary>
    /// <param name="place">Of the value along the line, 0 to 1.</param>
    private static void Dimension(ImDrawListPtr list, HologramView view, Vector3 a, Vector3 b, Vector3 offset, ReadOnlySpan<byte> text, float place, float alpha)
    {
        if (!view.Project(a, out var fromA) || !view.Project(b, out var fromB) || !view.Project(a + offset, out var toA) || !view.Project(b + offset, out var toB))
        {
            return;
        }

        fixed (byte* p = text)
        {
            var size = ImGui.CalcTextSize(p, p + text.Length);
            var along = toB - toA;
            var length = along.Length();
            alpha *= Math.Clamp((length - (size.X * 0.8f)) / (size.X * 0.4f), 0f, 1f);
            if (alpha <= 0.01f)
            {
                return;
            }

            along /= length;
            var color = ImGui.GetColorU32(BlueprintColors.Dimension with { W = alpha });
            var faint = ImGui.GetColorU32(BlueprintColors.Dimension with { W = alpha * 0.35f });
            var thickness = MathF.Max(1f, UiTheme.Scaled(1f));
            list.AddLine(fromA, toA, faint, thickness);
            list.AddLine(fromB, toB, faint, thickness);
            list.AddLine(toA, toB, color, thickness);
            Arrow(toA, along);
            Arrow(toB, -along);

            var middle = Vector2.Lerp(toA, toB, place);
            var pad = new Vector2(UiTheme.Scaled(4f), UiTheme.Scaled(1f));
            var at = new Vector2(MathF.Round(middle.X - (size.X * 0.5f)), MathF.Round(middle.Y - (size.Y * 0.5f)));
            list.AddRectFilled(at - pad, at + size + pad, ImGui.GetColorU32(new Vector4(HologramRenderer.Background, alpha)), UiTheme.Scaled(3f));
            list.AddText(at, color, p, p + text.Length);

            void Arrow(Vector2 tip, Vector2 inward)
            {
                var back = tip + (inward * UiTheme.Scaled(8f));
                var across = new Vector2(-inward.Y, inward.X) * UiTheme.Scaled(3f);
                list.AddTriangleFilled(tip, back + across, back - across, color);
            }
        }
    }

    /// <summary>A line from the part to its name and what is worth knowing of it.</summary>
    private static void DrawCallout(ImDrawListPtr list, BlueprintStage stage, in BlueprintPart part, float explode)
    {
        var (min, max) = (stage.Min, stage.Max);
        if (!stage.View.Project(stage.CenterOf(part, explode), out var anchor))
        {
            return;
        }

        Span<byte> buf = stackalloc byte[96];
        var detail = buf[..Detail(buf, stage, part)];
        var name = UiText.Text(BlueprintPart.LayerOf(part.Kind) == BlueprintLayer.Body ? UiNames.BlueprintLayer(BlueprintLayer.Body) : UiNames.BlueprintPart(stage.Blueprint.Definition, part.Kind));
        var pad = new Vector2(UiTheme.Scaled(10f), UiTheme.Scaled(7f));
        fixed (byte* n = name)
        fixed (byte* t = buf)
        {
            var nameSize = ImGui.CalcTextSize(n, n + name.Length);
            var detailSize = detail.IsEmpty ? Vector2.Zero : ImGui.CalcTextSize(t, t + detail.Length);
            var size = new Vector2(MathF.Max(nameSize.X, detailSize.X), nameSize.Y + (detail.IsEmpty ? 0f : detailSize.Y + UiTheme.Scaled(3f))) + (2f * pad);

            // Away from the middle, so that it hides little of the vehicle.
            var right = anchor.X >= stage.Center.X;
            var reach = new Vector2(UiTheme.Scaled(70f), -UiTheme.Scaled(80f));
            var at = anchor + new Vector2(right ? reach.X : -reach.X - size.X, reach.Y - size.Y);
            var room = Vector2.Max(min, max - size);
            at = Vector2.Clamp(at, min, room);
            at = new Vector2(MathF.Round(at.X), MathF.Round(at.Y));
            var color = ImGui.GetColorU32(new Vector4(BlueprintColors.Of(part.Kind), 1f));
            var foot = new Vector2(right ? at.X : at.X + size.X, at.Y + size.Y);
            list.AddLine(anchor, foot, color, UiTheme.Scaled(1.2f));
            list.AddCircleFilled(anchor, UiTheme.Scaled(3f), color, 12);
            list.AddRectFilled(at, at + size, ImGui.GetColorU32(BlueprintColors.Panel with { W = 0.94f }));
            list.AddLine(new Vector2(at.X, at.Y + size.Y), at + size, color, UiTheme.Scaled(1.5f));
            list.AddText(at + pad, UiTheme.TextU32, n, n + name.Length);
            if (!detail.IsEmpty)
            {
                list.AddText(at + pad + new Vector2(0f, nameSize.Y + UiTheme.Scaled(3f)), UiTheme.TextDimU32, t, t + detail.Length);
            }
        }
    }

    /// <summary>Writes a part's figures; returns their length, 0 for none.</summary>
    private static int Detail(Span<byte> buf, BlueprintStage stage, in BlueprintPart part)
    {
        var blueprint = stage.Blueprint;
        var d = blueprint.Definition;
        var p = d.Powertrain;
        var written = 0;
        switch (part.Kind)
        {
            case BlueprintPartKind.Cranks:
                Utf8.TryWrite(buf, $"{d.Cycle!.Pedals!.Crank.Length * 1000f:F0} mm · {d.Cycle.Pedals.Power:F0} W", out written);
                break;
            case BlueprintPartKind.Chain when d.Cycle!.Pedals is { } pedals:
                Utf8.TryWrite(buf, $"{pedals.Gears.Length} · {pedals.Gears[0]:F2} – {pedals.Gears[^1]:F2}", out written);
                break;
            case BlueprintPartKind.Handlebar:
                Utf8.TryWrite(buf, $"{d.Cycle!.Handlebar.HalfWidth * 200f:F0} cm", out written);
                break;
            case BlueprintPartKind.Fork when d.Cycle!.Frame.SuspensionFork:
                Utf8.TryWrite(buf, $"{d.Axles[0].Suspension.Travel * 1000f:F0} mm", out written);
                break;
            case BlueprintPartKind.Engine:
                Utf8.TryWrite(buf, $"{d.PeakTorque:F0} N·m · {p.PeakTorqueRpm:F0} rpm", out written);
                break;
            case BlueprintPartKind.Gearbox when p.Hydrostatic is { } hydrostatic:
                Utf8.TryWrite(buf, $"{UiText.Text(TextId.BlueprintHydrostatic)} · {hydrostatic.Pull / 1000f:F0} kN", out written);
                break;
            case BlueprintPartKind.Gearbox:
                Utf8.TryWrite(buf, $"{p.Gears.Length} · {p.Gears[0]:F2} – {p.Gears[^1]:F2}", out written);
                break;
            case BlueprintPartKind.TransferCase when d.Driveline.LowRangeRatio > 0f:
                Utf8.TryWrite(buf, $"1.00 / {d.Driveline.LowRangeRatio:F2}", out written);
                break;
            case BlueprintPartKind.Differential:
                Utf8.TryWrite(buf, $"{p.FinalDrive:F2}:1", out written);
                break;
            case BlueprintPartKind.Propshaft:
                ref readonly var shaft = ref blueprint.Shafts[part.Index];
                Utf8.TryWrite(buf, $"{Vector3.Distance(shaft.Start, shaft.End):F2} m", out written);
                break;
            case BlueprintPartKind.SteeringUnit:
                var steering = UiText.Text(UiNames.Steering(d.Tracks!.Steering));
                steering.CopyTo(buf);
                written = steering.Length;
                break;
            case BlueprintPartKind.Track when d.BogieTracks is { } worn:
                Utf8.TryWrite(buf, $"{worn.Width * 100f:F0} cm", out written);
                break;
            case BlueprintPartKind.Track:
                Utf8.TryWrite(buf, $"{d.Tracks!.BeltWidth * 100f:F0} cm · {UiText.Text(UiNames.Material(d.Tracks.Material))}", out written);
                break;
            case BlueprintPartKind.TrackWheel:
                Utf8.TryWrite(buf, $"Ø {part.HalfExtents.Y * 200f:F0} cm", out written);
                break;
            case BlueprintPartKind.Wheel when d.Tracks != null:
                Utf8.TryWrite(buf, $"Ø {d.Axles[part.Index / 2].Wheel.Radius * 200f:F0} cm", out written);
                break;
            case BlueprintPartKind.Wheel:
                Utf8.TryWrite(buf, $"Ø {d.Axles[part.Index / 2].Wheel.RimFlangeRadius * 200f:F0} cm", out written);
                break;
            case BlueprintPartKind.HalfShaft:
                Utf8.TryWrite(buf, $"{part.HalfExtents.X * 2f:F2} m", out written);
                break;
            case BlueprintPartKind.AxleBeam:
                Utf8.TryWrite(buf, $"{d.Axles[part.Index].Track:F2} m", out written);
                break;
            case BlueprintPartKind.Tire:
                var wheel = d.Axles[part.Index / 2].Wheel;
                Utf8.TryWrite(buf, $"Ø {wheel.Radius * 200f:F0} × {wheel.Width * 100f:F0} cm", out written);
                break;
            case BlueprintPartKind.Suspension:
                var s = d.Axles[part.Index].Suspension;
                var kind = UiText.Text(UiNames.Suspension(d, s.Kind));
                if (s.Kind is SuspensionKind.OscillatingAxle or SuspensionKind.WheelBogie)
                {
                    kind.CopyTo(buf);
                    Utf8.TryWrite(buf[kind.Length..], $" · ±{s.Swing:F0}°", out var swing);
                    written = kind.Length + swing;
                    break;
                }

                if (s.IsUnsprung)
                {
                    kind.CopyTo(buf);
                    written = kind.Length;
                    break;
                }

                var spring = UiText.Text(UiNames.Spring(s.Spring));
                kind.CopyTo(buf);
                " · "u8.CopyTo(buf[kind.Length..]);
                written = kind.Length + " · "u8.Length;
                spring.CopyTo(buf[written..]);
                written += spring.Length;
                Utf8.TryWrite(buf[written..], $" · {s.Travel * 100f:F0} cm", out var more);
                written += more;
                break;
            case BlueprintPartKind.FuelTank:
                Utf8.TryWrite(buf, $"{d.Fuel.Capacity * d.Fuel.Tanks[part.Index].Volume / d.Fuel.ShapeVolume:F0} L", out written);
                break;
            case BlueprintPartKind.Cargo:
                Utf8.TryWrite(buf, $"{d.Cargo.MaxWeight:F0} kg · {d.Cargo.MaxVolume} L", out written);
                break;
            case BlueprintPartKind.Winch:
                var winch = d.Winches[part.Index];
                Utf8.TryWrite(buf, $"{winch.Pull / 1000f:F0} kN · {winch.CableLength:F0} m", out written);
                break;
            case BlueprintPartKind.Hitch:
                written = Copy(UiText.Text(UiNames.Hitch(d.Hitches[part.Index].Kind)), buf);
                break;
            case BlueprintPartKind.Coupler:
                written = Copy(UiText.Text(UiNames.Coupling(d.Trailer!.Coupling)), buf);
                break;
            case BlueprintPartKind.Deck:
                Utf8.TryWrite(buf, $"{d.Trailer!.Deck!.MaxWeight} kg", out written);
                break;
            case BlueprintPartKind.Ramp when part.Index < 2:
                Utf8.TryWrite(buf, $"{d.Trailer!.Deck!.Ramps.Length:F2} m", out written);
                break;
            case BlueprintPartKind.CenterOfMass:
                Utf8.TryWrite(buf, $"{stage.CenterOfMass.Y:F2} m", out written);
                break;
        }

        return written;
    }

    private static int Copy(ReadOnlySpan<byte> text, Span<byte> to)
    {
        text.CopyTo(to);
        return text.Length;
    }
}
