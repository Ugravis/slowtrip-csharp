using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Render.Vehicles;

/// <summary>Dev look of the running gear of a tracked vehicle: a box per link and its cleat, plain wheels, and what holds them. Allocation-free.</summary>
internal static class TrackMesh
{
    private const int WheelSegments = 16;
    private const int Teeth = 9;
    private const int TubeSides = 6;
    private const float LinkFill = 0.9f; // Of the pitch: a gap shows between links...
    private const float RubberFill = 1.04f; // ...none in a rubber belt.
    private const float ArmLength = 0.34f; // m a road wheel trails behind its torsion bar.
    private const int SpringTurns = 4;
    private const float SpringWire = 0.022f; // m a turn takes, squashed flat.

    private static readonly Vector3 SteelColor = new(0.36f, 0.37f, 0.39f);
    private static readonly Vector3 PadColor = new(0.10f, 0.10f, 0.11f);
    private static readonly Vector3 RubberColor = new(0.13f, 0.13f, 0.15f);
    private static readonly Vector3 SprocketColor = new(0.52f, 0.50f, 0.42f);
    private static readonly Vector3 WheelColor = new(0.38f, 0.39f, 0.41f);
    private static readonly Vector3 MarkColor = new(0.62f, 0.64f, 0.67f);
    private static readonly Vector3 ArmColor = new(0.92f, 0.56f, 0.16f);
    private static readonly Vector3 FrameColor = new(0.30f, 0.31f, 0.34f);

    /// <summary>One belt.</summary>
    /// <param name="side">0 left, 1 right.</param>
    /// <param name="run">m it has run.</param>
    /// <param name="links"><see cref="TrackPath.LinkCount"/>.</param>
    public static void AddBelt(ref PropMeshBuilder solid, VehicleDefinition d, int side, scoped ReadOnlySpan<TrackCircle> circles, float run, int links, in Matrix4x4 world)
    {
        var t = d.Tracks!;
        Span<Vector2> points = stackalloc Vector2[TrackPath.MostPoints];
        points = points[..TrackPath.Build(circles, t.BeltThickness * 0.5f, points)];
        var length = TrackPath.Length(points);
        var pitch = length / links;
        var phase = run / t.LinkPitch;
        phase = (phase - MathF.Floor(phase)) * pitch; // Backwards along the ground: the way the line goes.
        var x = (side == 0 ? -0.5f : 0.5f) * d.Axles[0].Track;
        var color = t.Material == TrackMaterial.Rubber ? RubberColor : SteelColor;
        var half = new Vector3(t.BeltWidth, t.BeltThickness * 0.5f, pitch * (t.Material == TrackMaterial.Rubber ? RubberFill : LinkFill)) * 0.5f;
        var cleat = t.Material switch
        {
            TrackMaterial.Steel => new Vector3(half.X, t.BeltThickness * 0.25f, pitch * 0.07f),
            TrackMaterial.SteelPads => new Vector3(half.X * 0.9f, t.BeltThickness * 0.25f, pitch * 0.32f),
            _ => new Vector3(half.X, t.BeltThickness * 0.25f, pitch * 0.2f),
        };
        var at = 0;
        var passed = 0f; // Up to points[at].
        var stretch = Vector2.Distance(points[0], points[1]);
        var from = At(phase, points);
        var first = from;
        for (var link = 1; link <= links; link++)
        {
            // From one joint to the next: no snapping round as it passes a bend of the line.
            var to = link < links ? At(phase + (link * pitch), points) : first;
            var middle = (from + to) * 0.5f;
            var place = Matrix4x4.CreateRotationX(MathF.Atan2(from.Y - to.Y, from.X - to.X)) * Matrix4x4.CreateTranslation(x, middle.Y, -middle.X) * world;
            solid.AddBox(Matrix4x4.CreateTranslation(0f, half.Y, 0f) * place, half, color);
            solid.AddBox(Matrix4x4.CreateTranslation(0f, -cleat.Y, 0f) * place, cleat, t.Material == TrackMaterial.SteelPads ? PadColor : color); // Outwards.
            from = to;
        }

        Vector2 At(float wanted, ReadOnlySpan<Vector2> line)
        {
            while (at < line.Length - 1 && passed + stretch < wanted)
            {
                passed += stretch;
                at++;
                stretch = Vector2.Distance(line[at], line[(at + 1) % line.Length]);
            }

            return Vector2.Lerp(line[at], line[(at + 1) % line.Length], stretch > 1e-5f ? Math.Clamp((wanted - passed) / stretch, 0f, 1f) : 0f);
        }
    }

    /// <summary>The wheels of a belt but the road wheels: sprocket, idlers and return rollers, turned by <paramref name="run"/>.</summary>
    public static void AddEnds(ref PropMeshBuilder solid, VehicleDefinition d, int side, scoped ReadOnlySpan<TrackCircle> circles, float run, in Matrix4x4 world, int only = -1)
    {
        var t = d.Tracks!;
        var x = (side == 0 ? -0.5f : 0.5f) * d.Axles[0].Track;
        var width = t.BeltWidth * 0.3f;
        for (var i = 0; i < circles.Length; i++)
        {
            var rear = d.Axles.Length + 1;
            if ((i > 0 && i < rear) || (only >= 0 && i != only))
            {
                continue;
            }

            var circle = circles[i];
            var roller = i > rear + (t.Top != null ? 1 : 0);
            var drives = i == (t.Sprocket switch { TrackSprocket.Front => 0, TrackSprocket.Rear => rear, _ => rear + 1 });
            var center = new Vector3(x, circle.Center.Y, -circle.Center.X);
            if (!drives && d.Axles[0].Suspension.Kind != SuspensionKind.Rigid)
            {
                Rod(ref solid, center with { X = MathF.Sign(x) * d.Hull!.Width * 0.5f }, center, roller ? 0.025f : 0.045f, FrameColor, world); // Its axle, out of the hull.
            }

            AddWheel(ref solid, center, circle.Radius * (drives ? 0.86f : 1f), width, -run / circle.Radius, WheelSegments, drives ? SprocketColor : WheelColor, world);
            for (var tooth = 0; drives && tooth < Teeth; tooth++)
            {
                var place = Matrix4x4.CreateTranslation(0f, circle.Radius * 0.93f, 0f) * Matrix4x4.CreateRotationX((-run / circle.Radius) + (MathF.Tau * tooth / Teeth)) * Matrix4x4.CreateTranslation(center) * world;
                solid.AddBox(place, new Vector3(width * 0.5f, circle.Radius * 0.1f, circle.Radius * 0.1f), SprocketColor);
            }
        }
    }

    /// <summary>A plain wheel along X, with a bar across its faces that shows it turning.</summary>
    /// <param name="spin">rad about X.</param>
    public static void AddWheel(ref PropMeshBuilder solid, Vector3 center, float radius, float halfWidth, float spin, int segments, Vector3 color, in Matrix4x4 world)
    {
        var place = Matrix4x4.CreateRotationX(spin) * Matrix4x4.CreateTranslation(center) * world;
        solid.AddCylinder(place, radius, halfWidth, segments, color, color, color);
        solid.AddBox(place, new Vector3(halfWidth + 0.008f, radius * 0.75f, radius * 0.12f), MarkColor);
    }

    /// <summary>What holds the road wheels of one axle, both sides: an arm on a torsion bar, a coil spring, a rocking beam; nothing of a rigid one.</summary>
    public static void AddSuspension(ref PropMeshBuilder solid, VehicleDefinition d, int axle, ReadOnlySpan<WheelPose> wheels, in Matrix4x4 world, SpringTraces? traces = null)
    {
        var s = d.Axles[axle].Suspension;
        var partner = d.BogiePartner(axle);
        if (s.Kind == SuspensionKind.Rigid || (partner >= 0 && partner < axle))
        {
            return;
        }

        var hull = d.Hull!.Width * 0.5f;
        var rest = d.Axles[axle].Wheel.Radius + d.Tracks!.BeltThickness;
        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? -1f : 1f;
            var x = side * (hull + 0.03f);
            var hub = wheels[(axle * 2) + i].Center;
            var held = hub with { X = x };
            if (partner >= 0)
            {
                var other = wheels[(partner * 2) + i].Center;
                Rod(ref solid, held, other with { X = x }, 0.045f, FrameColor, world);
                Rod(ref solid, other with { X = x }, other, 0.03f, FrameColor, world);
                held = (held + (other with { X = x })) * 0.5f;
            }

            Rod(ref solid, hub with { X = x }, hub, 0.03f, FrameColor, world);
            if (s.Spring == SpringKind.TorsionBar)
            {
                var bar = new Vector3(x, rest + 0.12f, held.Z - ArmLength);
                Rod(ref solid, held, bar, 0.035f, ArmColor, world);
                if (i == 0) // One for both sides: right across the hull.
                {
                    Rod(ref solid, bar, bar with { X = -x }, 0.028f, ArmColor, world);
                }
            }
            else
            {
                // As short as its travel lets it be: squashed flat at the end of it, under a bracket of the hull.
                var weight = d.RunningMass * 9.81f / d.WheelCount;
                var up = s.Travel - (weight / s.Stiffness) + (SpringTurns * SpringWire);
                var pivot = new Vector3(x, MathF.Max(rest + 0.06f, d.Tracks.HullBottom + 0.04f), held.Z - ArmLength); // On the chassis.
                Rod(ref solid, held, pivot, 0.03f, ArmColor, world);
                Rod(ref solid, pivot with { X = side * (hull - 0.05f) }, pivot, 0.04f, FrameColor, world);
                VehicleDevRenderer.Coil(ref solid, held, new Vector3(x, rest + up, held.Z), 0.075f, SpringTurns, world, traces);
            }
        }
    }

    /// <summary>
    /// The bar the rollers of one belt are bolted to, on their inner side, from axle to axle and up to both end wheels: they turn, and that is all they do.
    /// Posts on it hold the return rollers and what crosses to the other side. None for sprung road wheels.
    /// </summary>
    public static void AddTrackFrame(ref PropMeshBuilder solid, VehicleDefinition d, int side, scoped ReadOnlySpan<TrackCircle> circles, in Matrix4x4 world)
    {
        if (d.Axles[0].Suspension.Kind != SuspensionKind.Rigid)
        {
            return;
        }

        const float AxleRadius = 0.03f;
        var t = d.Tracks!;
        var way = side == 0 ? -1f : 1f;
        var x = way * d.Axles[0].Track * 0.5f;
        var inside = way * TrackChassis.BarX(d);
        var last = d.Axles.Length + 1;
        var driving = t.Sprocket switch { TrackSprocket.Front => 0, TrackSprocket.Rear => last, _ => last + 1 };
        var (front, rear) = (On(circles[1].Center, inside), On(circles[last - 1].Center, inside));
        Rod(ref solid, front, rear, TrackChassis.BarRadius, FrameColor, world);
        Rod(ref solid, On(circles[0].Center, inside), front, TrackChassis.BarRadius, FrameColor, world);
        Rod(ref solid, rear, On(circles[last].Center, inside), TrackChassis.BarRadius, FrameColor, world);
        for (var i = 0; i < circles.Length; i++)
        {
            if (i == driving || (i > last && t.Top != null))
            {
                continue;
            }

            Rod(ref solid, On(circles[i].Center, inside), On(circles[i].Center, x), AxleRadius, FrameColor, world);
            if (i > last)
            {
                Post(ref solid, circles[i].Center.X, circles[i].Center.Y, world);
            }
        }

        if (t.Frames is { } frames)
        {
            var height = (t.Front.Height + t.Rear.Height) * 0.5f;
            Post(ref solid, frames.PivotForward, height, world);
            Post(ref solid, t.Front.Forward * 0.5f, height, world);
        }

        static Vector3 On(Vector2 center, float at) => new(at, center.Y, -center.X);

        void Post(ref PropMeshBuilder mesh, float forward, float top, in Matrix4x4 at) => // Up from the bar.
            Rod(ref mesh, Vector3.Lerp(front, rear, (-forward - front.Z) / (rear.Z - front.Z)), new Vector3(inside, top, -forward), AxleRadius, FrameColor, at);
    }

    /// <summary>What two rocking track frames hang from: the shaft they turn about and, ahead, the bar that balances them. None for others.</summary>
    /// <param name="swing">Pitch of the left frame, rad.</param>
    public static void AddCrossBeams(ref PropMeshBuilder solid, VehicleDefinition d, float swing, in Matrix4x4 world)
    {
        var t = d.Tracks!;
        if (t.Frames is not { } frames)
        {
            return;
        }

        const float BarHalf = 0.05f;
        var x = TrackChassis.BarX(d);
        var y = (t.Front.Height + t.Rear.Height) * 0.5f;
        var ahead = t.Front.Forward * 0.5f;
        var rise = swing * (ahead - frames.PivotForward);
        Rod(ref solid, new Vector3(-x, y, -frames.PivotForward), new Vector3(x, y, -frames.PivotForward), TrackChassis.BarRadius, FrameColor, world);
        var bar = Matrix4x4.CreateRotationZ(-MathF.Atan2(rise, x)) * Matrix4x4.CreateTranslation(0f, y, -ahead) * world;
        solid.AddBox(bar, new Vector3(x, BarHalf, BarHalf), ArmColor);
    }

    private static void Rod(ref PropMeshBuilder solid, Vector3 a, Vector3 b, float radius, Vector3 color, in Matrix4x4 world) =>
        solid.AddRod(Vector3.Transform(a, world), Vector3.Transform(b, world), radius, TubeSides, color);
}
