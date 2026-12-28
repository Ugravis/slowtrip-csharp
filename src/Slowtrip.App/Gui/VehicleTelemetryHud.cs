using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Render.Vehicles;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>
/// Driving telemetry, stacked on the left: tilt (pitch and roll against the tip-over angles), wheels
/// (load, steer, suspension travel, axle tilt; tires coloured like in the scene, see
/// <see cref="WheelLoadColors"/>) and gearbox (rpm, gear, engine load). Each panel folds; the state
/// lasts for the session only. Drawn with the window's draw list, on whole pixels: allocation-free.
/// </summary>
public static unsafe class VehicleTelemetryHud
{
    // Unscaled sizes.
    private const float TiltRadius = 30f;
    internal const float BarHeight = 6f; // Unscaled.

    // Wheels panel, in units of its reference drawing; scaled to the width left by the load texts.
    private const float WheelWidth = 23f;
    private const float WheelHeight = 52f;
    private const float WheelRounding = 4f;
    private const float WheelToGauge = 12f;
    private const float GaugeWidth = 11f;
    private const float GaugeToChassis = 10f;
    private const float ChassisWidth = 34f;
    private const float AxlePitch = 124f; // Between axle centres.
    private const float TightAxlePitch = 62f; // The same past two axles, within the front or the rear group.
    private const float AxleGroupGap = 32f; // Added between these two groups, a dashed line in its middle.
    private const float Dash = 4f; // Dashes of that line, and gaps between them.
    private const float ChassisOverhang = 10f; // Chassis past the first and last wheels.
    private const float CrossBar = 3f; // Thickness of each axle's cross bar.
    private const float StaticMark = 3f; // Height of the ride-height mark on a gauge.
    private const float FigureScale = 0.85f; // Figure against the room the texts leave: wheels about as tall as their two text lines.
    private const float DrawingWidth = (2f * (WheelWidth + WheelToGauge + GaugeWidth + GaugeToChassis)) + ChassisWidth;

    private const float PitchFullScale = 30f * MathF.PI / 180f; // Pitch that moves the bar to the circle's edge.
    private const float RadToDeg = 180f / MathF.PI;

    private static readonly Vector3 LevelLow = new(0.30f, 0.72f, 0.36f);
    private static readonly Vector3 LevelMid = new(0.96f, 0.68f, 0.10f);
    private static readonly Vector3 LevelHigh = new(0.86f, 0.16f, 0.15f);

    private static readonly uint SteerU32 = Rgb(0x7FB2FF);
    private static readonly uint AxleTiltU32 = Rgb(0xF2C14E);
    private static readonly uint DangerU32 = Rgb(0xDC2626);
    private static readonly uint WhiteU32 = Rgb(0xFFFFFF);
    private static readonly uint GaugeTrackU32 = Rgb(0x5C6270);
    private static readonly uint ChassisU32 = Rgb(0x8A909C);
    private static readonly uint ChassisFillU32 = 0x10FFFFFFu;
    private static readonly uint CrossBarU32 = (Rgb(0x8A909C) & 0x00FFFFFFu) | 0x8C000000u; // 55 % opaque.
    private static readonly uint GaugeFillU32 = Rgb(0xC8CCD4);

    private const float LoadDamping = 0.35f; // Seconds the load gauge takes to follow: gear changes and the rev limiter cut the load many times a second.
    private const float RpmStep = 10f; // The figure moves by this much: readable while the revs waver.
    private const float IdleWaver = 0.015f; // An engine never idles perfectly steady: share of the idle speed, each way.

    private static Vehicle? _loadVehicle; // Whose load the gauge follows.
    private static float _shownLoad;

    private enum Panel
    {
        Tilt,
        Wheels,
        Gearbox,
    }

    /// <summary>Draws the panels in the left column (<see cref="HudPanel.BeginColumn"/>).</summary>
    public static void Draw(Vehicle vehicle)
    {
        DrawPanel("hud-tilt"u8, TextId.HudTilt, Panel.Tilt, vehicle);
        DrawPanel("hud-wheels"u8, TextId.HudWheels, Panel.Wheels, vehicle);
        DrawPanel("hud-gearbox"u8, vehicle.IsPedalled ? TextId.HudPedals : vehicle.Definition.Powertrain.Hydrostatic != null ? TextId.HudHydrostatic : TextId.HudGearbox, Panel.Gearbox, vehicle);
    }

    private static void DrawPanel(ReadOnlySpan<byte> id, TextId title, Panel panel, Vehicle vehicle)
    {
        if (HudPanel.Begin(id, title))
        {
            var width = UiTheme.Scaled(UiTheme.HudPanelWidth);
            var draw = ImGui.GetWindowDrawList();
            var origin = Snap(ImGui.GetCursorScreenPos());
            var used = panel switch
            {
                Panel.Tilt => DrawTilt(draw, vehicle, origin, width),
                Panel.Wheels when vehicle.IsCycle => DrawCycleWheels(draw, vehicle, origin, width),
                Panel.Wheels => DrawWheels(draw, vehicle, origin, width),
                Panel.Gearbox when vehicle.IsPedalled => DrawPedals(draw, vehicle, vehicle.Definition.Cycle!.Pedals!, origin, width),
                _ => DrawGearbox(draw, vehicle, origin, width),
            };
            ImGui.SetCursorScreenPos(origin);
            ImGui.Dummy(new Vector2(width, used));
        }

        HudPanel.End();
    }

    /// <summary>
    /// Circle on the left, with a dashed level line and the vehicle's bar: it rotates with the roll and
    /// rises with the pitch, green to red as either nears its tip-over angle (the roll's marked in white).
    /// Pitch and roll figures on the right.
    /// </summary>
    private static float DrawTilt(ImDrawListPtr draw, Vehicle vehicle, Vector2 origin, float width)
    {
        var r = UiTheme.Scaled(TiltRadius);
        var line = ImGui.GetTextLineHeight();
        var height = MathF.Round(MathF.Max(2f * r, 3f * line) + UiTheme.Scaled(4f));
        var center = Snap(origin + new Vector2(r + UiTheme.Scaled(2f), height * 0.5f));
        vehicle.Attitude(out var pitch, out var roll);

        draw.AddCircleFilled(center, r, UiTheme.FrameU32, 40);
        draw.AddCircle(center, r, UiTheme.BorderU32, 40, 1f);

        // Roll tip-over angles, on the circle's sides.
        var tick = UiTheme.Scaled(6f);
        for (var i = 0; i < 4; i++)
        {
            var side = i < 2 ? -1f : 1f;
            var angle = (i % 2 == 0 ? 1f : -1f) * vehicle.RollTipAngle;
            var dir = new Vector2(side * MathF.Cos(angle), MathF.Sin(angle));
            draw.AddLine(center + (dir * (r - tick)), center + (dir * r), WhiteU32, 2f);
        }

        // Level reference, dashed.
        var dash = MathF.Round(r / 5f);
        for (var x = -r + (dash * 0.5f); x < r - (dash * 0.5f); x += 2f * dash)
        {
            draw.AddLine(Snap(center + new Vector2(x, 0f)), Snap(center + new Vector2(x + dash, 0f)), UiTheme.GuideU32, 1f);
        }

        // Vehicle bar: right side down when it leans right, up when the nose is up.
        var risk = MathF.Max(MathF.Abs(roll) / vehicle.RollTipAngle, MathF.Abs(pitch) / vehicle.PitchTipAngle);
        var lift = Math.Clamp(pitch / PitchFullScale, -1f, 1f) * r * 0.7f;
        var along = new Vector2(MathF.Cos(roll), MathF.Sin(roll)) * (r * 0.72f);
        var mid = center - new Vector2(0f, lift);
        var color = Pack(Level(risk, 0.5f));
        draw.AddLine(mid - along, mid + along, color, UiTheme.Scaled(2f));
        draw.AddCircleFilled(mid, UiTheme.Scaled(2.5f), color, 12);

        var infoX = center.X + r + UiTheme.Scaled(12f);
        var column = (origin.X + width - infoX) * 0.5f;
        var textY = center.Y - (1.5f * line);
        DrawAngle(draw, pitch, TextId.HudPitch, new Vector2(infoX + (column * 0.5f), textY));
        DrawAngle(draw, roll, TextId.HudRoll, new Vector2(infoX + (column * 1.5f), textY));
        return height;
    }

    /// <summary>Three centred lines: degrees (bold), grade in percent, name.</summary>
    private static void DrawAngle(ImDrawListPtr draw, float angle, TextId name, Vector2 at)
    {
        var line = ImGui.GetTextLineHeight();
        Span<byte> buf = stackalloc byte[24];
        var degrees = MathF.Round(angle * RadToDeg);
        Utf8.TryWrite(buf, $"{degrees:+0;-0;0}°", out var n);
        ImGui.PushFont(UiFonts.Bold, 0f);
        Text(draw, buf[..n], at, 0.5f, UiTheme.TextU32);
        ImGui.PopFont();
        var grade = Math.Clamp(MathF.Round(MathF.Abs(MathF.Tan(angle)) * 100f), 0f, 999f);
        Utf8.TryWrite(buf, $"{grade:F0} %", out n);
        Text(draw, buf[..n], at + new Vector2(0f, line), 0.5f, UiTheme.TextDimU32);
        Text(draw, UiText.Text(name), at + new Vector2(0f, 2f * line), 0.5f, UiTheme.TextDimU32);
    }

    /// <summary>
    /// Top view, front first under its label: each wheel turned by its steer and coloured by its load
    /// (grey off the ground), a cross bar from wheel to wheel under the travel gauges (ride height
    /// marked in white), load in kN and steer outside; in the narrow chassis, each axle's name and tilt
    /// against the body. Proportions of the reference drawing, scaled to the room the texts leave.
    /// </summary>
    private static float DrawWheels(ImDrawListPtr draw, Vehicle vehicle, Vector2 origin, float width)
    {
        var d = vehicle.Definition;
        var wheels = vehicle.Wheels;
        var line = ImGui.GetTextLineHeight();
        var space = MathF.Round(UiTheme.Scaled(5f));
        ImGui.PushFont(UiFonts.Bold, 0f);
        var textColumn = MathF.Ceiling(ImGui.CalcTextSize("00.0 kN"u8).X);
        ImGui.PopFont();
        var tiltText = MathF.Ceiling(ImGui.CalcTextSize("+00°"u8).X) + 2f; // Regular, as drawn: the chassis just holds it.

        // Reference proportions, except a chassis at least as wide as an axle's tilt.
        var room = MathF.Max(width - (2f * (textColumn + space)), 0f);
        var k = room / DrawingWidth;
        var chassisWidth = ChassisWidth * k;
        if (chassisWidth < tiltText)
        {
            chassisWidth = MathF.Min(tiltText, room);
            k = (room - chassisWidth) / (DrawingWidth - ChassisWidth);
        }

        k *= FigureScale;
        chassisWidth = MathF.Max(ChassisWidth * k, MathF.Min(tiltText, room));

        var wheelW = MathF.Round(WheelWidth * k);
        var wheelH = MathF.Round(d.Tracks != null ? 1.2f * line : WheelHeight * k); // Many and close together.
        var gaugeW = MathF.Round(GaugeWidth * k);
        var grouped = d.Axles.Length > 2 && d.Tracks == null;
        var fronts = FrontAxles(d);
        var groupGap = grouped ? MathF.Round(AxleGroupGap * k) : 0f;
        var pitch = MathF.Round(grouped ? MathF.Max(TightAxlePitch * k, 2.4f * line) : d.Tracks != null ? 1.5f * line : AxlePitch * k); // Never less than an axle's two texts.
        var overhang = MathF.Round(ChassisOverhang * k);
        var crossBar = MathF.Max(MathF.Round(CrossBar * k), 2f);
        var mark = MathF.Max(MathF.Round(StaticMark * k), 1f);
        var axles = d.Axles.Length;
        var centerX = MathF.Round(origin.X + (width * 0.5f));
        var chassisHalf = MathF.Round(chassisWidth * 0.5f);
        var sideWidth = MathF.Round((WheelWidth + WheelToGauge + GaugeWidth + GaugeToChassis) * k); // Wheel to chassis.
        var leftWheelX = centerX - chassisHalf - sideWidth + (wheelW * 0.5f); // Figure centred; texts follow the wheels.
        var leftGauge = leftWheelX + (wheelW * 0.5f) + MathF.Round(WheelToGauge * k); // Left gauge's left edge.

        // "Front", then the chassis from just before the first wheel to just past the last.
        Text(draw, UiText.Text(TextId.HudFront), new Vector2(centerX, origin.Y), 0.5f, UiTheme.TextDimU32);
        var chassisTop = origin.Y + line + MathF.Round(UiTheme.Scaled(3f));
        var firstRow = chassisTop + overhang + (wheelH * 0.5f);
        var chassisBottom = firstRow + ((axles - 1) * pitch) + groupGap + (wheelH * 0.5f) + overhang;
        var chassisMin = new Vector2(centerX - chassisHalf, chassisTop);
        var chassisMax = new Vector2(centerX + chassisHalf, chassisBottom);
        var chassisRounding = MathF.Round(UiTheme.Scaled(5f));
        if (grouped)
        {
            var dash = MathF.Max(MathF.Round(UiTheme.Scaled(Dash)), 1f);
            var y = MathF.Round(firstRow + ((fronts - 0.5f) * pitch) + (groupGap * 0.5f));
            for (var x = origin.X; x < origin.X + width; x += 2f * dash)
            {
                draw.AddRectFilled(new Vector2(x, y), new Vector2(MathF.Min(x + dash, origin.X + width), y + 1f), UiTheme.TextDimU32);
            }
        }

        draw.AddRectFilled(chassisMin, chassisMax, ChassisFillU32, chassisRounding);
        draw.AddRect(chassisMin, chassisMax, ChassisU32, chassisRounding, ImDrawFlags.None, 1f);

        Span<byte> buf = stackalloc byte[24];
        for (var a = 0; a < axles; a++)
        {
            var axle = d.Axles[a];
            var rowY = firstRow + (a * pitch) + (a < fronts ? 0f : groupGap);

            // Cross bar, wheel to wheel through the chassis, under the gauges.
            var barTop = MathF.Round(rowY - (crossBar * 0.5f));
            draw.AddRectFilled(new Vector2(leftWheelX, barTop), new Vector2((2f * centerX) - leftWheelX, barTop + crossBar), CrossBarU32);

            if (d.Tracks != null)
            {
                Utf8.TryWrite(buf, $"{a + 1}", out var number);
                Text(draw, buf[..number], new Vector2(centerX, rowY - (line * 0.5f)), 0.5f, UiTheme.TextDimU32);
                Row(a, rowY, axle, buf);
                continue;
            }

            // Axle name above the bar, its tilt against the body below (positive when the right wheel rides higher).
            ImGui.PushFont(UiFonts.Bold, 0f);
            Text(draw, AxleName(d, a, buf), new Vector2(centerX, barTop - line), 0.5f, UiTheme.TextDimU32);
            ImGui.PopFont();
            var tilt = MathF.Atan((wheels[(a * 2) + 1].Compression - wheels[a * 2].Compression) / axle.Track);
            Utf8.TryWrite(buf, $"{MathF.Round(tilt * RadToDeg):+0;-0;0}°", out var n);
            Text(draw, buf[..n], new Vector2(centerX, barTop + crossBar), 0.5f, AxleTiltU32);

            Row(a, rowY, axle, buf);
        }

        return chassisBottom + 1f - origin.Y;

        // The two wheels of an axle, their gauges and figures.
        void Row(int a, float rowY, AxleDefinition axle, Span<byte> buf)
        {
            var wheels = vehicle.Wheels;
            var layout = vehicle.Layout;
            for (var side = 0; side < 2; side++)
            {
                var i = (a * 2) + side;
                var sign = side == 0 ? -1f : 1f;
                ref readonly var w = ref wheels[i];
                var wheelX = side == 0 ? leftWheelX : (2f * centerX) - leftWheelX;

                // Travel gauge, as tall as the wheel.
                var span = MathF.Max(axle.Suspension.Travel - layout[i].MinCompression, 1e-3f);
                var gaugeX = side == 0 ? leftGauge : (2f * centerX) - leftGauge - gaugeW;
                var gaugeMin = new Vector2(gaugeX, rowY - (wheelH * 0.5f));
                var gaugeMax = gaugeMin + new Vector2(gaugeW, wheelH);
                draw.AddRectFilled(gaugeMin, gaugeMax, GaugeTrackU32, 1f);
                var fill = Math.Clamp((w.Compression - layout[i].MinCompression) / span, 0f, 1f);
                var fillTop = MathF.Round(gaugeMax.Y - (fill * wheelH));
                draw.AddRectFilled(new Vector2(gaugeMin.X, fillTop), gaugeMax, fill > 0.95f || fill < 0.05f ? DangerU32 : GaugeFillU32, 1f);

                var markY = MathF.Round(gaugeMax.Y - (Math.Clamp((layout[i].StaticCompression - layout[i].MinCompression) / span, 0f, 1f) * wheelH) - (mark * 0.5f));
                draw.AddRectFilled(new Vector2(gaugeMin.X, markY), new Vector2(gaugeMax.X, markY + mark), WhiteU32);

                // Wheel, turned by its steer (positive turns right: the top towards +x).
                var tire = Pack(WheelLoadColors.Evaluate(w.Load, vehicle.NominalWheelLoad, w.InContact));
                var folds = d.IsHinged(layout[i].Axle);
                var steer = folds ? vehicle.Articulation!.Angle : w.Steer; // The whole frame turns, wheels and all.

                RoundedRect(draw, new Vector2(wheelX, rowY), new Vector2(wheelW, wheelH) * 0.5f, steer, MathF.Round(WheelRounding * k), tire);

                // Load, and steer on steered axles, outside the wheel.
                var steered = axle.MaxSteer > 0f || folds;
                var textX = wheelX + (sign * ((wheelW * 0.5f) + space));
                var align = side == 0 ? 1f : 0f;
                var textY = rowY - (line * (steered ? 1f : 0.5f));
                Utf8.TryWrite(buf, $"{w.Load / 1000f:F1} kN", out var n);
                ImGui.PushFont(UiFonts.Bold, 0f);
                Text(draw, buf[..n], new Vector2(textX, textY), align, UiTheme.TextU32);
                ImGui.PopFont();
                if (steered)
                {
                    Utf8.TryWrite(buf, $"{MathF.Round(steer * RadToDeg):+0;-0;0}°", out n);
                    Text(draw, buf[..n], new Vector2(textX, textY + line), align, SteerU32);
                }
            }
        }
    }

    /// <summary>The two wheels of a bicycle, one behind the other on its line: turned, coloured and gauged like the others, load and steer on their right.</summary>
    private static float DrawCycleWheels(ImDrawListPtr draw, Vehicle vehicle, Vector2 origin, float width)
    {
        const float NarrowWheel = 12f;
        var d = vehicle.Definition;
        var line = ImGui.GetTextLineHeight();
        var half = new Vector2(MathF.Round(UiTheme.Scaled(NarrowWheel * 0.5f)), MathF.Round(line * 1.15f));
        var gauge = MathF.Round(UiTheme.Scaled(GaugeWidth * FigureScale));
        var space = MathF.Round(UiTheme.Scaled(WheelToGauge));
        var x = MathF.Round(origin.X + (width * 0.42f));
        var pitch = MathF.Round((2f * half.Y) + (line * 0.9f));
        var bar = MathF.Max(MathF.Round(UiTheme.Scaled(CrossBar)), 2f);
        draw.AddRectFilled(new Vector2(x - (bar * 0.5f), origin.Y + half.Y), new Vector2(x + (bar * 0.5f), origin.Y + half.Y + pitch), CrossBarU32);
        Span<byte> buf = stackalloc byte[24];
        for (var a = 0; a < d.Axles.Length; a++)
        {
            ref readonly var w = ref vehicle.Wheels[a * 2];
            ref readonly var l = ref vehicle.Layout[a * 2];
            var y = origin.Y + half.Y + (a * pitch);
            ImGui.PushFont(UiFonts.Bold, 0f);
            Text(draw, AxleName(d, a, buf), new Vector2(x - half.X - space, y - (line * 0.5f)), 1f, UiTheme.TextDimU32);
            ImGui.PopFont();
            RoundedRect(draw, new Vector2(x, y), half, w.Steer, half.X * 0.8f, Pack(WheelLoadColors.Evaluate(w.Load, vehicle.NominalWheelLoad, w.InContact)));

            var min = new Vector2(x + half.X + space, y - half.Y);
            var max = min + new Vector2(gauge, 2f * half.Y);
            var travel = d.Axles[a].Suspension.Travel;
            var fill = Math.Clamp(w.Compression / travel, 0f, 1f);
            var sprung = a == 0 ? d.Cycle!.Frame.SuspensionFork : d.Cycle!.Frame.RearShock; // Else the travel is the rider's arms and legs: nothing to gauge.
            if (sprung)
            {
                draw.AddRectFilled(min, max, GaugeTrackU32, 1f);
                draw.AddRectFilled(new Vector2(min.X, MathF.Round(max.Y - (fill * 2f * half.Y))), max, fill > 0.95f || !w.InContact ? DangerU32 : GaugeFillU32, 1f);
                var mark = MathF.Round(max.Y - (l.StaticCompression / travel * 2f * half.Y));
                draw.AddRectFilled(new Vector2(min.X, mark - 1f), new Vector2(max.X, mark + 1f), WhiteU32);
            }

            var steered = d.Axles[a].MaxSteer > 0f;
            var at = new Vector2((sprung ? max.X : x + half.X) + space, y - (line * (steered ? 1f : 0.5f)));
            Utf8.TryWrite(buf, $"{MathF.Round(w.Load * 2f / 10f) * 10f:F0} N", out var n); // Both halves of the wheel.
            ImGui.PushFont(UiFonts.Bold, 0f);
            Text(draw, buf[..n], at, 0f, UiTheme.TextU32);
            ImGui.PopFont();
            if (steered)
            {
                Utf8.TryWrite(buf, $"{MathF.Round(w.Steer * RadToDeg):+0;-0;0}°", out n);
                Text(draw, buf[..n], at + new Vector2(0f, line), 0f, SteerU32);
            }
        }

        return (2f * half.Y) + pitch + 1f;
    }

    /// <summary>Cadence and gear of all gears, then a bar of the cadence, the rider's shift points ticked.</summary>
    private static float DrawPedals(ImDrawListPtr draw, Vehicle vehicle, PedalDefinition pedals, Vector2 origin, float width)
    {
        const float FullScale = 130f; // rpm.
        var line = ImGui.GetTextLineHeight();
        var bar = MathF.Round(UiTheme.Scaled(BarHeight));
        Span<byte> buf = stackalloc byte[24];
        Utf8.TryWrite(buf, $"{MathF.Round(vehicle.Cadence):F0}", out var n);
        ImGui.PushFont(UiFonts.Bold, 0f);
        var end = Text(draw, buf[..n], origin, 0f, UiTheme.TextU32);
        Utf8.TryWrite(buf, $"{vehicle.CycleGear} / {pedals.Gears.Length}", out n);
        Text(draw, buf[..n], origin + new Vector2(width, 0f), 1f, UiTheme.TextU32);
        ImGui.PopFont();
        Text(draw, " rpm"u8, new Vector2(end, origin.Y), 0f, UiTheme.TextDimU32);

        var y = origin.Y + MathF.Round(line + UiTheme.Scaled(5f));
        var share = Math.Clamp(vehicle.Cadence / FullScale, 0f, 1f);
        Bar(draw, new Vector2(origin.X, y), width, bar, share, Pack(Level(share, 0.75f)));
        Tick(draw, MathF.Round(origin.X + (width * PedalDrive.ShiftDownRpm / FullScale)), y, bar);
        Tick(draw, MathF.Round(origin.X + (width * PedalDrive.ShiftUpRpm / FullScale)), y, bar);
        y += bar + MathF.Round(UiTheme.Scaled(9f));
        return y + DrawSprockets(draw, pedals.Gears, vehicle.CycleGear - 1, new Vector2(origin.X, y), width) - origin.Y;
    }

    /// <summary>The cassette from above: a bar per sprocket, as tall as it is large, the easiest on the left; the chain is on the lit one.</summary>
    private static float DrawSprockets(ImDrawListPtr draw, float[] gears, int current, Vector2 origin, float width)
    {
        const float Tallest = 26f; // Unscaled.
        const float Thickness = 7f;
        var tallest = MathF.Round(UiTheme.Scaled(Tallest));
        var thickness = MathF.Round(UiTheme.Scaled(Thickness));
        var line = ImGui.GetTextLineHeight();
        var pitch = width / gears.Length;
        Span<byte> buf = stackalloc byte[4];
        for (var i = 0; i < gears.Length; i++)
        {
            var x = MathF.Round(origin.X + ((i + 0.5f) * pitch));
            var height = MathF.Round(tallest * MathF.Sqrt(gears[0] / gears[i])); // Flatter than the real ones: the small ones still show.
            var middle = origin.Y + (tallest * 0.5f);
            var lit = i == current;
            var min = new Vector2(x - (thickness * 0.5f), middle - (height * 0.5f));
            draw.AddRectFilled(min, min + new Vector2(thickness, height), lit ? SteerU32 : GaugeTrackU32, thickness * 0.3f);
            Utf8.TryWrite(buf, $"{i + 1}", out var n);
            Text(draw, buf[..n], new Vector2(x, origin.Y + tallest + 2f), 0.5f, lit ? UiTheme.TextU32 : UiTheme.TextDimU32);
        }

        return tallest + 2f + line;
    }

    /// <summary>Axles of the front group: the first one, and those steering with it.</summary>
    private static int FrontAxles(VehicleDefinition d)
    {
        var fronts = 1;
        while (fronts < d.Axles.Length - 1 && (d.Articulation != null ? d.IsHinged(fronts) == d.IsHinged(0) : d.Axles[fronts].FrontSteered)) // In two frames, those of the front one.
        {
            fronts++;
        }

        return fronts;
    }

    /// <summary>Front or rear, numbered from the front when there are several.</summary>
    private static ReadOnlySpan<byte> AxleName(VehicleDefinition d, int axle, Span<byte> buffer)
    {
        var fronts = FrontAxles(d);
        var front = axle < fronts;
        var name = UiText.Text(front ? TextId.HudAxleFront : TextId.HudAxleRear);
        if ((front ? fronts : d.Axles.Length - fronts) == 1)
        {
            return name;
        }

        name.CopyTo(buffer);
        buffer[name.Length] = (byte)('1' + (front ? axle : axle - fronts));
        return buffer[..(name.Length + 1)];
    }

    /// <summary>Rpm and gear of all gears, rpm bar (shift points ticked), then engine load and its bar; bars coloured by level.</summary>
    private static float DrawGearbox(ImDrawListPtr draw, Vehicle vehicle, Vector2 origin, float width)
    {
        var p = vehicle.Definition.Powertrain;
        var line = ImGui.GetTextLineHeight();
        var bar = MathF.Round(UiTheme.Scaled(BarHeight));
        var space = MathF.Round(UiTheme.Scaled(5f));
        Span<byte> buf = stackalloc byte[24];

        // Rpm, gear out of all gears.
        var y = origin.Y;
        var engineRpm = ShownRpm(vehicle);
        Utf8.TryWrite(buf, $"{MathF.Round(engineRpm / RpmStep) * RpmStep:F0}", out var n);
        ImGui.PushFont(UiFonts.Bold, 0f);
        var rpmEnd = Text(draw, buf[..n], new Vector2(origin.X, y), 0f, UiTheme.TextU32);
        ImGui.PopFont();
        Text(draw, " rpm"u8, new Vector2(rpmEnd, y), 0f, UiTheme.TextDimU32);
        var gear = vehicle.Gear;
        var gears = p.Gears.Length;
        if (p.Hydrostatic != null)
        {
            Utf8.TryWrite(buf, $"{(gear == PowertrainState.Reverse ? 'R' : gear == PowertrainState.Neutral ? 'N' : 'F')}", out n); // No gears: a direction.
        }
        else if (gear == PowertrainState.Reverse)
        {
            Utf8.TryWrite(buf, $"R / {gears}", out n);
        }
        else if (gear == PowertrainState.Neutral)
        {
            Utf8.TryWrite(buf, $"N / {gears}", out n);
        }
        else
        {
            Utf8.TryWrite(buf, $"{gear} / {gears}", out n);
        }

        ImGui.PushFont(UiFonts.Bold, 0f);
        Text(draw, buf[..n], new Vector2(origin.X + width, y), 1f, vehicle.Shifting ? UiTheme.TextDimU32 : UiTheme.TextU32);
        ImGui.PopFont();

        // Rpm bar, to the limiter, ticks at the shift points.
        y += MathF.Round(line + space);
        var rpm = Math.Clamp(engineRpm / p.MaxRpm, 0f, 1f);
        Bar(draw, new Vector2(origin.X, y), width, bar, rpm, Pack(Level(rpm, 0.75f)));
        Tick(draw, MathF.Round(origin.X + (width * p.ShiftDownRpm / p.MaxRpm)), y, bar);
        Tick(draw, MathF.Round(origin.X + (width * p.ShiftUpRpm / p.MaxRpm)), y, bar);

        // Engine load.
        y += bar + space;
        Text(draw, UiText.Text(TextId.HudEngineLoad), new Vector2(origin.X, y), 0f, UiTheme.TextDimU32);
        var load = ShownLoad(vehicle);
        Utf8.TryWrite(buf, $"{MathF.Round(load * 100f):F0} %", out n);
        Text(draw, buf[..n], new Vector2(origin.X + width, y), 1f, UiTheme.TextU32);
        y += MathF.Round(line + space);
        Bar(draw, new Vector2(origin.X, y), width, bar, load, Pack(Level(load, 0.6f)));
        return y + bar - origin.Y;
    }

    /// <summary>
    /// Engine speed, wavering slightly around idle and steady above. Display only: a parked vehicle
    /// stays asleep in the simulation.
    /// </summary>
    private static float ShownRpm(Vehicle vehicle)
    {
        var rpm = vehicle.EngineRpm;
        if (!vehicle.EngineRunning)
        {
            return rpm;
        }

        // Two slow waves that never line up; gone 30 % above idle.
        var idle = vehicle.Definition.Powertrain.IdleRpm;
        var fade = Math.Clamp(1f - ((rpm - idle) / (0.3f * idle)), 0f, 1f);
        var t = ImGui.GetTime();
        var wave = (0.6 * Math.Sin(t * 3.1)) + (0.4 * Math.Sin(t * 7.3));
        return rpm + (IdleWaver * idle * fade * (float)wave);
    }

    /// <summary>Engine load as a damped gauge shows it; starts afresh on another vehicle.</summary>
    private static float ShownLoad(Vehicle vehicle)
    {
        var load = Math.Clamp(vehicle.EngineLoad, 0f, 1f);
        _shownLoad = _loadVehicle == vehicle
            ? _shownLoad + ((load - _shownLoad) * (1f - MathF.Exp(-ImGui.GetIO().DeltaTime / LoadDamping)))
            : load;
        _loadVehicle = vehicle;
        return _shownLoad;
    }

    private static void Bar(ImDrawListPtr draw, Vector2 min, float width, float height, float level, uint color)
    {
        var max = min + new Vector2(width, height);
        draw.AddRectFilled(min, max, UiTheme.FrameU32, height * 0.5f);
        if (level > 0f)
        {
            draw.AddRectFilled(min, new Vector2(MathF.Round(min.X + (width * level)), max.Y), color, height * 0.5f);
        }
    }

    private static void Tick(ImDrawListPtr draw, float x, float y, float bar)
    {
        var overhang = MathF.Round(UiTheme.Scaled(2f));
        draw.AddRectFilled(new Vector2(x - 1f, y - overhang), new Vector2(x + 1f, y + bar + overhang), UiTheme.TextDimU32);
    }

    /// <summary>Filled rectangle with rounded corners, <paramref name="half"/> its half size, turned by <paramref name="angle"/> (clockwise on screen).</summary>
    private static void RoundedRect(ImDrawListPtr draw, Vector2 center, Vector2 half, float angle, float radius, uint color)
    {
        const float Quarter = MathF.PI * 0.5f;
        var (sin, cos) = MathF.SinCos(angle);
        var ux = new Vector2(cos, sin) * (half.X - radius);
        var uy = new Vector2(-sin, cos) * (half.Y - radius);
        draw.PathArcTo(center + ux - uy, radius, angle - Quarter, angle, 3);
        draw.PathArcTo(center + ux + uy, radius, angle, angle + Quarter, 3);
        draw.PathArcTo(center - ux + uy, radius, angle + Quarter, angle + (2f * Quarter), 3);
        draw.PathArcTo(center - ux - uy, radius, angle + (2f * Quarter), angle + (3f * Quarter), 3);
        draw.PathFillConvex(color);
    }

    /// <summary>Draws <paramref name="text"/> with its left edge (0), centre (0.5) or right edge (1) at <paramref name="at"/>.X; returns its right edge.</summary>
    private static float Text(ImDrawListPtr draw, ReadOnlySpan<byte> text, Vector2 at, float align, uint color)
    {
        fixed (byte* p = text)
        {
            var size = ImGui.CalcTextSize(p, p + text.Length);
            var x = MathF.Round(at.X - (size.X * align));
            draw.AddText(new Vector2(x, MathF.Round(at.Y)), color, p, p + text.Length);
            return x + size.X;
        }
    }

    /// <summary>Green at 0, amber at <paramref name="mid"/>, red from 1: a continuous ramp.</summary>
    private static Vector3 Level(float t, float mid) => t <= mid
        ? Vector3.Lerp(LevelLow, LevelMid, MathF.Max(t, 0f) / mid)
        : Vector3.Lerp(LevelMid, LevelHigh, MathF.Min((t - mid) / (1f - mid), 1f));

    private static Vector2 Snap(Vector2 v) => new(MathF.Round(v.X), MathF.Round(v.Y));

    private static uint Pack(Vector3 c) =>
        0xFF000000u | ((uint)(Math.Clamp(c.Z, 0f, 1f) * 255f) << 16) | ((uint)(Math.Clamp(c.Y, 0f, 1f) * 255f) << 8) | (uint)(Math.Clamp(c.X, 0f, 1f) * 255f);

    private static uint Rgb(uint rgb) => 0xFF000000u | ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | ((rgb >> 16) & 0xFF);
}
